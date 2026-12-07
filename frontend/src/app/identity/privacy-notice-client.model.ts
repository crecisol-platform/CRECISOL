import {isPrivacyRight,isPrivacyCategory,type PrivacyRight,type PrivacyCategory} from './privacy-request-client.model';

/** Subject-only structured notice. Never an effect, legal fulfilment or
 * authority to inspect the underlying private record. */
export const privacyNoticeStatuses=['evidence-requested','deferred','non-applicability-recorded'] as const;
export type PrivacyNoticeStatus=typeof privacyNoticeStatuses[number];
export interface PrivacyNoticeReceipt{
  readonly requestId:string;readonly publicationId:string;readonly revision:string;
  readonly status:PrivacyNoticeStatus;readonly recordedAtUtc:string;readonly disposition:'pending';
}
const idPattern=/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
function validId(v:unknown):v is string{
  return typeof v==='string'&&idPattern.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
}
export function decodePrivacyNotice(value:unknown,requestId:string):PrivacyNoticeReceipt{
  if(!value||typeof value!=='object'||Array.isArray(value)||!validId(requestId))throw new Error('notice_invalid');
  const r=value as Record<string,unknown>,keys=['requestId','publicationId','revision','status','recordedAtUtc','disposition'];
  if(Object.keys(r).length!==keys.length||!keys.every(k=>Object.hasOwn(r,k)))throw new Error('notice_invalid');
  const q=r['requestId'],p=r['publicationId'],revision=r['revision'],status=r['status'],date=r['recordedAtUtc'];
  if(!validId(q)||q.toLowerCase()!==requestId.toLowerCase()||!validId(p)||
     typeof revision!=='string'||!/^[1-9]\d{0,18}$/.test(revision)||BigInt(revision)>9223372036854775807n||
     typeof status!=='string'||!(privacyNoticeStatuses as readonly string[]).includes(status)||
     typeof date!=='string'||!/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|\+00:00)$/.test(date)||
     !Number.isFinite(Date.parse(date))||Date.parse(date)<=0||Date.parse(date)>Date.now()+1000||
     new Date(Date.parse(date)).toISOString().slice(0,19)!==date.slice(0,19)||
     r['disposition']!=='pending')throw new Error('notice_invalid');
  return Object.freeze({requestId:q,publicationId:p,revision,status:status as PrivacyNoticeStatus,recordedAtUtc:date,disposition:'pending'});
}
export function privacyNoticeLabel(status:PrivacyNoticeStatus):string{
  switch(status){
    case 'evidence-requested':return 'Se requiere evidencia adicional';
    case 'deferred':return 'Revisión aplazada';
    case 'non-applicability-recorded':return 'Aviso de no aplicabilidad registrado';
  }
}

/** Presentation only: the registered code remains available in publication details. */
export function privacyMembershipRoleLabel(code:string):string{
  switch(code){
    case 'MEMBER':return 'Miembro básico';
    case 'OWNER':case 'tenant-owner':return 'Propietario';
    case 'ADMIN':case 'tenant-admin':return 'Administrador';
    case 'STAFF':case 'tenant-staff':return 'Personal';
    case 'VIEWER':case 'tenant-viewer':return 'Consulta';
    case 'MANAGER':return 'Responsable';
    case 'tenant-branch-manager':return 'Responsable de sucursal';
    default:return 'Rol registrado (consulta el código)';
  }
}

