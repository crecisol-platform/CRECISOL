using System.Text;
using System.Text.Json;
using Crecisol.Api.Security;
using static Crecisol.Api.Security.C07SecurityTransport;

int checks=0;
void Need(bool valid,string label)
{
    if(!valid) throw new InvalidOperationException("C07 I06 contract failed: "+label);
    checks++;
}
var id="12345678-1234-1234-1234-123456789abc";
var request="abcdef12-1234-1234-1234-123456789abc";
var digest=new string('a',64);
var canonical=JsonSerializer.Serialize(new {incidentId=id,expectedVersion=1,requestId=request,target=2,evidenceSha256=digest});
byte[] Utf8(string json)=>Encoding.UTF8.GetBytes(json);
void Reject(string json,string label)=>Need(Parse(Utf8(json)) is null,label);
var parsed=Parse(Utf8(canonical));
Need(parsed is not null&&parsed.IncidentId==Guid.Parse(id)&&parsed.RequestId==Guid.Parse(request)&&
     parsed.ExpectedVersion==1&&parsed.Target==2&&parsed.EvidenceSha256==digest,"exact DTO");
Need(!parsed!.ToString().Contains(digest,StringComparison.Ordinal),"redaction");
foreach(int target in Enumerable.Range(2,6))
    Need(Parse(Utf8(canonical.Replace("\"target\":2","\"target\":"+target)))?.Target==target,"legal target "+target);
var pretty=JsonSerializer.Serialize(new {incidentId=id,expectedVersion=1,requestId=request,target=2,evidenceSha256=digest},
    new JsonSerializerOptions {WriteIndented=true});
Need(Parse(Utf8(pretty)) is not null,"legal whitespace");
Reject("{}", "missing fields");
Reject("[]", "array root");
Reject("null", "null root");
Reject(canonical+canonical,"multiple JSON values");
Reject(canonical[..^1]+",}","trailing comma");
Reject("/*not JSON*/"+canonical,"comments");
Reject(canonical[..^1]+",\"incidentId\":\""+id+"\"}","duplicate key");
Reject(canonical.Replace("\"incidentId\"","\"\\u0069ncidentId\""),"escaped property alias");
Reject(canonical.Replace("\"incidentId\"","\"IncidentId\""),"case alias");
Reject(canonical.Replace(id,id.ToUpperInvariant()),"noncanonical identifier");
Reject(canonical.Replace(id,Guid.Empty.ToString()),"empty identifier");
Reject(canonical.Replace(id,"not-a-guid"),"bad identifier");
Reject(canonical.Replace(id,"https://example.test/"),"URL not object id");
Reject(canonical.Replace(id,"<script>alert(1)</script>"),"markup not object id");
Reject(canonical.Replace("\"expectedVersion\":1","\"expectedVersion\":0"),"zero revision");
Reject(canonical.Replace("\"expectedVersion\":1","\"expectedVersion\":-1"),"negative revision");
Reject(canonical.Replace("\"expectedVersion\":1","\"expectedVersion\":1.0"),"decimal alias");
Reject(canonical.Replace("\"expectedVersion\":1","\"expectedVersion\":1e0"),"exponent alias");
Reject(canonical.Replace("\"expectedVersion\":1","\"expectedVersion\":\"1\""),"string revision");
Reject(canonical.Replace("\"expectedVersion\":1","\"expectedVersion\":9223372036854775807"),"terminal revision overflow");
Reject(canonical.Replace("\"expectedVersion\":1","\"expectedVersion\":9223372036854775808"),"overflow");
Reject(canonical.Replace("\"target\":2","\"target\":1"),"initial target");
Reject(canonical.Replace("\"target\":2","\"target\":8"),"unknown target");
Reject(canonical.Replace("\"target\":2","\"target\":true"),"boolean target");
Reject(canonical.Replace("\"target\":2","\"target\":{}"),"nested target");
Reject(canonical.Replace(digest,new string('0',64)),"zero digest");
Reject(canonical.Replace(digest,digest.ToUpperInvariant()),"uppercase digest");
Reject(canonical.Replace(digest,digest[..^1]),"short digest");
Reject(canonical.Replace(digest,new string('g',64)),"nonhex digest");
foreach(string extra in new[]{"tenantId","branchId","actorId","role","authorityId","mfaVerified","csrf","url","html","sql","price"})
    Reject(canonical[..^1]+",\""+extra+"\":\"untrusted\"}","unrecognized "+extra);
