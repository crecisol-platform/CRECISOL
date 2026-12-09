using System.Collections;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Crecisol.Api.Modules.Identity;
using Crecisol.Application.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var prior=Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
    .Where(x=>x.Key is string s&&s.StartsWith("CRECISOL_C06_",StringComparison.Ordinal))
    .ToDictionary(x=>(string)x.Key,x=>(string?)x.Value,StringComparer.Ordinal);
byte[] key=RandomNumberGenerator.GetBytes(32);
var flow=new DenyingFlow();
const string tenant="tenant-a.example.test",other="tenant-b.example.test",platform="platform-admin.example.test";
const string tenantReport="/api/v1/identity/incidents/report",platformReport="/api/v1/platform-identity/incidents/report";
const string privateRead="/api/v1/identity/private/read",localOrigin="http://localhost:4200";
const string cookieName="__Host-crecisol-c05",platformCookie="__Host-crecisol-platform-c05";
string token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
string session=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
byte[] Utf8(string s)=>Encoding.UTF8.GetBytes(s);
string report=JsonSerializer.Serialize(new {token});
string Csrf(string cookie)=>Convert.ToHexString(HMACSHA256.HashData(key,Encoding.ASCII.GetBytes("C05/browser/csrf:"+cookie+":"+session)));
int checks=0;
int observations=0;
void Need(bool ok,string label)
{
    if(!ok) throw new InvalidOperationException("C07 I10 HTTP boundary failed: "+label);
    checks++;
}
try
{
    foreach(var name in prior.Keys) Environment.SetEnvironmentVariable(name,null);
    var builder=WebApplication.CreateBuilder(new WebApplicationOptions
        {Args=[],EnvironmentName="Production",ApplicationName=typeof(OperationalIdentityModule).Assembly.GetName().Name});
    builder.Logging.ClearProviders();
    builder.WebHost.ConfigureKestrel(options=>options.Listen(IPAddress.Loopback,0));
    // The actual existing browser transport is internal. Instantiate that
    // exact implementation; do not duplicate its validation or register the
    // production composition root, DB, SMTP service or real identity grants.
    var assembly=typeof(OperationalIdentityModule).Assembly;
    var browserType=assembly.GetType("Crecisol.Api.Modules.Identity.OperationalBrowserSessionTransport",true)!;
    var platformType=assembly.GetType("Crecisol.Api.Modules.Identity.OperationalPlatformBrowserTransport",true)!;
    object Construct(Type t,params object[] args)=>Activator.CreateInstance(t,
        BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance,null,args,null)
        ??throw new InvalidOperationException("Existing transport constructor missing.");
    using var browser=(IDisposable)Construct(browserType,key.ToArray(),cookieName);
    using var platformBrowser=(IDisposable)Construct(platformType,Construct(browserType,key.ToArray(),platformCookie));
    builder.Services.AddSingleton(browserType,browser);
    builder.Services.AddSingleton(platformType,platformBrowser);
    builder.Services.AddSingleton<IOperationalIdentityFlow>(flow);
    await using var app=builder.Build();
    app.MapLocalOperationalIdentity();
    await app.StartAsync();
    try
    {
        var address=new Uri(app.Urls.Single());
        Need(address.Scheme=="http"&&address.Host=="127.0.0.1"&&address.Port is >0 and not 3306,"isolated loopback listener");
        using var client=new HttpClient(new SocketsHttpHandler
        {UseProxy=false,UseCookies=false,AllowAutoRedirect=false,AutomaticDecompression=DecompressionMethods.None})
        {BaseAddress=address,Timeout=TimeSpan.FromSeconds(10)};
        async Task<(int Status,string Body)> Send(string label,string route,byte[] body,string host=tenant,
            (string Name,string Value)[]? headers=null,string mediaType="application/json",
            int? expected=400,int calls=0,string? method=null,bool privateResponse=true,bool chunked=false)
        {
            flow.Last=null;
            using var request=new HttpRequestMessage(new HttpMethod(method??"POST"),route);
            request.Headers.Host=host;
            request.Content=new ByteArrayContent(body);
            request.Content.Headers.ContentType=MediaTypeHeaderValue.Parse(mediaType);
            if(chunked) request.Headers.TransferEncodingChunked=true;
            foreach(var (name,value) in headers??[])
                if(!request.Headers.TryAddWithoutValidation(name,value)&&!request.Content.Headers.TryAddWithoutValidation(name,value))
                    throw new InvalidOperationException("Test header unsupported.");
            int before=flow.Calls;
            using var response=await client.SendAsync(request);
            var payload=await response.Content.ReadAsStringAsync();
            int status=(int)response.StatusCode;
            if(expected.HasValue) Need(status==expected.Value,label+": exact status "+status);
            Need(flow.Calls-before==calls,label+": flow calls");
            if(privateResponse)
                Need(response.Headers.CacheControl is {NoStore:true,Private:true}&&
                    response.Headers.Pragma.Any(x=>x.Name=="no-cache"),label+": private no-store");
            Need(!response.Headers.Contains("Access-Control-Allow-Origin")&&
                !response.Headers.Contains("Set-Cookie"),label+": no CORS or new credentials");
            Need(!payload.Contains(token,StringComparison.OrdinalIgnoreCase)&&
                !payload.Contains(session,StringComparison.OrdinalIgnoreCase)&&
                !payload.Contains("Exception",StringComparison.OrdinalIgnoreCase),label+": no secret or exception response");
            return(status,payload);
        }
        var a=await Send("valid tenant report",tenantReport,Utf8(report),expected:202,calls:1);
        Need(flow.Last is {Host:tenant,Operation:"incidents/report",Bearer:null}&&
            flow.Last.Fields.Count==1&&flow.Last.Fields["token"]==token,"exact server-bound report DTO");
        var b=await Send("other tenant report",tenantReport,Utf8(report),host:other,expected:202,calls:1);
        Need(flow.Last?.Host==other&&b.Body==a.Body,"neutral report no tenant enumeration");
        var p=await Send("platform report",platformReport,Utf8(report),host:platform,expected:202,calls:1);
        Need(flow.Last is {Host:platform,Operation:"platform/incidents/report"}&&p.Body==a.Body,"separate platform realm receipt");
        using(var json=JsonDocument.Parse(a.Body))
            Need(json.RootElement.GetProperty("accepted").GetBoolean()&&
                json.RootElement.EnumerateObject().Count()==1,"closed neutral report DTO");

        await Send("query context",tenantReport+"?tenantId=other",Utf8(report));
        await Send("unverified host suffix",tenantReport,Utf8(report),host:"tenant.example.test.invalid");
        await Send("port host alias",tenantReport,Utf8(report),host:tenant+":1234");
        foreach(var name in new[]{"Forwarded","X-Forwarded-Host","X-Forwarded-For","X-Original-Host",
            "X-Original-URL","X-Rewrite-URL","X-Tenant-Id","X-Actor-Id","X-Role","X-HTTP-Method-Override"})
            await Send("untrusted "+name,tenantReport,Utf8(report),headers:[(name,"other.example.test")]);
        await Send("wrong origin",tenantReport,Utf8(report),headers:[("Origin","https://other.invalid")]);
        await Send("cross site marker",tenantReport,Utf8(report),headers:[("Sec-Fetch-Site","cross-site")]);
        await Send("non-browser ambient cookie",tenantReport,Utf8(report),headers:[("Cookie",cookieName+"="+session)]);
        await Send("bad bearer",tenantReport,Utf8(report),headers:[("Authorization","Bearer invalid")]);
        await Send("wrong media type",tenantReport,Utf8(report),mediaType:"text/plain");
        await Send("unapproved media parameter",tenantReport,Utf8(report),mediaType:"application/json; charset=utf-8");
        await Send("chunked body",tenantReport,Utf8(report),chunked:true);
        await Send("empty body",tenantReport,[]);
        await Send("oversize body",tenantReport,Utf8(report.PadRight(32769,' ')));
        await Send("maximum historical body",tenantReport,Utf8(report.PadRight(32768,' ')),expected:202,calls:1);
        foreach(var (label,body) in new (string,string)[]{
            ("wrong root","[]"),("missing field","{}"),("wrong type","{\"token\":1}"),
            ("null field","{\"token\":null}"),("nested field","{\"token\":{\"x\":1}}"),
            ("duplicate field",report[..^1]+",\"token\":\""+token+"\"}"),
            ("unknown field",report[..^1]+",\"tenantId\":\"other\"}"),
            ("case alias",report.Replace("\"token\"","\"Token\"")),
            ("bad token length","{\"token\":\"a\"}"),("nonhex token","{\"token\":\""+new string('g',64)+"\"}"),
            ("trailing JSON",report+"{}"),("trailing comma",report[..^1]+",}"),("malformed JSON","{\"token\":")})
            await Send(label,tenantReport,Utf8(body));
        // Legacy behavior under review: malformed Unicode cannot reach the
        // use case. Its exact neutral rejection status is separately reported.
        var badUtf=Utf8("{\"token\":\"").Concat(new byte[]{0xff}).Concat(Utf8("\"}")).ToArray();
        var invalid=await Send("invalid UTF8 no backend call",tenantReport,badUtf,expected:null);
        Need(invalid.Status is 400 or 202,"legacy malformed UTF8 has only bad request/neutral response");
        var surrogate=await Send("invalid surrogate no backend call",tenantReport,Utf8("{\"token\":\"\\uD800\"}"),expected:null);
        Need(surrogate.Status is 400 or 202,"legacy malformed surrogate has only bad request/neutral response");
        Console.WriteLine($"C07 I10 observation: malformed UTF8 status={invalid.Status}; lone surrogate status={surrogate.Status}; zero use-case calls.");
        observations+=2;

        // The current parser accepts raw JSON carrying a Content-Encoding
        // label, rather than decoding it. Record actual behavior, not a
        // claim that unsupported encodings are rejected. No external fetch.
        var encoded=await Send("legacy content-encoding label",tenantReport,Utf8(report),
            headers:[("Content-Encoding","gzip")],expected:202,calls:1);
        Console.WriteLine($"C07 I10 OPEN SEC-04: content-encoding gzip label with raw JSON status={encoded.Status}; one denied sentinel call; strict encoding gate not implemented.");
        observations++;
        await Send("actual binary non-JSON body",tenantReport,[0x1f,0x8b,0x08,0x00],headers:[("Content-Encoding","gzip")]);

        (string,string)[] Browser(string cookie,string? csrf,string? origin=localOrigin)
        {
            var h=new List<(string,string)>{("X-Crecisol-Browser","1"),("Cookie",cookie+"="+session)};
            if(origin is not null) h.Add(("Origin",origin));
            if(csrf is not null) h.Add(("X-Crecisol-CSRF",csrf));
            return h.ToArray();
        }
        await Send("browser missing csrf",tenantReport,Utf8(report),headers:Browser(cookieName,null));
        await Send("browser wrong csrf",tenantReport,Utf8(report),headers:Browser(cookieName,new string('0',64)));
        await Send("browser missing origin",tenantReport,Utf8(report),headers:Browser(cookieName,Csrf(cookieName),null));
        await Send("browser foreign origin",tenantReport,Utf8(report),headers:Browser(cookieName,Csrf(cookieName),"https://other.invalid"));
        await Send("browser mixed bearer",tenantReport,Utf8(report),headers:Browser(cookieName,Csrf(cookieName)).Append(("Authorization","Bearer "+session)).ToArray());
        await Send("browser valid scoped csrf",tenantReport,Utf8(report),headers:Browser(cookieName,Csrf(cookieName)),expected:202,calls:1);
        Need(flow.Last?.Bearer==session,"browser transport passes existing exact credential only");
        await Send("platform cannot reuse tenant csrf",platformReport,Utf8(report),host:platform,headers:Browser(platformCookie,Csrf(cookieName)));
        await Send("platform valid csrf",platformReport,Utf8(report),host:platform,headers:Browser(platformCookie,Csrf(platformCookie)),expected:202,calls:1);
        Need(flow.Last is {Operation:"platform/incidents/report"}&&flow.Last.Bearer==session,"realm-specific csrf");
        await Send("denying actual private route",privateRead,Utf8("{\"branchId\":\"synthetic-branch\",\"resourceId\":\"synthetic-resource\"}"),
            headers:[("Authorization","Bearer "+session)],expected:401,calls:1);
        Need(flow.Last is {Operation:"private/read"}&&flow.Last.Bearer==session,"private route delegates authority instead of creating it");
        await Send("disabled C06 grant surface","/api/v1/identity/delegation/confirm",Utf8("{}"),expected:404,privateResponse:false);
        await Send("no C07 incident command","/api/v1/identity/incidents/transition",Utf8("{}"),expected:404,privateResponse:false);
        await Send("no GET operation",tenantReport,Utf8(report),expected:405,method:"GET",privateResponse:false);
        await Send("no CORS preflight",tenantReport,Utf8("{}"),expected:405,method:"OPTIONS",privateResponse:false);
        Console.WriteLine($"PASS C07-03 I10: {checks} actual loopback HTTP assertions, {observations} recorded legacy behavior observations; no real authority or complete SEC-04 certification.");
    }
    finally{await app.StopAsync();}
}
finally
{
    CryptographicOperations.ZeroMemory(key);
    foreach(var (name,value) in prior) Environment.SetEnvironmentVariable(name,value);
}

internal sealed class DenyingFlow : IOperationalIdentityFlow
{
    internal int Calls;
    internal OperationalIdentityRequest? Last;
    public Task<OperationalIdentityResult> ExecuteAsync(OperationalIdentityRequest request,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Last=request;Interlocked.Increment(ref Calls);
        return Task.FromResult(new OperationalIdentityResult(false));
    }
}