/** Resolver metadata is independently authorized, never a grant or fulfilment. */
export type NoticeOutcome='needs-evidence'|'deferred'|'not-applicable';
export interface NoticePublicationIntent{
  readonly requestId:string;readonly expectedRevision:string;readonly planRevision:string;
  readonly recipientRevision:string;readonly authorityRevision:string;readonly attestationRevision:string;
}
export interface NoticeCandidate extends NoticePublicationIntent{
  readonly right:PrivacyRight;readonly category:PrivacyCategory;readonly submittedAtUtc:string;
  readonly outcome:NoticeOutcome;readonly disposition:'pending';
}
export interface NoticePage{readonly items:readonly NoticeCandidate[];readonly nextCursor:string|null}
const maximum=9223372036854775807n;
const noticeStatusByOutcome:Readonly<Record<NoticeOutcome,PrivacyNoticeStatus>>=Object.freeze({
  'needs-evidence':'evidence-requested','deferred':'deferred','not-applicable':'non-applicability-recorded'
});
function invalid():never{throw new Error('notice_publication_invalid');}
function exact(v:unknown,keys:readonly string[]):Record<string,unknown>{
  if(!v||typeof v!=='object'||Array.isArray(v))return invalid();
  const r=v as Record<string,unknown>;
  if(Object.keys(r).length!==keys.length||!keys.every(k=>Object.hasOwn(r,k)))return invalid();
  return r;
}
function revision(v:unknown,min=1n,max=maximum):v is string{
  return typeof v==='string'&&/^(?:0|[1-9][0-9]{0,18})$/.test(v)&&BigInt(v)>=min&&BigInt(v)<=max;
}
function utc(v:unknown):v is string{
  return typeof v==='string'&&/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|\+00:00)$/.test(v)&&
    Number.isFinite(Date.parse(v))&&Date.parse(v)>0&&Date.parse(v)<=Date.now()+1000&&
    new Date(Date.parse(v)).toISOString().slice(0,19)===v.slice(0,19);
}
function cursor(v:unknown):v is string{return typeof v==='string'&&/^[A-Za-z0-9+/]{69}[AQgw]==$/.test(v);}
export interface ProfileResolverCandidate extends NoticePublicationIntent {
  readonly right:'access';readonly category:'profile';readonly submittedAtUtc:string;
  readonly outcome:'further-review';readonly disposition:'pending';
}
export interface ProfileResolverPage{readonly items:readonly ProfileResolverCandidate[];readonly nextCursor:string|null}
export interface ProfileResolverReceipt{
  readonly requestId:string;readonly publicationId:string;readonly revision:string;
  readonly recordedAtUtc:string;readonly status:'category-action-recorded';readonly disposition:'pending';
}
export interface RectificationCandidate extends NoticePublicationIntent{
  readonly right:'rectify';readonly category:'profile';readonly submittedAtUtc:string;
  readonly outcome:'further-review';readonly disposition:'pending';
}
export interface RectificationPage{readonly items:readonly RectificationCandidate[];readonly nextCursor:string|null}
export interface RectificationReceipt extends ProfileResolverReceipt{readonly effect:'profile-rectification'}
export interface PhotoMinimizationCandidate extends NoticePublicationIntent{
  readonly right:'erase';readonly category:'profile';readonly submittedAtUtc:string;
  readonly outcome:'further-review';readonly disposition:'pending';
}
export interface PhotoMinimizationPage{readonly items:readonly PhotoMinimizationCandidate[];readonly nextCursor:string|null}
export interface PhotoMinimizationReceipt extends ProfileResolverReceipt{readonly effect:'profile-photo-minimization'}
export interface PhotoRestrictionCandidate extends NoticePublicationIntent{
  readonly right:'object';readonly category:'profile';readonly submittedAtUtc:string;
  readonly outcome:'further-review';readonly disposition:'pending';
}
export interface PhotoRestrictionPage{readonly items:readonly PhotoRestrictionCandidate[];readonly nextCursor:string|null}
export interface PhotoRestrictionReceipt extends ProfileResolverReceipt{readonly effect:'profile-photo-restriction'}
function decodeResolutionCandidate(value:unknown,profile:boolean,rectification=false,minimization=false,restriction=false):NoticeCandidate|ProfileResolverCandidate|RectificationCandidate|PhotoMinimizationCandidate|PhotoRestrictionCandidate{
  if(Number(rectification)+Number(minimization)+Number(restriction)>1||(!profile&&(rectification||minimization||restriction)))return invalid();
  const r=exact(value,['requestId','right','category','submittedAtUtc','expectedRevision','planRevision',
    'recipientRevision','authorityRevision','attestationRevision','outcome','disposition']);
  const outcome=r['outcome'];
  if(!validId(r['requestId'])||!isPrivacyRight(r['right'])||!isPrivacyCategory(r['category'])||
     !utc(r['submittedAtUtc'])||!revision(r['expectedRevision'],0n,maximum-1n)||!revision(r['planRevision'])||
     !revision(r['recipientRevision'])||!revision(r['authorityRevision'])||!revision(r['attestationRevision'],2n)||
     (profile?((restriction?r['right']!=='object':minimization?r['right']!=='erase':rectification?r['right']!=='rectify':r['right']!=='access')||r['category']!=='profile'||outcome!=='further-review'):
       (outcome!=='needs-evidence'&&outcome!=='deferred'&&outcome!=='not-applicable'))||r['disposition']!=='pending')
    return invalid();
  return Object.freeze({...r}) as unknown as NoticeCandidate|ProfileResolverCandidate|RectificationCandidate|PhotoMinimizationCandidate|PhotoRestrictionCandidate;
}
export function decodeNoticeCandidate(value:unknown):NoticeCandidate{
  return decodeResolutionCandidate(value,false) as NoticeCandidate;
}
export function decodeProfileResolverCandidate(value:unknown):ProfileResolverCandidate{
  return decodeResolutionCandidate(value,true) as ProfileResolverCandidate;
}
export function decodeNoticePage(value:unknown,requestedCursor:string):NoticePage{
  const r=exact(value,['items','nextCursor']);
  if(!Array.isArray(r['items'])||r['items'].length>3||
     (r['nextCursor']!==null&&(!cursor(r['nextCursor'])||r['items'].length!==3||r['nextCursor']===requestedCursor)))return invalid();
  const items=r['items'].map(decodeNoticeCandidate);
  if(new Set(items.map(row=>row.requestId.toLowerCase())).size!==items.length)return invalid();
  return Object.freeze({items:Object.freeze(items),nextCursor:r['nextCursor'] as string|null});
}
export function noticePublicationIntent(row:NoticeCandidate):NoticePublicationIntent{
  const c=decodeNoticeCandidate(row);
  return Object.freeze({requestId:c.requestId,expectedRevision:c.expectedRevision,planRevision:c.planRevision,
    recipientRevision:c.recipientRevision,authorityRevision:c.authorityRevision,attestationRevision:c.attestationRevision});
}
export function decodeNoticePublicationReceipt(value:unknown,intent:NoticePublicationIntent,outcome:NoticeOutcome):PrivacyNoticeReceipt{
  const r=decodePrivacyNotice(value,intent.requestId);
  if(!revision(intent.expectedRevision,0n,maximum-1n)||
     r.publicationId.toLowerCase()===r.requestId.toLowerCase()||
     BigInt(r.revision)!==BigInt(intent.expectedRevision)+1n||r.status!==noticeStatusByOutcome[outcome])return invalid();
  return r;
}