Need(Parse(new byte[]{0xff,0xff}) is null,"invalid UTF8");
Need(Parse(new byte[]{0xef,0xbb,0xbf}.Concat(Utf8(canonical)).ToArray()) is null,"BOM");
Need(Parse(new byte[MaxBodyBytes+1]) is null,"oversize");
var exact=Utf8(canonical.PadRight(MaxBodyBytes,' '));
Need(Parse(exact) is not null,"exact maximum");
Need(Parse(Utf8(canonical.PadRight(MaxBodyBytes+1,' '))) is null,"one above maximum");
const string origin="https://tenant.example.test";
bool Envelope(string? method="POST",string? type="application/json",long? length=500,
    bool query=false,bool transfer=false,bool encoding=false,bool authority=false,
    string[]? origins=null,string? verified=origin,bool browser=true,bool csrf=true,
    bool? cookie=null,bool authorization=false)=>
    AcceptEnvelope(method,type,length,query,transfer,encoding,authority,origins??[origin],verified,browser,csrf,cookie??browser,authorization);
Need(Envelope(),"valid exact browser origin and independently checked CSRF");
Need(Envelope(type:"Application/JSON"),"content type case allowed");
Need(Envelope(browser:false,origins:[],csrf:false),"non-browser without ambient credentials contract");
Need(!Envelope(method:"GET"),"method mismatch");
Need(!Envelope(type:"text/plain"),"content type mismatch");
Need(!Envelope(type:"application/json; charset=utf-8"),"unapproved media parameter");
Need(!Envelope(length:null),"missing length");
Need(!Envelope(length:1),"short length");
Need(!Envelope(length:MaxBodyBytes+1),"oversize length");
Need(!Envelope(query:true),"query forbidden");
Need(!Envelope(transfer:true),"transfer encoding forbidden");
Need(!Envelope(encoding:true),"content encoding forbidden");
Need(!Envelope(authority:true),"caller authority header forbidden");
Need(!Envelope(csrf:false),"browser csrf independently required");
Need(!Envelope(cookie:false),"browser without session cookie denied");
Need(!Envelope(authorization:true),"browser bearer and cookie combination denied");
Need(!Envelope(browser:false,origins:[],cookie:true),"non-browser ambient cookie denied");
Need(!Envelope(origins:["https://tenant.example.test."],verified:"https://tenant.example.test."),"trailing-dot origin denied");
Need(!Envelope(origins:[]),"browser missing origin");
Need(!Envelope(origins:[origin,origin]),"duplicate origins");
Need(!Envelope(origins:[origin+", https://other.example.test"]),"combined origins");
Need(!Envelope(origins:["null"]),"null origin");
Need(!Envelope(origins:["https://other.example.test"]),"cross tenant origin");
Need(!Envelope(origins:[origin+".other.example.test"]),"suffix alias");
Need(!Envelope(origins:[origin+":443"]),"port alias");
Need(!Envelope(origins:[origin+"/"]),"path alias");
Need(!Envelope(origins:[origin+"@other.example.test"]),"userinfo alias");
Need(!Envelope(origins:["http://tenant.example.test"],verified:"http://tenant.example.test"),"insecure verified origin");
Need(!Envelope(origins:[origin],verified:null),"unresolved server context");
var bytes=Utf8(canonical);
using(var body=new MemoryStream(bytes))
    Need(await ReadAsync(body,bytes.Length,CancellationToken.None) is not null,"exact stream");
using(var body=new MemoryStream(bytes))
{
    Need(await ReadAsync(body,MaxBodyBytes+1,CancellationToken.None) is null,"reject length before read");
    Need(body.Position==0,"invalid length consumes zero bytes");
}
using(var body=new MemoryStream(bytes))
    Need(await ReadAsync(body,bytes.Length+1,CancellationToken.None) is null,"truncated stream");
using(var body=new MemoryStream(bytes.Concat(new byte[]{32}).ToArray()))
    Need(await ReadAsync(body,bytes.Length,CancellationToken.None) is null,"extra byte denied");
using(var body=new MemoryStream(bytes))
{
    Need(await ReadAsync(body,bytes.Length,new CancellationToken(true)) is null,"cancelled before read");
    Need(body.Position==0,"cancelled read consumes zero bytes");
}
using(var body=new MemoryStream(exact))
    Need(await ReadAsync(body,exact.Length,CancellationToken.None) is not null,"maximum bounded stream");
Console.WriteLine($"PASS C07-03 I06: {checks} real .NET input/transport contract checks. No HTTP activation or authorization claim.");
