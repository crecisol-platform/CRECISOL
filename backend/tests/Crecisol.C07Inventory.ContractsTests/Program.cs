using System.Collections;
using System.Reflection;
using System.Text.Json;
using Crecisol.Api.Modules.Identity;
using Crecisol.Application.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// Historical contract runners call every ContractsTests project without
// arguments. Resolve the same reviewed manifest from the executable's
// repository tree, independently of the current working directory.
if(args.Length>1) throw new ArgumentException("At most one reviewed inventory path is allowed.");
const string manifestRelative="docs/c07/C07_03_I08_INVENTARIO_IDENTIDAD.json";
DirectoryInfo? root=new(AppContext.BaseDirectory);
while(root is not null&&(!File.Exists(Path.Combine(root.FullName,"AGENTS.md"))||
      !File.Exists(Path.Combine(root.FullName,manifestRelative))))
    root=root.Parent;
if(root is null) throw new InvalidOperationException("Reviewed CRECISOL inventory not found.");
string manifestPath=Path.GetFullPath(Path.Combine(root.FullName,manifestRelative));
if(args.Length==1&&!string.Equals(Path.GetFullPath(args[0]),manifestPath,StringComparison.Ordinal))
    throw new ArgumentException("Only the reviewed repository inventory is allowed.");
using var json=JsonDocument.Parse(File.ReadAllBytes(manifestPath));
var rows=json.RootElement.GetProperty("rows").EnumerateArray().Select(r=>new Row(
    r.GetProperty("method").GetString()!,r.GetProperty("path").GetString()!,
    r.GetProperty("flags").EnumerateArray().Select(x=>x.GetString()!).ToArray())).ToArray();
var flags=rows.SelectMany(r=>r.Flags).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
if(rows.Length!=127||rows.Count(r=>r.Flags.Length==0)!=75||flags.Length!=25||
   rows.Select(r=>r.Key).Distinct(StringComparer.Ordinal).Count()!=rows.Length)
    throw new InvalidOperationException("Unexpected reviewed inventory shape.");
var existing=Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
    .Where(p=>p.Key is string k&&k.StartsWith("CRECISOL_C06_",StringComparison.Ordinal))
    .ToDictionary(p=>(string)p.Key,p=>(string?)p.Value,StringComparer.Ordinal);
int checks=0;
int profiles=0;
void Need(bool valid,string label)
{
    if(!valid) throw new InvalidOperationException("C07 I08 NO-GO: "+label);
    checks++;
}
async Task Verify(string label,IEnumerable<string> enabled,string activeValue="true")
{
    var active=enabled.ToHashSet(StringComparer.Ordinal);
    foreach(var name in flags) Environment.SetEnvironmentVariable(name,active.Contains(name)?activeValue:"false");
    var expected=rows.Where(r=>r.Flags.All(f=>activeValue=="true"&&active.Contains(f)))
        .Select(r=>r.Key).ToHashSet(StringComparer.Ordinal);
    var builder=WebApplication.CreateBuilder(new WebApplicationOptions
    {Args=[],EnvironmentName="Production",ApplicationName=typeof(OperationalIdentityModule).Assembly.GetName().Name});
    builder.Logging.ClearProviders();
    // Actual mapping code, deliberately no production composition or DB.
    // Route enumeration never calls this sentinel. No listener is started.
    builder.Services.AddSingleton(DispatchProxy.Create<IOperationalIdentityFlow,NeverFlow>());
    await using var app=builder.Build();
    app.MapLocalOperationalIdentity();
    var endpoints=((IEndpointRouteBuilder)app).DataSources.SelectMany(s=>s.Endpoints).ToArray();
    var actual=new HashSet<string>(StringComparer.Ordinal);
    foreach(var endpoint in endpoints)
    {
        if(endpoint is not RouteEndpoint route)
            throw new InvalidOperationException("Unexpected non-route endpoint.");
        var method=route.Metadata.GetMetadata<HttpMethodMetadata>();
        var raw=route.RoutePattern.RawText;
        if(method is null||method.HttpMethods.Count!=1||method.HttpMethods[0]!="POST"||raw is null||
           route.RoutePattern.Parameters.Count!=0)
            throw new InvalidOperationException("Unexpected method or parameterized route.");
        Need(actual.Add("POST "+raw),label+": duplicate endpoint");
    }
    if(!actual.SetEquals(expected))
    {
        Console.WriteLine("Missing reviewed paths: "+string.Join(",",expected.Except(actual)));
        Console.WriteLine("Unexpected paths: "+string.Join(",",actual.Except(expected)));
        throw new InvalidOperationException("Registration inventory mismatch: "+label);
    }
    Need(actual.Count==expected.Count,label+": exact route count");
    profiles++;
    Console.WriteLine("PASS C07 I08 endpoint profile "+label+" routes="+actual.Count);
}
try
{
    // Unknown inherited C06 lab variables do not influence a disposable test.
    foreach(var name in existing.Keys) Environment.SetEnvironmentVariable(name,null);
    await Verify("all-off",[]);
    await Verify("all-on",flags);
    await Verify("invalid-uppercase",flags,"TRUE");
    await Verify("invalid-numeric",flags,"1");
    foreach(var flag in flags)
    {
        await Verify("only-"+flag,[flag]);
        await Verify("without-"+flag,flags.Where(f=>f!=flag));
    }
    var combinations=rows.Where(r=>r.Flags.Length>0)
        .Select(r=>string.Join("|",r.Flags.Order(StringComparer.Ordinal)))
        .Distinct(StringComparer.Ordinal).ToArray();
    foreach(var combination in combinations)
        await Verify("group-"+combination,combination.Split('|'));
    Need(NeverFlow.Calls==0,"no use case invoked");
    Console.WriteLine($"PASS C07-03 I08: {profiles} actual ASP.NET registration profiles, {checks} route assertions; 127 reviewed paths, 25 flags; no listener, DB or authority claim.");
}
finally
{
    foreach(var flag in flags) Environment.SetEnvironmentVariable(flag,null);
    foreach(var p in existing) Environment.SetEnvironmentVariable(p.Key,p.Value);
}

internal sealed record Row(string Method,string Path,string[] Flags)
{
    internal string Key=>Method+" "+Path;
}
// DispatchProxy must derive a generated class from this public, unsealed base.
public class NeverFlow : DispatchProxy
{
    public static int Calls;
    protected override object? Invoke(MethodInfo? targetMethod,object?[]? args)
    {
        Interlocked.Increment(ref Calls);
        throw new InvalidOperationException("Route inventory must not execute identity.");
    }
}