/** Strict profile resolver contract; never converts a category effect into a notice. */
export function decodeProfileResolverPage(value:unknown,requestedCursor:string):ProfileResolverPage{
  const r=exact(value,['items','nextCursor']);
  if(!Array.isArray(r['items'])||r['items'].length>3||
     (r['nextCursor']!==null&&(!cursor(r['nextCursor'])||r['items'].length!==3||r['nextCursor']===requestedCursor)))return invalid();
  const items=r['items'].map(decodeProfileResolverCandidate);
  if(new Set(items.map(row=>row.requestId.toLowerCase())).size!==items.length)return invalid();
  return Object.freeze({items:Object.freeze(items),nextCursor:r['nextCursor'] as string|null});
}
export function profileResolverIntent(row:ProfileResolverCandidate):NoticePublicationIntent{
  const c=decodeProfileResolverCandidate(row);
  return Object.freeze({requestId:c.requestId,expectedRevision:c.expectedRevision,planRevision:c.planRevision,
    recipientRevision:c.recipientRevision,authorityRevision:c.authorityRevision,attestationRevision:c.attestationRevision});
}
export function decodeProfileResolverReceipt(value:unknown,intent:NoticePublicationIntent):ProfileResolverReceipt{
  const r=exact(value,['requestId','publicationId','revision','recordedAtUtc','status','disposition']);
  if(!validId(intent.requestId)||!revision(intent.expectedRevision,0n,maximum-1n)||
     !validId(r['requestId'])||r['requestId'].toLowerCase()!==intent.requestId.toLowerCase()||
     !validId(r['publicationId'])||r['publicationId'].toLowerCase()===r['requestId'].toLowerCase()||
     !revision(r['revision'])||BigInt(r['revision'])!==BigInt(intent.expectedRevision)+1n||
     !utc(r['recordedAtUtc'])||r['status']!=='category-action-recorded'||r['disposition']!=='pending')return invalid();
  return Object.freeze({...r}) as unknown as ProfileResolverReceipt;
}

