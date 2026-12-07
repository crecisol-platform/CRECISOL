/** C06-11: strict presentation-only decoding. No result is a grant.
 * Keep all selectors, revisions, challenges and reasons only in JS memory.
 */
export interface DelegationSelection {
  readonly branchId: string; readonly resourceId: string;
  readonly membershipId: string; readonly roleId: string;
}
export type RegisteredRoleCode='tenant-staff'|'tenant-viewer'|'tenant-branch-manager'|`tenant-custom-${string}`;
const builtInRoleCode=(v:unknown):v is 'tenant-staff'|'tenant-viewer'|'tenant-branch-manager'=>
  v==='tenant-staff'||v==='tenant-viewer'||v==='tenant-branch-manager';
export function isCustomRoleCode(v:unknown):v is `tenant-custom-${string}`{
  if(typeof v!=='string'||!v.startsWith('tenant-custom-')||v.length<16||v.length>38)return false;
  const suffix=v.slice(14);
  return /^[a-z]/.test(suffix)&&!/[^a-z0-9]/.test(suffix);
}
const registeredRoleCode=(v:unknown):v is RegisteredRoleCode=>builtInRoleCode(v)||isCustomRoleCode(v);
export interface DelegationInspection {
  readonly roleCode: RegisteredRoleCode;
  readonly roleRevision: string; readonly membershipRevision: string;
  readonly ceilingRevision: string; readonly grantRevision: string;
  readonly canAssign: boolean; readonly canRevoke: boolean;
  readonly maxExpiresAtUtc: string | null;
}
export interface DelegationCandidate extends DelegationSelection {
  readonly inspection: DelegationInspection;
}
export interface DelegationPage {
  readonly items: readonly DelegationCandidate[]; readonly nextCursor: string | null;
}
export interface DelegationIntent extends DelegationSelection {
  readonly command: 'assign' | 'revoke';
  readonly roleRevision: string; readonly membershipRevision: string;
  readonly ceilingRevision: string; readonly grantRevision: string;
  readonly expiresAtUtc: string; readonly reason: string;
}
export interface DelegationChallenge {
  readonly challenge: string; readonly expiresAtUtc: string;
}
const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const zero = '00000000-0000-0000-0000-000000000000';
const guid = (v: unknown): v is string => typeof v === 'string' && guidPattern.test(v) && v !== zero;
const revision = (v: unknown): v is string => typeof v === 'string' && /^[1-9][0-9]{0,18}$/.test(v) && BigInt(v) < 9223372036854775807n;
// Revisions are canonical decimal strings, never JS Number values.
const cycleRevision = (v: unknown, assigning: boolean): v is string => {
  if (typeof v !== 'string' || !/^(0|[1-9][0-9]{0,18})$/.test(v)) return false;
  const n=BigInt(v);
  return assigning ? n<=9223372036854775804n && n%2n===0n
                   : n>=1n && n<=9223372036854775805n && n%2n===1n;
};
const utc = (v: unknown): v is string => typeof v === 'string' &&
  /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|\+00:00)$/.test(v) &&
  Number.isFinite(Date.parse(v)) && new Date(Date.parse(v)).toISOString().slice(0,19)===v.slice(0,19);
