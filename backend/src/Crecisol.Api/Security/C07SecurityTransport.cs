using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Crecisol.Api.Security;

// Closed, reusable transport contract for future C07 operations. It is not
// registered as a route, authority resolver, session validator or CORS policy.
public sealed record C07IncidentWireIntent(Guid IncidentId,long ExpectedVersion,
    Guid RequestId,int Target,string EvidenceSha256)
{
    public override string ToString()=>"C07IncidentWireIntent[redacted;not_authority]";
}

public static class C07SecurityTransport
{
    public const int MaxBodyBytes=16*1024;
    private static readonly UTF8Encoding StrictUtf8=new(false,true);

    // All allowed origins must come from immutable verified server context.
    // Browser requests require the existing independently validated CSRF proof.
    // No Origin supplied by a caller establishes a tenant or grants authority.
    public static bool AcceptEnvelope(string? method,string? contentType,long? length,
        bool hasQuery,bool transferEncoding,bool contentEncoding,bool authorityHeader,
        IReadOnlyList<string> origins,string? verifiedOrigin,bool browser,bool csrfVerified,
        bool hasCookie,bool hasAuthorization)
    {
        if(method!="POST"||!string.Equals(contentType,"application/json",StringComparison.OrdinalIgnoreCase)||
           length is null or <2 or >MaxBodyBytes||hasQuery||transferEncoding||contentEncoding||
           authorityHeader||origins is null||origins.Count>1) return false;
        if(browser&&(!csrfVerified||origins.Count!=1||!hasCookie||hasAuthorization)) return false;
        if(!browser&&hasCookie) return false;
        if(origins.Count==0) return !browser;
        return IsCanonicalOrigin(verifiedOrigin)&&string.Equals(origins[0],verifiedOrigin,StringComparison.Ordinal);
    }

    private static bool IsCanonicalOrigin(string? value)
    {
        if(value is null||value.Length>300||!Uri.TryCreate(value,UriKind.Absolute,out var uri)||
           uri.Scheme!="https"||uri.HostNameType!=UriHostNameType.Dns||!uri.IsDefaultPort||
           uri.UserInfo.Length!=0||uri.AbsolutePath!="/"||uri.Query.Length!=0||uri.Fragment.Length!=0||
           uri.IdnHost.EndsWith(".",StringComparison.Ordinal)||uri.IdnHost.Contains('*'))
            return false;
        // No wildcard, suffix test, port alias or userinfo. The DNS name itself
        // is supplied by the protected resolver, not by request headers.
        return string.Equals(value,"https://"+uri.IdnHost,StringComparison.Ordinal);
    }

    private static bool CanonicalGuid(JsonElement value,out Guid id)
    {
        id=Guid.Empty;
        if(value.ValueKind!=JsonValueKind.String) return false;
        var raw=value.GetRawText();
        if(raw.Length!=38||raw.Contains('\\')) return false;
        var s=value.GetString();
        return Guid.TryParseExact(s,"D",out id)&&id!=Guid.Empty&&
            string.Equals(s,id.ToString("D"),StringComparison.Ordinal);
    }
    private static bool CanonicalPositive(JsonElement value,out long number)
    {
        number=0;
        if(value.ValueKind!=JsonValueKind.Number) return false;
        var raw=value.GetRawText();
        return raw.Length is >=1 and <=19&&raw[0] is >= '1' and <= '9'&&
            raw.All(char.IsAsciiDigit)&&value.TryGetInt64(out number)&&number>0;
    }
    private static bool CanonicalDigest(JsonElement value,out string digest)
    {
        digest="";
        if(value.ValueKind!=JsonValueKind.String||value.GetRawText().Length!=66||
           value.GetRawText().Contains('\\')) return false;
        var s=value.GetString();
        if(s is not {Length:64}||!s.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f')||
           !s.Any(c=>c!='0')) return false;
        digest=s;return true;
    }

    public static C07IncidentWireIntent? Parse(ReadOnlyMemory<byte> bytes)
    {
        if(bytes.Length is <2 or >MaxBodyBytes) return null;
        try
        {
            // Reject invalid UTF-8 before any JsonElement string materialization.
            // No BOM, comments, trailing comma, escaped/duplicate field aliases,
            // nested objects, authority fields, free HTML, URL or unbounded text.
            _=StrictUtf8.GetCharCount(bytes.Span);
            var scanner=new Utf8JsonReader(bytes.Span,new JsonReaderOptions
                {AllowTrailingCommas=false,CommentHandling=JsonCommentHandling.Disallow,MaxDepth=2});
            while(scanner.Read())
                if(scanner.TokenType==JsonTokenType.PropertyName&&scanner.ValueIsEscaped) return null;
            using var json=JsonDocument.Parse(bytes,new JsonDocumentOptions
            {AllowTrailingCommas=false,CommentHandling=JsonCommentHandling.Disallow,MaxDepth=2});
            if(json.RootElement.ValueKind!=JsonValueKind.Object) return null;
            var fields=new HashSet<string>(StringComparer.Ordinal);
            Guid id=Guid.Empty,request=Guid.Empty;
            long revision=0,target=0;
            string digest="";
            foreach(var field in json.RootElement.EnumerateObject())
            {
                if(!fields.Add(field.Name)) return null;
                switch(field.Name)
                {
                    case "incidentId":
                        if(!CanonicalGuid(field.Value,out id)) return null;break;
                    case "expectedVersion":
                        if(!CanonicalPositive(field.Value,out revision)||revision==long.MaxValue) return null;break;
                    case "requestId":
                        if(!CanonicalGuid(field.Value,out request)) return null;break;
                    case "target":
                        if(!CanonicalPositive(field.Value,out target)||target is <2 or >7) return null;break;
                    case "evidenceSha256":
                        if(!CanonicalDigest(field.Value,out digest)) return null;break;
                    default:return null;
                }
            }
            return fields.Count==5?new(id,revision,request,(int)target,digest):null;
        }
        catch(JsonException){return null;}
        catch(DecoderFallbackException){return null;}
        catch(InvalidOperationException){return null;}
        catch(ArgumentException){return null;}
    }

    // Content length is validated before allocation. Caller supplies request
    // cancellation/deadline. End-of-stream verification uses only one extra
    // byte, never unbounded buffering. No secrets are logged or returned.
    public static async ValueTask<C07IncidentWireIntent?> ReadAsync(Stream body,long? length,
        CancellationToken cancellationToken)
    {
        if(body is null||!body.CanRead||length is null or <2 or >MaxBodyBytes||
           cancellationToken.IsCancellationRequested) return null;
        var bytes=new byte[checked((int)length.Value)];
        var tail=new byte[1];
        try
        {
            await body.ReadExactlyAsync(bytes.AsMemory(),cancellationToken);
            if(await body.ReadAsync(tail.AsMemory(),cancellationToken)!=0) return null;
            if(cancellationToken.IsCancellationRequested) return null;
            return Parse(bytes);
        }
        catch(IOException){return null;}
        catch(OperationCanceledException){return null;}
        finally{CryptographicOperations.ZeroMemory(bytes);CryptographicOperations.ZeroMemory(tail);}
    }
}