/** Strict rectification contract: the browser supplies no replacement values,
 * and only a receipt for this category effect can confirm its execution. */
export function decodeRectificationCandidate(value:unknown):RectificationCandidate{
  return decodeResolutionCandidate(value,true,true) as RectificationCandidate;
}
export function decodeRectificationPage(value:unknown,requestedCursor:string):RectificationPage{
  const r=exact(value,['items','nextCursor']);
  if(!Array.isArray(r['items'])||r['items'].length>3||
     (r['nextCursor']!==null&&(!cursor(r['nextCursor'])||r['items'].length!==3||r['nextCursor']===requestedCursor)))return invalid();
  const items=r['items'].map(decodeRectificationCandidate);
  if(new Set(items.map(row=>row.requestId.toLowerCase())).size!==items.length)return invalid();
  return Object.freeze({items:Object.freeze(items),nextCursor:r['nextCursor'] as string|null});
}
export function rectificationIntent(row:RectificationCandidate):NoticePublicationIntent{
  const c=decodeRectificationCandidate(row);
  return Object.freeze({requestId:c.requestId,expectedRevision:c.expectedRevision,planRevision:c.planRevision,
    recipientRevision:c.recipientRevision,authorityRevision:c.authorityRevision,attestationRevision:c.attestationRevision});
}
function decodeExactCategoryReceipt(value:unknown,requestId:string,expectedRevision?:string):Record<string,unknown>{
  const r=exact(value,['requestId','publicationId','revision','recordedAtUtc','status','disposition','effect']);
  if(!validId(requestId)||!validId(r['requestId'])||r['requestId'].toLowerCase()!==requestId.toLowerCase()||
     !validId(r['publicationId'])||r['publicationId'].toLowerCase()===r['requestId'].toLowerCase()||
     !revision(r['revision'])||(expectedRevision!==undefined&&
       (!revision(expectedRevision,0n,maximum-1n)||BigInt(r['revision'])!==BigInt(expectedRevision)+1n))||
     !utc(r['recordedAtUtc'])||r['status']!=='category-action-recorded'||r['disposition']!=='pending')return invalid();
  return r;
}