const cursor = (v: unknown): v is string => typeof v === 'string' && /^[A-Za-z0-9+/]{134}==$/.test(v);
function exact(value: unknown, keys: readonly string[]): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('delegation_invalid');
  const r = value as Record<string, unknown>;
  if (Object.keys(r).length !== keys.length || !keys.every(k => Object.hasOwn(r, k))) throw new Error('delegation_invalid');
  return r;
}
export function decodeInspection(value: unknown): DelegationInspection {
  const r = exact(value, ['roleCode','roleRevision','membershipRevision','ceilingRevision','grantRevision','canAssign','canRevoke','maxExpiresAtUtc']);
  if (!registeredRoleCode(r['roleCode']) ||
      !revision(r['roleRevision']) || !revision(r['membershipRevision']) || !revision(r['ceilingRevision']) ||
      typeof r['canAssign'] !== 'boolean' || typeof r['canRevoke'] !== 'boolean' || r['canAssign'] === r['canRevoke'] ||
      !cycleRevision(r['grantRevision'], r['canAssign']) ||
      (r['canAssign'] ? !utc(r['maxExpiresAtUtc']) || Date.parse(r['maxExpiresAtUtc']) <= Date.now()
        : r['maxExpiresAtUtc'] !== null)) throw new Error('delegation_invalid');
  return Object.freeze({ ...r }) as unknown as DelegationInspection;
}
export function decodeDelegationPage(value: unknown): DelegationPage {
  const r = exact(value, ['items','nextCursor']);
  if (!Array.isArray(r['items']) || r['items'].length > 8 ||
      (r['nextCursor'] !== null && (r['items'].length !== 8 || !cursor(r['nextCursor'])))) throw new Error('delegation_invalid');
  const seen = new Set<string>();
  const items = r['items'].map(item => {
    const row = exact(item, ['branchId','resourceId','membershipId','roleId','inspection']);
    const b=row['branchId'], x=row['resourceId'], m=row['membershipId'], role=row['roleId'];
    if (!guid(b) || !guid(x) || !guid(m) || !guid(role)) throw new Error('delegation_invalid');
    const key = [b,x,m,role].join('/').toLowerCase();
    if (seen.has(key)) throw new Error('delegation_invalid');
    seen.add(key);
    return Object.freeze({branchId:b,resourceId:x,membershipId:m,roleId:role,inspection:decodeInspection(row['inspection'])});
  });
  return Object.freeze({items:Object.freeze(items),nextCursor:r['nextCursor'] as string | null});
}
export function decodeDelegationChallenge(value: unknown): DelegationChallenge {
  const r = exact(value,['challenge','expiresAtUtc']);
  const token=r['challenge'], expires=r['expiresAtUtc'];
  if (typeof token !== 'string' || !/^[0-9a-f]{64}$/i.test(token) || !utc(expires) ||
      Date.parse(expires) <= Date.now() || Date.parse(expires) > Date.now()+300_000) throw new Error('delegation_invalid');
  return Object.freeze({challenge:token,expiresAtUtc:expires});
}
export function decodeDelegationAccepted(value: unknown): void {
  const r=exact(value,['accepted']);
  if (r['accepted'] !== true) throw new Error('delegation_invalid');
}
export function exactSelection(row: DelegationSelection): DelegationSelection {
  return {branchId:row.branchId,resourceId:row.resourceId,membershipId:row.membershipId,roleId:row.roleId};
}
export function delegationRoleLabel(role: DelegationInspection['roleCode']): string {
  switch(role) {
    case 'tenant-staff': return 'Colaborador';
    case 'tenant-viewer': return 'Consulta';
    case 'tenant-branch-manager': return 'Responsable de sucursal';
    default:return isCustomRoleCode(role)?'Personalizado · '+role.slice(14):'Rol no disponible';
  }
}
export function delegationKey(row: DelegationSelection): string {
  return [row.branchId,row.resourceId,row.membershipId,row.roleId].join('/');
}
/** .NET round-trip UTC format, preserving the required microsecond bound. */
export function delegationExpiry(value: number): string {
  return new Date(value).toISOString().replace(/Z$/, '0000+00:00');
}

