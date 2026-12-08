using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;

namespace Crecisol.C07DependentSecurity;

// Synthetic contracts for later modules. Values model already verified server
// state, never browser-supplied authority. Nothing is registered in the API.
internal sealed record Scope(Guid Tenant,Guid Actor,Guid Account,long Revision)
{
    public override string ToString()=>"Scope[redacted]";
    internal bool Valid=>Tenant!=Guid.Empty&&Actor!=Guid.Empty&&Account!=Guid.Empty&&Revision>0;
}
internal static class Common
{
    internal static bool Digest(string? s)=>s is {Length:64}&&s.Any(c=>c!='0')&&
        s.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    internal static bool Equal(string? a,string? b)=>Digest(a)&&Digest(b)&&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(a!),Convert.FromHexString(b!));
    internal static string Hash(ReadOnlySpan<byte> b)=>Convert.ToHexStringLower(SHA256.HashData(b));
    internal static bool Currency(string? c)=>c is "HNL" or "USD"; // fixture currencies only
    internal static bool Utc(DateTimeOffset t)=>t.Offset==TimeSpan.Zero&&t>DateTimeOffset.UnixEpoch;
    internal static bool Window(DateTimeOffset now,DateTimeOffset created,DateTimeOffset expires)=>
        Utc(now)&&Utc(created)&&Utc(expires)&&created<=now&&now<expires&&expires-created<=TimeSpan.FromMinutes(5);
    internal static byte[] Id(Guid id)=>id.ToByteArray(bigEndian:true);
}

internal sealed record Offer(Guid Tenant,Guid OfferId,long Revision,long UnitPrice,int Quantity,int TaxBasisPoints,
    string Currency,string TokenHash,DateTimeOffset Issued,DateTimeOffset Expires,bool Revoked)
{
    public override string ToString()=>"Offer[redacted]";
}
internal sealed record PaymentIntent(Scope Scope,Guid OfferId,long OfferRevision,Guid RequestId,Guid WebhookId,
    long ClaimedAmount,string Currency,string TokenHash)
{
    public override string ToString()=>"PaymentIntent[redacted]";
}
internal sealed record Receipt(long Amount,string Currency)
{
    public override string ToString()=>"Receipt[redacted;not_a_payment]";
}
internal sealed record RefundState(Scope Owner,Guid PaymentId,long Version,long Paid,long AlreadyRefunded,string Currency);
internal sealed record RefundIntent(Scope Author,Guid PaymentId,long Version,long Amount,string Currency,Guid RequestId);
internal sealed record RefundReview(RefundIntent Intent,Scope Reviewer,DateTimeOffset Issued,DateTimeOffset Expires,bool Authorized,bool MfaVerified);