export function decodeRectificationReceipt(value:unknown,requestId:string,expectedRevision?:string):RectificationReceipt{
  const r=decodeExactCategoryReceipt(value,requestId,expectedRevision);
  if(r['effect']!=='profile-rectification')return invalid();
  return Object.freeze({...r}) as unknown as RectificationReceipt;
}
/** The optional photo is the only effect; no payload or arbitrary deletion selector. */
export function decodePhotoMinimizationCandidate(value:unknown):PhotoMinimizationCandidate{
  return decodeResolutionCandidate(value,true,false,true) as PhotoMinimizationCandidate;
}
export function decodePhotoMinimizationPage(value:unknown,requestedCursor:string):PhotoMinimizationPage{
  const r=exact(value,['items','nextCursor']);
  if(!Array.isArray(r['items'])||r['items'].length>3||
     (r['nextCursor']!==null&&(!cursor(r['nextCursor'])||r['items'].length!==3||r['nextCursor']===requestedCursor)))return invalid();
  const items=r['items'].map(decodePhotoMinimizationCandidate);
  if(new Set(items.map(row=>row.requestId.toLowerCase())).size!==items.length)return invalid();
  return Object.freeze({items:Object.freeze(items),nextCursor:r['nextCursor'] as string|null});
}
export function photoMinimizationIntent(row:PhotoMinimizationCandidate):NoticePublicationIntent{
  const c=decodePhotoMinimizationCandidate(row);
  return Object.freeze({requestId:c.requestId,expectedRevision:c.expectedRevision,planRevision:c.planRevision,
    recipientRevision:c.recipientRevision,authorityRevision:c.authorityRevision,attestationRevision:c.attestationRevision});
}
export function decodePhotoMinimizationReceipt(value:unknown,requestId:string,expectedRevision?:string):PhotoMinimizationReceipt{
  const r=decodeExactCategoryReceipt(value,requestId,expectedRevision);
  if(r['effect']!=='profile-photo-minimization')return invalid();
  return Object.freeze({...r}) as unknown as PhotoMinimizationReceipt;
}

/** Closed optional-photo restriction metadata, never a private data payload. */
export function decodePhotoRestrictionCandidate(value:unknown):PhotoRestrictionCandidate{
  return decodeResolutionCandidate(value,true,false,false,true) as PhotoRestrictionCandidate;
}
export function decodePhotoRestrictionPage(value:unknown,requestedCursor:string):PhotoRestrictionPage{
  const r=exact(value,['items','nextCursor']);
  if(!Array.isArray(r['items'])||r['items'].length>3||
     (r['nextCursor']!==null&&(!cursor(r['nextCursor'])||r['items'].length!==3||r['nextCursor']===requestedCursor)))return invalid();
  const items=r['items'].map(decodePhotoRestrictionCandidate);
  if(new Set(items.map(row=>row.requestId.toLowerCase())).size!==items.length)return invalid();
  return Object.freeze({items:Object.freeze(items),nextCursor:r['nextCursor'] as string|null});
}
export function photoRestrictionIntent(row:PhotoRestrictionCandidate):NoticePublicationIntent{
  const c=decodePhotoRestrictionCandidate(row);
  return Object.freeze({requestId:c.requestId,expectedRevision:c.expectedRevision,planRevision:c.planRevision,
    recipientRevision:c.recipientRevision,authorityRevision:c.authorityRevision,attestationRevision:c.attestationRevision});
}
export function decodePhotoRestrictionReceipt(value:unknown,requestId:string,expectedRevision?:string):PhotoRestrictionReceipt{
  const r=decodeExactCategoryReceipt(value,requestId,expectedRevision);
  if(r['effect']!=='profile-photo-restriction')return invalid();
  return Object.freeze({...r}) as unknown as PhotoRestrictionReceipt;
}

/** Exact own-membership access is a separate category and receipt, not a
 * profile response or permission grant. The browser never persists it. */