// Owner role management: exact selections returned by the authenticated
// backend. These references are not credentials and never become UI labels.
export interface OwnerRoleChoice {
  readonly authorityId:string; readonly approvalReference:string;
  readonly authorityRevision:'1'; readonly entitlementRevision:string;
  readonly roleId:string; readonly roleCode:DelegationInspection['roleCode'];
  readonly command:'create'|'retire'; readonly expectedRevision:'0'|'1';
}
export function decodeOwnerRoleCatalog(value:unknown,requestedCode?:string):readonly OwnerRoleChoice[] {
  const r=exact(value,['items']);
  if((requestedCode!==undefined&&!isCustomRoleCode(requestedCode))||
     !Array.isArray(r['items'])||r['items'].length>3||
     (requestedCode!==undefined&&r['items'].length>1))throw new Error('delegation_invalid');
  const codes=new Set<string>(),ids=new Set<string>();
  const choices=r['items'].map(item=>{
    const c=exact(item,['authorityId','approvalReference','authorityRevision','entitlementRevision',
      'roleId','roleCode','command','expectedRevision']);
    const authority=c['authorityId'],approval=c['approvalReference'],id=c['roleId'],role=c['roleCode'],er=c['entitlementRevision'];
    if(!guid(authority)||!guid(approval)||authority.toLowerCase()===approval.toLowerCase()||
       !guid(id)||ids.has(id.toLowerCase())||
       !registeredRoleCode(role)||(requestedCode===undefined?!builtInRoleCode(role):role!==requestedCode)||codes.has(role)||
       c['authorityRevision']!=='1'||typeof er!=='string'||!/^[1-9][0-9]{0,18}$/.test(er)||BigInt(er)>9223372036854775807n||
       (c['command']!=='create'&&c['command']!=='retire')||c['expectedRevision']!==(c['command']==='create'?'0':'1'))
      throw new Error('delegation_invalid');
    codes.add(role);ids.add(id.toLowerCase());
    return Object.freeze({...c}) as unknown as OwnerRoleChoice;
  });
  return Object.freeze(choices);
}
export function exactOwnerRoleChoice(choice:OwnerRoleChoice):OwnerRoleChoice {
  return Object.freeze({authorityId:choice.authorityId,approvalReference:choice.approvalReference,
    authorityRevision:choice.authorityRevision,entitlementRevision:choice.entitlementRevision,
    roleId:choice.roleId,roleCode:choice.roleCode,command:choice.command,expectedRevision:choice.expectedRevision});
}
export function decodeOwnerRoleReceipt(value:unknown,choice:OwnerRoleChoice):void {
  const r=exact(value,['roleId','revision','status']);
  if(!guid(r['roleId'])||r['roleId'].toLowerCase()!==choice.roleId.toLowerCase()||
     r['revision']!==(choice.command==='create'?'1':'2')||
     r['status']!==(choice.command==='create'?'created':'retired'))throw new Error('delegation_invalid');
}


/** Ceiling choices are maximum authorized intentions, not a direct grant.
 * A user may narrow issue flags and expiry, never broaden the server offer. */
export interface OwnerCeilingChoice {
  readonly authorityId:string; readonly approvalReference:string;
  readonly authorityRevision:'1'; readonly entitlementRevision:string;
  readonly command:'issue'|'revoke'; readonly expectedRevision:'0'|'1';
  readonly branchId:string; readonly resourceId:string; readonly membershipId:string;
  readonly membershipRevision:string; readonly accountRevision:string;
  readonly mayAssign:'true'|'false'; readonly mayRevoke:'true'|'false';
  readonly expiresAtUtc:string; readonly rootApprovalReference:string; readonly sourceGrantId:string;
  readonly sourceRevision:string; readonly priorIssueEventId:string;
}
export interface OwnerCeilingPage {
  readonly items:readonly OwnerCeilingChoice[]; readonly nextCursor:string|null;
}
const ceilingKeys=['authorityId','approvalReference','authorityRevision','entitlementRevision','command','expectedRevision',
  'branchId','resourceId','membershipId','membershipRevision','accountRevision','mayAssign','mayRevoke',
  'expiresAtUtc','rootApprovalReference','sourceGrantId','sourceRevision','priorIssueEventId'] as const;
const ownerRevision=(v:unknown):v is string=>typeof v==='string'&&/^[1-9][0-9]{0,18}$/.test(v)&&BigInt(v)<=9223372036854775807n;
const ownerCeilingExpiry=(v:unknown):v is string=>utc(v)&&
  /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{6}0\+00:00$/.test(v)&&Number.isFinite(Date.parse(v))&&Date.parse(v)>Date.now();