internal static class Commerce
{
    // Non-negative integer minor units; tax rounded half-up, server price
    // and quantity. This fixture does not prescribe fiscal rules for C08/C12.
    internal static long? Amount(Offer? offer)
    {
        if(offer is null||offer.UnitPrice is <1 or >1_000_000_000||
           offer.Quantity is <1 or >1000||offer.TaxBasisPoints is <0 or >10000||
           !Common.Currency(offer.Currency)) return null;
        checked
        {
            long subtotal=offer.UnitPrice*offer.Quantity;
            return subtotal+(subtotal*offer.TaxBasisPoints+5000)/10000;
        }
    }
    internal static byte[] Canonical(PaymentIntent i)
    {
        using var stream=new MemoryStream();
        using(var w=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
        {
            w.Write("CRECISOL:C07:COMMERCIAL:FIXTURE:1");
            w.Write(Common.Id(i.Scope.Tenant));w.Write(Common.Id(i.Scope.Actor));
            w.Write(Common.Id(i.Scope.Account));w.Write(i.Scope.Revision);
            w.Write(Common.Id(i.OfferId));w.Write(i.OfferRevision);
            w.Write(Common.Id(i.RequestId));w.Write(Common.Id(i.WebhookId));
            w.Write(i.ClaimedAmount);w.Write(i.Currency);w.Write(Convert.FromHexString(i.TokenHash));
        }
        return stream.ToArray();
    }
    internal static Receipt? Evaluate(Offer? offer,PaymentIntent? i,byte[]? signature,byte[] key,DateTimeOffset now)
    {
        if(offer is null||i is null||i.Scope is not {Valid:true}||offer.Tenant!=i.Scope.Tenant||
           offer.OfferId==Guid.Empty||offer.OfferId!=i.OfferId||offer.Revision<=0||
           offer.Revision!=i.OfferRevision||offer.Revoked||i.RequestId==Guid.Empty||
           i.WebhookId==Guid.Empty||!Common.Window(now,offer.Issued,offer.Expires)||
           !Common.Equal(offer.TokenHash,i.TokenHash)||!Common.Currency(i.Currency)||
           offer.Currency!=i.Currency||key is not {Length:32}||!key.Any(x=>x!=0)||
           signature is not {Length:32}) return null;
        long? amount=Amount(offer);
        if(amount is null||amount!=i.ClaimedAmount) return null;
        if(!CryptographicOperations.FixedTimeEquals(signature,HMACSHA256.HashData(key,Canonical(i)))) return null;
        return new(amount.Value,offer.Currency);
    }

    internal static bool Refund(RefundState? s,RefundIntent? i,RefundReview? review,DateTimeOffset now)
    {
        return s is not null&&i is not null&&review is not null&&
            s.Owner is {Valid:true}&&i.Author is {Valid:true}&&review.Reviewer is {Valid:true}&&
            s.Owner==i.Author&&review.Reviewer.Tenant==s.Owner.Tenant&&
            review.Reviewer.Actor!=i.Author.Actor&&review.Reviewer.Account!=i.Author.Account&&
            i.PaymentId!=Guid.Empty&&i.PaymentId==s.PaymentId&&i.Version==s.Version&&s.Version>0&&
            s.Version<long.MaxValue&&i.RequestId!=Guid.Empty&&Common.Currency(s.Currency)&&
            i.Currency==s.Currency&&s.Paid>0&&s.AlreadyRefunded>=0&&s.AlreadyRefunded<=s.Paid&&
            i.Amount>0&&i.Amount<=s.Paid-s.AlreadyRefunded&&review.Intent==i&&review.Authorized&&review.MfaVerified&&
            Common.Window(now,review.Issued,review.Expires);
    }
}
internal enum Scan { Quarantine=1,Clean=2,Rejected=3,Unavailable=4 }
internal sealed record Media(Guid Tenant,Guid Id,long Revision,long Length,string Digest,string Type,Scan Scan,bool Private);
internal sealed record MediaGrant(Scope Scope,Guid MediaId,long MediaRevision,long AclRevision,
    string TokenHash,DateTimeOffset Issued,DateTimeOffset Expires,bool Active);
internal sealed record MediaAcl(Scope Scope,Guid MediaId,long MediaRevision,long Revision,bool CanRead);
internal static class PrivateContent
{
    internal const int MaxBytes=4096;
    private static readonly UTF8Encoding Utf8=new(false,true);
    // Closed text-only fixture. No HTML, SVG, image decode, CDN, scanner
    // service or URL fetch. Other formats require the later media module.
    internal static string? EncodeText(byte[]? bytes)
    {
        if(bytes is null||bytes.Length is <1 or >MaxBytes) return null;
        try
        {
            string value=Utf8.GetString(bytes);
            if(value.Any(c=>char.IsControl(c)&&c is not ('\n' or '\r' or '\t'))||
               value.Contains('\ufeff')||value.Contains('\u202e')||value.Contains('\u202d')) return null;
            return HtmlEncoder.Default.Encode(value);
        }
        catch(DecoderFallbackException){return null;}
    }
    internal static string? Read(Media? media,MediaAcl? acl,MediaGrant? grant,Scope? current,
        string tokenHash,byte[]? bytes,DateTimeOffset now)
    {
        if(media is null||acl is null||grant is null||current is not {Valid:true}||
           acl.Scope!=current||grant.Scope!=current||media.Tenant!=current.Tenant||
           media.Id==Guid.Empty||media.Revision<=0||acl.MediaId!=media.Id||grant.MediaId!=media.Id||
           acl.MediaRevision!=media.Revision||grant.MediaRevision!=media.Revision||
           acl.Revision<=0||grant.AclRevision!=acl.Revision||!acl.CanRead||!grant.Active||
           !media.Private||media.Scan!=Scan.Clean||media.Type!="text/plain"||
           !Common.Window(now,grant.Issued,grant.Expires)||!Common.Equal(grant.TokenHash,tokenHash)||
           bytes is null||media.Length!=bytes.Length||bytes.Length is <1 or >MaxBytes||
           !Common.Equal(media.Digest,Common.Hash(bytes))) return null;
        return EncodeText(bytes);
    }
}
internal enum Stage { Open=1,Diagnosed=2,Approved=3,Closed=4 }
internal sealed record CaseHead(Guid Tenant,Guid Id,long Version,Stage Stage,string ContentHash);
internal sealed record CaseIntent(Scope Author,Guid Id,long Version,Stage From,Stage To,Guid RequestId,string ContentHash,string? AttachmentHash);
internal sealed record CaseAcl(Scope Scope,Guid Id,long Version,bool MayTransition,bool MayRead);
internal sealed record CaseApproval(CaseIntent Intent,Scope Reviewer,Guid Id,DateTimeOffset Issued,DateTimeOffset Expires,bool Active,bool MfaVerified);
internal sealed record CaseAttachment(Guid Tenant,Guid CaseId,long Version,Scan Scan,string Digest);
internal static class Cases
{
    internal static bool CanRead(CaseHead? h,CaseAcl? acl,Scope? current)=>
        h is not null&&acl is not null&&current is {Valid:true}&&h.Tenant==current.Tenant&&
        h.Id!=Guid.Empty&&h.Version>0&&acl.Scope==current&&acl.Id==h.Id&&acl.Version==h.Version&&acl.MayRead;
    internal static bool Transition(CaseHead? h,CaseIntent? i,CaseAcl? acl,CaseApproval? approval,
        CaseAttachment? attachment,DateTimeOffset now)
    {
        if(!Common.Utc(now)||h is null||i is null||acl is null||!CanRead(h,acl,i.Author)||!acl.MayTransition||
           h.Id!=i.Id||h.Version!=i.Version||h.Version==long.MaxValue||h.Stage!=i.From||
           !Enum.IsDefined(h.Stage)||!Enum.IsDefined(i.To)||h.Stage==Stage.Closed||
           (int)i.To!=(int)h.Stage+1||i.RequestId==Guid.Empty||!Common.Equal(h.ContentHash,i.ContentHash)) return false;
        if(attachment is null&&i.AttachmentHash is not null) return false;
        if(attachment is not null&&(attachment.Tenant!=h.Tenant||attachment.CaseId!=h.Id||
           attachment.Version!=h.Version||attachment.Scan!=Scan.Clean||!Common.Equal(attachment.Digest,i.AttachmentHash))) return false;
        if(i.To==Stage.Diagnosed) return approval is null;
        if(i.To==Stage.Closed&&attachment is null) return false;
        return approval is not null&&approval.Intent==i&&approval.Id!=Guid.Empty&&approval.Active&&approval.MfaVerified&&
            approval.Reviewer is {Valid:true}&&approval.Reviewer.Tenant==h.Tenant&&
            approval.Reviewer.Actor!=i.Author.Actor&&approval.Reviewer.Account!=i.Author.Account&&
            Common.Window(now,approval.Issued,approval.Expires);
    }
}
