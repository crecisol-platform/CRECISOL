/** Closed projection of the isolated reviewer API. Neither queue discovery
 * nor a recorded evaluation is a permission to disclose or dispose of data. */
import {isPrivacyRight,isPrivacyCategory,type PrivacyRight,type PrivacyCategory} from './privacy-request-client.model';

export type ReviewCommand='assess'|'attest';
export type ReviewOutcome='needs-evidence'|'deferred'|'not-applicable'|'further-review';
export interface ReviewIntent {
  readonly requestId:string; readonly command:ReviewCommand;
  readonly expectedRevision:string; readonly policyRevision:string;
  readonly basisRevision:string; readonly authorityRevision:string; readonly outcome:ReviewOutcome;
}
export interface ReviewCandidate extends ReviewIntent {
  readonly right:PrivacyRight; readonly category:PrivacyCategory; readonly submittedAtUtc:string;
}
export interface ReviewPage {readonly items:readonly ReviewCandidate[];readonly nextCursor:string|null}
export interface ReviewReceipt {
  readonly requestId:string;readonly eventId:string;readonly revision:string;readonly outcome:ReviewOutcome;
  readonly status:'evaluation-recorded';readonly disposition:'pending';
}
const maximum=9223372036854775807n;
function invalid():never{throw new Error('privacy_review_invalid');}
function exact(v:unknown,keys:readonly string[]):Record<string,unknown>{
  if(!v||typeof v!=='object'||Array.isArray(v))return invalid();
  const r=v as Record<string,unknown>;
  if(Object.keys(r).length!==keys.length||!keys.every(k=>Object.hasOwn(r,k)))return invalid();
  return r;
}
function guid(v:unknown):v is string{
  return typeof v==='string'&&/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v)&&
    v!=='00000000-0000-0000-0000-000000000000';
}
function revision(v:unknown,minimum=1n,limit=maximum):v is string{
  return typeof v==='string'&&/^(?:0|[1-9][0-9]{0,18})$/.test(v)&&BigInt(v)>=minimum&&BigInt(v)<=limit;
}
function utc(v:unknown):v is string{
  return typeof v==='string'&&/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|\+00:00)$/.test(v)&&
    Number.isFinite(Date.parse(v))&&Date.parse(v)>0&&Date.parse(v)<=Date.now()+1000&&
    new Date(Date.parse(v)).toISOString().slice(0,19)===v.slice(0,19);
}
function outcome(v:unknown):v is ReviewOutcome{
  return v==='needs-evidence'||v==='deferred'||v==='not-applicable'||v==='further-review';
}
function cursor(v:unknown):v is string{return typeof v==='string'&&/^[A-Za-z0-9+/]{69}[AQgw]==$/.test(v);}
export function decodeReviewCandidate(value:unknown):ReviewCandidate{
  const r=exact(value,['requestId','right','category','submittedAtUtc','command','expectedRevision',
    'policyRevision','basisRevision','authorityRevision','outcome']);
  const c=r['command'];
  if(!guid(r['requestId'])||!isPrivacyRight(r['right'])||!isPrivacyCategory(r['category'])||!utc(r['submittedAtUtc'])||
     (c!=='assess'&&c!=='attest')||!revision(r['expectedRevision'],c==='attest'?1n:0n,c==='assess'?maximum-2n:maximum-1n)||
     !revision(r['policyRevision'])||!revision(r['basisRevision'])||!revision(r['authorityRevision'])||!outcome(r['outcome']))return invalid();
  return Object.freeze({...r}) as unknown as ReviewCandidate;
}
export function decodeReviewPage(value:unknown):ReviewPage{
  const r=exact(value,['items','nextCursor']);
  if(!Array.isArray(r['items'])||r['items'].length>3||(r['nextCursor']!==null&&!cursor(r['nextCursor'])))return invalid();
  const items=r['items'].map(decodeReviewCandidate);
  if(new Set(items.map(x=>x.requestId.toLowerCase())).size!==items.length)return invalid();
  return Object.freeze({items:Object.freeze(items),nextCursor:r['nextCursor'] as string|null});
}
export function reviewIntent(row:ReviewCandidate):ReviewIntent{
  const c=decodeReviewCandidate(row);
  return Object.freeze({requestId:c.requestId,command:c.command,expectedRevision:c.expectedRevision,
    policyRevision:c.policyRevision,basisRevision:c.basisRevision,authorityRevision:c.authorityRevision,outcome:c.outcome});
}
export function decodeReviewReceipt(value:unknown,intent:ReviewIntent):ReviewReceipt{
  const r=exact(value,['requestId','eventId','revision','outcome','status','disposition']);
  if(!guid(r['requestId'])||r['requestId'].toLowerCase()!==intent.requestId.toLowerCase()||!guid(r['eventId'])||
     !revision(r['revision'])||BigInt(r['revision'])!==BigInt(intent.expectedRevision)+1n||r['outcome']!==intent.outcome||
     r['status']!=='evaluation-recorded'||r['disposition']!=='pending')return invalid();
  return Object.freeze({...r}) as unknown as ReviewReceipt;
}
export function reviewRightLabel(right:PrivacyRight):string{
  switch(right){
    case 'access':return 'Acceso a datos personales';
    case 'rectify':return 'Rectificación';
    case 'erase':return 'Eliminación';
    case 'object':return 'Oposición';
  }
}
export function reviewCommandLabel(command:ReviewCommand):string{
  return command==='assess'?'Registrar evaluación':'Ratificar evaluación';
}
export function reviewOutcomeLabel(value:ReviewOutcome):string{
  switch(value){
    case 'needs-evidence':return 'Falta evidencia';
    case 'deferred':return 'Evaluación aplazada';
    case 'not-applicable':return 'No aplicable según la evaluación';
    case 'further-review':return 'Requiere revisión adicional';
  }
}
