/** Closed projection of the subject's current approved profile. Not a grant,
 * export capability or final legal disposition. Never persist this result. */
export interface PrivacyProfileAccess{
  readonly requestId:string;readonly publicationId:string;readonly revision:string;
  readonly recordedAtUtc:string;readonly displayName:string;
  readonly language:'es-HN'|'es'|'en';readonly timeZone:string;
  readonly photoPngBase64:string|null;readonly disposition:'pending';
}
const ids=/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const zero='00000000-0000-0000-0000-000000000000';
const maximum=9223372036854775807n;
function validId(value:unknown):value is string{return typeof value==='string'&&ids.test(value)&&value!==zero;}
function invalid():never{throw new Error('profile_access_invalid');}

// Server independently reconstructs the raster. Accept only canonical base64
// and a bounded 64x64 RGBA PNG with precisely IHDR, IDAT and IEND chunks.
// No arbitrary URL, appended container or ancillary metadata reaches the DOM.
function validPhoto(value:unknown):value is string|null{
  if(value===null)return true;
  if(typeof value!=='string'||value.length<1||value.length>32768)return false;
  try{
    const raw=atob(value);
    if(btoa(raw)!==value||raw.length<57||raw.length>24576||raw.slice(0,8)!=='\x89PNG\r\n\x1a\n')return false;
    const bytes=Uint8Array.from(raw,c=>c.charCodeAt(0));
    const view=new DataView(bytes.buffer);
    let offset=8;
    function read(name:string):Uint8Array|null{
      if(offset>bytes.length-12)return null;
      const size=view.getUint32(offset);
      if(size>bytes.length-offset-12||raw.slice(offset+4,offset+8)!==name)return null;
      const data=bytes.subarray(offset+8,offset+8+size);
      let crc=0xffffffff;
      for(let index=offset+4;index<offset+8+size;index++){
        crc^=bytes[index]!;
        for(let bit=0;bit<8;bit++)crc=(crc>>>1)^((crc&1)!==0?0xedb88320:0);
      }
      if(((~crc)>>>0)!==view.getUint32(offset+8+size))return null;
      offset+=12+size;
      return data;
    }
    const header=read('IHDR');
    if(!header||header.length!==13||!header.every((x,i)=>x===[0,0,0,64,0,0,0,64,8,6,0,0,0][i]))return false;
    const data=read('IDAT'),end=read('IEND');
    return !!data&&data.length>0&&!!end&&end.length===0&&offset===bytes.length;
  }catch{return false;}
}
export function decodePrivacyProfileAccess(value:unknown,requestId:string):PrivacyProfileAccess{
  if(!value||typeof value!=='object'||Array.isArray(value)||!validId(requestId))return invalid();
  const row=value as Record<string,unknown>;
  const keys=['requestId','publicationId','revision','recordedAtUtc','displayName','language','timeZone','photoPngBase64','disposition'];
  if(Object.keys(row).length!==keys.length||!keys.every(key=>Object.hasOwn(row,key)))return invalid();
  const q=row['requestId'],p=row['publicationId'],rev=row['revision'],date=row['recordedAtUtc'];
  const name=row['displayName'],lang=row['language'],zone=row['timeZone'],photo=row['photoPngBase64'];
  if(!validId(q)||q.toLowerCase()!==requestId.toLowerCase()||!validId(p)||p.toLowerCase()===q.toLowerCase()||
    typeof rev!=='string'||!/^[1-9]\d{0,18}$/.test(rev)||BigInt(rev)>maximum||
    typeof date!=='string'||!/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|\+00:00)$/.test(date)||
    !Number.isFinite(Date.parse(date))||Date.parse(date)<=0||Date.parse(date)>Date.now()+1000||
    new Date(Date.parse(date)).toISOString().slice(0,19)!==date.slice(0,19)||
    typeof name!=='string'||name.length>80||name.trim()!==name||/[\u0000-\u001f\u007f-\u009f]/.test(name)||
    (lang!=='es-HN'&&lang!=='es'&&lang!=='en')||typeof zone!=='string'||!/^[A-Za-z0-9/_+\-]{1,64}$/.test(zone)||
    !validPhoto(photo)||row['disposition']!=='pending')return invalid();
  try{new Intl.DateTimeFormat('es-HN',{timeZone:zone});}catch{return invalid();}
  return Object.freeze({requestId:q,publicationId:p,revision:rev,recordedAtUtc:date,displayName:name,
    language:lang,timeZone:zone,photoPngBase64:photo,disposition:'pending'});
}