export interface IdentityMembershipCandidate extends NoticePublicationIntent{
  readonly right:'access';readonly category:'identity';readonly submittedAtUtc:string;
  readonly outcome:'further-review';readonly disposition:'pending';
}
export interface IdentityMembershipPage{readonly items:readonly IdentityMembershipCandidate[];readonly nextCursor:string|null}
export interface IdentityMembershipReceipt extends ProfileResolverReceipt{readonly effect:'identity-membership-access'}
export interface PrivacyIdentityMembershipAccess{
  readonly requestId:string;readonly publicationId:string;readonly revision:string;readonly recordedAtUtc:string;
  readonly roleCode:string;readonly profileKind:1|2|3;readonly grantedAtUtc:string;readonly expiresAtUtc:string;
  readonly changedAtUtc:string;readonly accountCreatedAtUtc:string;readonly mailboxVerifiedAtUtc:string;
  readonly disposition:'pending';readonly effect:'identity-membership-access';
}
export function decodeIdentityMembershipCandidate(value:unknown):IdentityMembershipCandidate{
  const r=exact(value,['requestId','right','category','submittedAtUtc','expectedRevision','planRevision',
    'recipientRevision','authorityRevision','attestationRevision','outcome','disposition']);
  if(!validId(r['requestId'])||r['right']!=='access'||r['category']!=='identity'||r['outcome']!=='further-review'||
     !utc(r['submittedAtUtc'])||!revision(r['expectedRevision'],0n,maximum-1n)||!revision(r['planRevision'])||
     !revision(r['recipientRevision'])||!revision(r['authorityRevision'])||!revision(r['attestationRevision'],2n)||
     r['disposition']!=='pending')return invalid();
  return Object.freeze({...r}) as unknown as IdentityMembershipCandidate;
}
export function decodeIdentityMembershipPage(value:unknown,requestedCursor:string):IdentityMembershipPage{
  const r=exact(value,['items','nextCursor']);
  if(!Array.isArray(r['items'])||r['items'].length>3||
     (r['nextCursor']!==null&&(!cursor(r['nextCursor'])||r['items'].length!==3||r['nextCursor']===requestedCursor)))return invalid();
  const items=r['items'].map(decodeIdentityMembershipCandidate);
  if(new Set(items.map(row=>row.requestId.toLowerCase())).size!==items.length)return invalid();
  return Object.freeze({items:Object.freeze(items),nextCursor:r['nextCursor'] as string|null});
}
export function identityMembershipIntent(row:IdentityMembershipCandidate):NoticePublicationIntent{
  const c=decodeIdentityMembershipCandidate(row);
  return Object.freeze({requestId:c.requestId,expectedRevision:c.expectedRevision,planRevision:c.planRevision,
    recipientRevision:c.recipientRevision,authorityRevision:c.authorityRevision,attestationRevision:c.attestationRevision});
}
export function decodeIdentityMembershipReceipt(value:unknown,intent:NoticePublicationIntent):IdentityMembershipReceipt{
  const r=exact(value,['requestId','publicationId','revision','recordedAtUtc','status','disposition','effect']);
  if(r['effect']!=='identity-membership-access')return invalid();
  const {effect,...base}=r;
  const receipt=decodeProfileResolverReceipt(base,intent);
  return Object.freeze({...receipt,effect:'identity-membership-access'});
}
function futureUtc(value:unknown):value is string{
  return typeof value==='string'&&/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|\+00:00)$/.test(value)&&
    Number.isFinite(Date.parse(value))&&Date.parse(value)>Date.now()&&
    new Date(Date.parse(value)).toISOString().slice(0,19)===value.slice(0,19);
}
export function decodePrivacyIdentityMembershipAccess(value:unknown,requestId:string):PrivacyIdentityMembershipAccess{
  const r=exact(value,['requestId','publicationId','revision','recordedAtUtc','roleCode','profileKind',
    'grantedAtUtc','expiresAtUtc','changedAtUtc','accountCreatedAtUtc','mailboxVerifiedAtUtc','disposition','effect']);
  if(!validId(requestId)||!validId(r['requestId'])||r['requestId'].toLowerCase()!==requestId.toLowerCase()||
     !validId(r['publicationId'])||r['publicationId'].toLowerCase()===r['requestId'].toLowerCase()||
     !revision(r['revision'])||!utc(r['recordedAtUtc'])||typeof r['roleCode']!=='string'||!/^[A-Za-z0-9_.-]{1,64}$/.test(r['roleCode'])||
     (r['profileKind']!==1&&r['profileKind']!==2&&r['profileKind']!==3)||
     !utc(r['grantedAtUtc'])||!futureUtc(r['expiresAtUtc'])||!utc(r['changedAtUtc'])||
     !utc(r['accountCreatedAtUtc'])||!utc(r['mailboxVerifiedAtUtc'])||
     r['disposition']!=='pending'||r['effect']!=='identity-membership-access')return invalid();
  return Object.freeze({...r}) as unknown as PrivacyIdentityMembershipAccess;
}
