using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;

namespace Crecisol.Infrastructure.Identity;

// Laboratory writer only. HTTP, when independently opted in, projects
// closed Application receipts; no normative authority is registered.
// C05 authentication and TOTP remain in the transactional flow.
public sealed partial class MySqlOperationalIdentityFlow
{
    private sealed record OwnerRoleSelection(C06RoleAdminIntent Intent,string? Challenge,string? Code)
    {
        public override string ToString()=>"OwnerRoleSelection[redacted]";
    }
    private static OwnerRoleSelection? ParseOwnerRole(OperationalIdentityRequest r,TenantId tenant)
    {
        bool confirm=r.Operation=="owner/roles/confirm";
        string[] names=["authorityId","approvalReference","authorityRevision","entitlementRevision",
            "roleId","roleCode","command","expectedRevision"];
        if(r.Fields.Count!=names.Length+(confirm?2:0)||
           names.Any(n=>!r.Fields.TryGetValue(n,out var value)||value is null||value.Length is <1 or >64))
            return null;
        if(!Guid.TryParseExact(r.Fields["authorityId"],"D",out var authority)||authority==Guid.Empty||
           !Guid.TryParseExact(r.Fields["approvalReference"],"D",out var approval)||approval==Guid.Empty||
           !Guid.TryParseExact(r.Fields["roleId"],"D",out var role)||role==Guid.Empty||
           !C06RegisteredRoleCode.IsValid(r.Fields["roleCode"]))return null;
        static long Revision(string value)=>long.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var n)&&
            n>=0&&value==n.ToString(CultureInfo.InvariantCulture)?n:-1;
        var revision=Revision(r.Fields["authorityRevision"]);var entitlement=Revision(r.Fields["entitlementRevision"]);
        var expected=Revision(r.Fields["expectedRevision"]);
        var command=r.Fields["command"] switch
        {
            "create"=>C06RoleAdminCommand.Create,"retire"=>C06RoleAdminCommand.Retire,_=>(C06RoleAdminCommand)0
        };
        if(revision!=1||entitlement<=0||!Enum.IsDefined(command)||
           expected!=(command==C06RoleAdminCommand.Create?0:1)||
           (confirm&&(!r.Fields.TryGetValue("challenge",out var challenge)||challenge is not {Length:64}||!challenge.All(Uri.IsHexDigit)||
           !r.Fields.TryGetValue("code",out var code)||code is not {Length:6}||!code.All(char.IsAsciiDigit))))return null;
        return new(new(new(tenant,authority,revision,approval,entitlement),expected,command,role,r.Fields["roleCode"]),
            confirm?r.Fields["challenge"].ToUpperInvariant():null,confirm?r.Fields["code"]:null);
    }
    private static C06AdministeredRole? OwnerRoleRow(Dictionary<string,object>? row)
    {
        if(row is null)return null;
        return new(DbTenant(Bytes(row,"tenant_id")),DbId(Bytes(row,"role_id")),Text(row,"role_code"),Number(row,"revision"),
            Utc(row,"created_at_utc"),row["retired_at_utc"] is DBNull?null:Utc(row,"retired_at_utc"));
    }
    private static async Task<(C06AdministeredRole? ById,C06AdministeredRole? ByCode)> LockOwnerRole(Unit u,C06RoleAdminIntent i)
    {
        var tenant=i.Binding.Tenant.Value.ToByteArray(true);
        // Two exact unique-key lookups, including absent-key range locks.
        var byId=await u.One("""
            SELECT tenant_id,role_id,role_code,revision,created_at_utc,retired_at_utc
            FROM c06_delegation_role WHERE tenant_id=@t AND role_id=@role FOR SHARE
            """,("t",tenant),("role",i.RoleId.ToByteArray(true)));
        var byCode=await u.One("""
            SELECT tenant_id,role_id,role_code,revision,created_at_utc,retired_at_utc
            FROM c06_delegation_role WHERE tenant_id=@t AND role_code=@code FOR SHARE
            """,("t",tenant),("code",i.RoleCode));
        return (OwnerRoleRow(byId),OwnerRoleRow(byCode));
    }

    // Bounded discovery for the exact existing writer. No raw directory,
    // private payload, challenge, grant or factor consumption. The writer
    // re-reads all sources and requires its own operation-specific MFA.
    private async Task<OperationalIdentityResult> C06OwnerRoleCatalogRead(Unit u,byte[] tenant,byte[] actor,
        Dictionary<string,object> account,Dictionary<string,object> member,Dictionary<string,object> session,
        Dictionary<string,object> sessionFactor,int idle,OperationalIdentityRequest r,CancellationToken ct)
    {
        var customCode=r.Fields.TryGetValue("roleCode",out var requestedCode)?requestedCode:null;
        if(Environment.GetEnvironmentVariable("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED")!="true"||
           !r.Host.EndsWith(".example.test",StringComparison.Ordinal)||!u.VerifiedActor||u.VerifiedHost is null||
           Text(member,"role_code") is not ("OWNER" or "tenant-owner")||
           (r.Fields.Count!=0&&(r.Fields.Count!=1||!C06RegisteredRoleCode.IsCustom(customCode)))||
           !await HasCurrentTerms(u,tenant,actor))return new(false);
        var stepFactor=await u.One("""
            SELECT factor_id,factor_revision FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_kind=1
              AND factor_state=1 AND revoked_at_utc IS NULL FOR SHARE
            """,("a",actor));
        var clock=await u.One("SELECT UTC_TIMESTAMP(6) AS trusted_now_utc");
        if(stepFactor is null||clock is null)return new(false);
        var now=Utc(clock,"trusted_now_utc");
        var identity=ResolveC06TenantContextFromLockedRows(u.VerifiedHost,tenant,account,member,session,sessionFactor,idle,now);
        var membership=Bytes(member,"membership_id");
        // For each of the two actions select one eligible live approval,
        // preferring the latest expiry, then a stable key. Never enumerate
        // or return alternative approvals. ReadAuthority revalidates the
        // exact selected row with all canonical checks and locks.
        async Task<(C06OwnerAdminBinding Binding,C06OwnerAdminContext Context)?> Source(C06RoleAdminCommand command)
        {
            var mask=command==C06RoleAdminCommand.Create?1:2;
            var row=await u.One("""
                SELECT au.authority_id,au.approval_ref,au.revision,au.entitlement_revision
                FROM c06_owner_admin_authority au
                JOIN c06_delegation_lab_entitlement e ON e.tenant_id=au.tenant_id
                WHERE au.tenant_id=@t AND au.owner_account_id=@a AND au.owner_membership_id=@m
                  AND au.account_revision=@ar AND au.membership_revision=@mr
                  AND au.revision=1 AND au.revoked_at_utc IS NULL
                  AND au.action_mask IN(1,2,3) AND (au.action_mask & @mask)=@mask
                  AND au.branch_id IS NULL AND au.resource_id IS NULL AND au.action_id IS NULL
                  AND au.may_assign=0 AND au.may_revoke=0
                  AND au.recorded_at_utc<=@now AND au.valid_from_utc<=@now AND au.valid_until_utc>@now
                  AND au.valid_from_utc>=@memberFrom AND au.valid_until_utc<=@memberUntil
                  AND e.enabled=1 AND e.revision=au.entitlement_revision
                  AND e.valid_from_utc<=au.valid_from_utc AND e.valid_until_utc>=au.valid_until_utc
                ORDER BY au.valid_until_utc DESC,au.authority_id
                LIMIT 1 FOR SHARE
                """,("t",tenant),("a",actor),("m",membership),("ar",identity.AccountRevision),("mr",identity.MembershipRevision),
                ("mask",mask),("now",now.UtcDateTime),("memberFrom",Utc(member,"granted_at_utc").UtcDateTime),
                ("memberUntil",Utc(member,"expires_at_utc").UtcDateTime));
            if(row is null)return null;
            var binding=new C06OwnerAdminBinding(identity.TenantId,DbId(Bytes(row,"authority_id")),
                Number(row,"revision"),DbId(Bytes(row,"approval_ref")),Number(row,"entitlement_revision"));
            var source=await u.OwnerAuthoritySources().ReadAuthorityAsync(identity,binding,null,ct);
            if(source is null)return null;
            return (binding,new C06OwnerAdminContext(identity,Text(member,"role_code"),source.OwnerMembershipUntilUtc,
                DbId(Bytes(session,"session_id")),DbId(Bytes(stepFactor,"factor_id")),Number(stepFactor,"factor_revision"),
                source.Authority,source.Entitlement,null,now));
        }
        var create=await Source(C06RoleAdminCommand.Create);
        var retire=await Source(C06RoleAdminCommand.Retire);
        var items=new List<C06OwnerRoleChoice>(3);
        var codes=customCode is null?new[]{"tenant-staff","tenant-viewer","tenant-branch-manager"}:new[]{customCode};
        foreach(var code in codes)
        {
            ct.ThrowIfCancellationRequested();
            var role=OwnerRoleRow(await u.One("""
                SELECT tenant_id,role_id,role_code,revision,created_at_utc,retired_at_utc
                FROM c06_delegation_role WHERE tenant_id=@t AND role_code=@code FOR SHARE
                """,("t",tenant),("code",code)));
            if(role is not null&&(role.Revision!=1||role.RetiredAtUtc is not null))continue;
            var source=role is null?create:retire;
            if(source is not { } selected)continue;
            var command=role is null?C06RoleAdminCommand.Create:C06RoleAdminCommand.Retire;
            var intent=new C06RoleAdminIntent(selected.Binding,role is null?0:1,command,role?.RoleId??Guid.NewGuid(),code);
            var locked=await LockOwnerRole(u,intent);
            var evidence=new C06LockedRoleAdminEvidence(selected.Context,intent,locked.ById,locked.ByCode);
            if(!C06OwnerAdministrationPolicy.CanPrepareRole(evidence))continue;
            items.Add(new(intent.Binding.AuthorityId,intent.Binding.ApprovalReference,"1",
                intent.Binding.EntitlementRevision.ToString(CultureInfo.InvariantCulture),intent.RoleId,code,
                command==C06RoleAdminCommand.Create?"create":"retire",intent.ExpectedRevision.ToString(CultureInfo.InvariantCulture)));
        }
        return new(true,new C06OwnerRoleCatalog(items));
    }

    private byte[] OwnerRoleBinding(C06LockedRoleAdminEvidence e,string host,Dictionary<string,object> sessionFactor)
    {
        using var stream=new MemoryStream();using var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        var i=e.Intent;var c=e.Context;var id=c.Identity;var a=c.Authority;var ent=c.Entitlement;
        void GuidValue(Guid value)=>writer.Write(value.ToByteArray(true));
        writer.Write("CRECISOL/C06/owner-role/confirmation/v1");
        writer.Write(host);GuidValue(id.TenantId.Value);GuidValue(id.ActorId.Value);GuidValue(id.MembershipId);GuidValue(c.SessionId);
        writer.Write(id.SessionRevision);writer.Write(id.AccountRevision);writer.Write(id.MembershipRevision);
        writer.Write(id.HostRevision);writer.Write(id.TenantCatalogRevision);
        writer.Write(Bytes(sessionFactor,"factor_id"));writer.Write(Number(sessionFactor,"factor_revision"));
        GuidValue(c.FactorId);writer.Write(c.FactorRevision);writer.Write(c.OwnerRole);
        GuidValue(a.AuthorityId);writer.Write(a.Revision);GuidValue(a.ApprovalReference);writer.Write((int)a.Actions);
        writer.Write(a.FromUtc.UtcTicks);writer.Write(a.UntilUtc.UtcTicks);writer.Write(ent.Revision);
        writer.Write(ent.FromUtc.UtcTicks);writer.Write(ent.UntilUtc.UtcTicks);writer.Write(c.OwnerMembershipUntilUtc.UtcTicks);
        GuidValue(i.RoleId);writer.Write(i.RoleCode);writer.Write((int)i.Command);writer.Write(i.ExpectedRevision);
        writer.Write(e.ExistingById is not null);
        if(e.ExistingById is { } existing){writer.Write(existing.Revision);writer.Write(existing.CreatedAtUtc.UtcTicks);}
        writer.Flush();var data=stream.ToArray();
        try{return HMACSHA256.HashData(tokenKey,data);}
        finally{CryptographicOperations.ZeroMemory(data);if(stream.TryGetBuffer(out var buffer))CryptographicOperations.ZeroMemory(buffer.AsSpan());}
    }

    private async Task<OperationalIdentityResult> C06OwnerRoleTransition(Unit u,byte[] tenant,byte[] actor,
        Dictionary<string,object> account,Dictionary<string,object> member,Dictionary<string,object> session,
        Dictionary<string,object> sessionFactor,int idle,OperationalIdentityRequest r,CancellationToken ct)
    {
        if(Environment.GetEnvironmentVariable("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED")!="true"||
           !r.Host.EndsWith(".example.test",StringComparison.Ordinal)||!u.VerifiedActor||u.VerifiedHost is null||
           !await HasCurrentTerms(u,tenant,actor))return new(false);
        var selected=ParseOwnerRole(r,DbTenant(tenant));if(selected is null)return new(false);
        var i=selected.Intent;
        var stepFactor=await u.One("""
            SELECT * FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_kind=1
              AND factor_state=1 AND revoked_at_utc IS NULL FOR UPDATE
            """,("a",actor));
        if(stepFactor is null)return new(false);
        var clock=await u.One("SELECT UTC_TIMESTAMP(6) AS trusted_now_utc");
        if(clock is null)return new(false);
        var now=Utc(clock,"trusted_now_utc");
        var identity=ResolveC06TenantContextFromLockedRows(u.VerifiedHost,tenant,account,member,session,sessionFactor,idle,now);
        var source=await u.OwnerAuthoritySources().ReadAuthorityAsync(identity,i.Binding,null,ct);
        if(source is null)return new(false);
        var rows=await LockOwnerRole(u,i);
        var sessionId=Bytes(session,"session_id");var membership=Bytes(member,"membership_id");var factorId=Bytes(stepFactor,"factor_id");
        var context=new C06OwnerAdminContext(identity,Text(member,"role_code"),source.OwnerMembershipUntilUtc,DbId(sessionId),
            DbId(factorId),Number(stepFactor,"factor_revision"),source.Authority,source.Entitlement,null,now);
        var evidence=new C06LockedRoleAdminEvidence(context,i,rows.ById,rows.ByCode);
        if(!C06OwnerAdministrationPolicy.CanPrepareRole(evidence))return new(false);
        var binding=OwnerRoleBinding(evidence,r.Host,sessionFactor);
        try
        {
            if(r.Operation=="owner/roles/prepare")
            {
                var pending=await u.One("""
                    SELECT COUNT(*) AS pending FROM c06_owner_role_confirmation
                    WHERE tenant_id=@t AND session_id=@s AND consumed_at_utc IS NULL AND expires_at_utc>UTC_TIMESTAMP(6)
                    """,("t",tenant),("s",sessionId));
                if(pending is null||Number(pending,"pending")>=3)return new(false);
                var until=new[]{now.AddMinutes(5),context.Authority.UntilUtc,context.Entitlement.UntilUtc,
                    context.OwnerMembershipUntilUtc,Utc(session,"expires_at_utc")}.Min();
                if(until<=now)return new(false);
                var challenge=Token();var hash=Digest("c06-owner-role-challenge",challenge);
                try
                {
                    if(await u.Run("""
                        INSERT INTO c06_owner_role_confirmation
                        (tenant_id,challenge_hmac,owner_account_id,owner_membership_id,session_id,session_revision,
                         account_revision,membership_revision,factor_id,factor_revision,host_revision,catalog_revision,
                         authority_id,approval_ref,authority_revision,entitlement_revision,role_id,role_code,
                         command_code,expected_revision,binding_hmac,issued_at_utc,expires_at_utc)
                        VALUES(@t,@h,@a,@m,@s,@sr,@ar,@mr,@f,@fr,@hr,@cr,@authority,@approval,@aur,@er,@role,@code,@command,
                         @expected,@binding,@now,@until)
                        """,("t",tenant),("h",hash),("a",actor),("m",membership),("s",sessionId),
                        ("sr",identity.SessionRevision),("ar",identity.AccountRevision),("mr",identity.MembershipRevision),
                        ("f",factorId),("fr",context.FactorRevision),("hr",identity.HostRevision),("cr",identity.TenantCatalogRevision),
                        ("authority",i.Binding.AuthorityId.ToByteArray(true)),("approval",i.Binding.ApprovalReference.ToByteArray(true)),
                        ("aur",i.Binding.AuthorityRevision),("er",i.Binding.EntitlementRevision),("role",i.RoleId.ToByteArray(true)),
                        ("code",i.RoleCode),("command",(int)i.Command),("expected",i.ExpectedRevision),
                        ("binding",binding),("now",now.UtcDateTime),("until",until.UtcDateTime))!=1)
                        throw new InvalidOperationException("Owner role preparation not appended.");
                    return new(true,new C06OwnerAdminPreparation(challenge,until));
                }
                finally{CryptographicOperations.ZeroMemory(hash);}
            }
            var h=Digest("c06-owner-role-challenge",selected.Challenge!);
            try
            {
                var proof=await u.One("""
                    SELECT binding_hmac FROM c06_owner_role_confirmation
                    WHERE tenant_id=@t AND challenge_hmac=@h AND owner_account_id=@a AND owner_membership_id=@m
                      AND session_id=@s AND consumed_at_utc IS NULL AND expires_at_utc>UTC_TIMESTAMP(6) FOR UPDATE
                    """,("t",tenant),("h",h),("a",actor),("m",membership),("s",sessionId));
                if(proof is null||!CryptographicOperations.FixedTimeEquals(Bytes(proof,"binding_hmac"),binding))
                    return new(false);
                if(!await Reserve(tenant,"stepup:"+Hex(actor),8,ct)||
                   !await AcceptTotp(u,actor,stepFactor,selected.Code!,activate:false))return new(false);
                var accepted=await u.One("""
                    SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_id=@f
                      AND factor_revision=@revision FOR UPDATE
                    """,("a",actor),("f",factorId),("revision",context.FactorRevision));
                if(accepted is null||accepted["last_accepted_step"] is DBNull)
                    throw new InvalidOperationException("Owner role factor step unavailable.");
                if(await u.Run("""
                    UPDATE c06_owner_role_confirmation SET consumed_at_utc=@now,accepted_step=@step
                    WHERE tenant_id=@t AND challenge_hmac=@h AND owner_account_id=@a AND owner_membership_id=@m
                      AND session_id=@s AND consumed_at_utc IS NULL AND expires_at_utc>UTC_TIMESTAMP(6)
                    """,("t",tenant),("h",h),("a",actor),("m",membership),("s",sessionId),
                    ("now",now.UtcDateTime),("step",Number(accepted,"last_accepted_step")))!=1)
                    throw new InvalidOperationException("Owner role confirmation changed.");
                var proved=context with {Proof=new(i,identity.TenantId,identity.ActorId,identity.MembershipId,context.SessionId,
                    identity.SessionRevision,identity.AccountRevision,identity.MembershipRevision,context.FactorId,
                    context.FactorRevision,identity.HostRevision,identity.TenantCatalogRevision,now)};
                var decision=C06OwnerAdministrationPolicy.DecideRole(evidence with {Context=proved});
                if(decision is null)throw new InvalidOperationException("Owner role proof denied.");
                // Definer trigger performs exact role CAS. Runtime principal
                // has no INSERT/UPDATE on the role table. Any late failure
                // aborts this transaction, including factor replay state.
                if(await u.Run("""
                    INSERT INTO c06_owner_role_event(tenant_id,event_id,challenge_hmac,role_id,revision,recorded_at_utc)
                    VALUES(@t,@event,@h,@role,@revision,@now)
                    """,("t",tenant),("event",Guid.NewGuid().ToByteArray(true)),("h",h),("role",i.RoleId.ToByteArray(true)),
                    ("revision",decision.NextRevision),("now",now.UtcDateTime))!=1)
                    throw new InvalidOperationException("Owner role event not appended.");
                var stored=await LockOwnerRole(u,i);var role=stored.ById;
                if(role is null||stored.ByCode!=role||role.Revision!=decision.NextRevision||
                   role.Tenant!=identity.TenantId||role.RoleId!=i.RoleId||role.RoleCode!=i.RoleCode||
                   (i.Command==C06RoleAdminCommand.Create?(role.CreatedAtUtc!=now||role.RetiredAtUtc is not null):
                     (role.CreatedAtUtc!=rows.ById!.CreatedAtUtc||role.RetiredAtUtc!=now)))
                    throw new InvalidOperationException("Owner role event receipt mismatch.");
                // ExecuteCoreAsync appends the C05 audit and commits once.
                return new(true,new C06OwnerRoleReceipt(i.RoleId,decision.NextRevision.ToString(CultureInfo.InvariantCulture),
                    i.Command==C06RoleAdminCommand.Create?"created":"retired"));
            }
            finally{CryptographicOperations.ZeroMemory(h);}
        }
        finally{CryptographicOperations.ZeroMemory(binding);}
    }
}
