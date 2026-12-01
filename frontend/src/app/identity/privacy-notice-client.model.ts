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