export function ownerCeilingKey(choice:OwnerCeilingChoice):string {
  return [choice.branchId,choice.resourceId,choice.membershipId].join('/').toLowerCase();
}
export function decodeOwnerCeilingPage(value:unknown):OwnerCeilingPage {
  const page=exact(value,['items','nextCursor']);
  if(!Array.isArray(page['items'])||page['items'].length>8||
     (page['nextCursor']!==null&&(page['items'].length!==8||typeof page['nextCursor']!=='string'||!/^[A-Za-z0-9+/]{112}$/.test(page['nextCursor']))))
    throw new Error('delegation_invalid');
  const seen=new Set<string>();
  const items=page['items'].map(value=>{
    const c=exact(value,ceilingKeys),a=c['authorityId'],p=c['approvalReference'];
    if(!guid(a)||!guid(p)||a.toLowerCase()===p.toLowerCase()||
       !guid(c['branchId'])||!guid(c['resourceId'])||!guid(c['membershipId'])||
       c['authorityRevision']!=='1'||!ownerRevision(c['entitlementRevision'])||
       !ownerRevision(c['membershipRevision'])||!ownerRevision(c['accountRevision'])||
       (c['mayAssign']!=='true'&&c['mayAssign']!=='false')||(c['mayRevoke']!=='true'&&c['mayRevoke']!=='false'))
      throw new Error('delegation_invalid');
    if(c['command']==='issue'){
      if(c['expectedRevision']!=='0'||(c['mayAssign']==='false'&&c['mayRevoke']==='false')||
         !ownerCeilingExpiry(c['expiresAtUtc'])||!guid(c['rootApprovalReference'])||!guid(c['sourceGrantId'])||
         !ownerRevision(c['sourceRevision'])||c['priorIssueEventId']!=='none')throw new Error('delegation_invalid');
    }else if(c['command']!=='revoke'||c['expectedRevision']!=='1'||c['mayAssign']!=='false'||c['mayRevoke']!=='false'||
      c['expiresAtUtc']!=='none'||c['rootApprovalReference']!=='none'||c['sourceGrantId']!=='none'||
      c['sourceRevision']!=='0'||!guid(c['priorIssueEventId']))throw new Error('delegation_invalid');
    const choice=Object.freeze({...c}) as unknown as OwnerCeilingChoice,key=ownerCeilingKey(choice);
    if(seen.has(key))throw new Error('delegation_invalid');
    seen.add(key);
    return choice;
  });
  return Object.freeze({items:Object.freeze(items),nextCursor:page['nextCursor'] as string|null});
}
export function exactOwnerCeilingChoice(choice:OwnerCeilingChoice):OwnerCeilingChoice {
  return Object.freeze({authorityId:choice.authorityId,approvalReference:choice.approvalReference,
    authorityRevision:choice.authorityRevision,entitlementRevision:choice.entitlementRevision,
    command:choice.command,expectedRevision:choice.expectedRevision,branchId:choice.branchId,resourceId:choice.resourceId,
    membershipId:choice.membershipId,membershipRevision:choice.membershipRevision,accountRevision:choice.accountRevision,
    mayAssign:choice.mayAssign,mayRevoke:choice.mayRevoke,expiresAtUtc:choice.expiresAtUtc,
    rootApprovalReference:choice.rootApprovalReference,sourceGrantId:choice.sourceGrantId,sourceRevision:choice.sourceRevision,
    priorIssueEventId:choice.priorIssueEventId});
}
export function narrowOwnerCeiling(choice:OwnerCeilingChoice,assign:boolean,revoke:boolean,minutes:number):OwnerCeilingChoice {
  if(choice.command==='revoke')return exactOwnerCeilingChoice(choice);
  if((!assign&&!revoke)||(assign&&choice.mayAssign!=='true')||(revoke&&choice.mayRevoke!=='true')||
     ![5,15,30,60].includes(minutes)||!ownerCeilingExpiry(choice.expiresAtUtc))throw new Error('delegation_invalid');
  const expires=Math.min(Date.now()+minutes*60_000,Date.parse(choice.expiresAtUtc));
  if(expires<=Date.now()+15_000)throw new Error('delegation_invalid');
  return exactOwnerCeilingChoice({...choice,mayAssign:assign?'true':'false',mayRevoke:revoke?'true':'false',
    expiresAtUtc:delegationExpiry(expires)});
}
export function decodeOwnerCeilingReceipt(value:unknown,choice:OwnerCeilingChoice):void {
  const r=exact(value,['eventId','revision','status']);
  if(!guid(r['eventId'])||r['revision']!==(choice.command==='issue'?'1':'2')||
     r['status']!==(choice.command==='issue'?'issued':'revoked'))throw new Error('delegation_invalid');
}
