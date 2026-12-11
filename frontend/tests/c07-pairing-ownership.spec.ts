/** Actual Angular service, real browser P-256 and QR encoding; synthetic HTTP. */
import { test, expect, type Page } from '@playwright/test';
import { createPublicKey, verify, type KeyObject } from 'node:crypto';
type Service={
  state():string;restoring: {():boolean;set(value:boolean):void};clear():void;
  pairing():{token:string;fingerprint:string;qr:string}|null;pairingKey:CryptoKey|null;
  pairingCompleting:boolean;pairingNonce:string;csrfValue:string|null;
  startPairing():Promise<void>;completePairing():Promise<void>;
  beginLogin(mailbox:string,password:string):Promise<void>;verifyMfa(code:string):Promise<void>;
  loginPasskey():Promise<void>;
};
type DebugWindow=Window&{ng:{getComponent(el:Element):{identity:Service}},i26Prompts?:number};
const prefix='/api/v1/identity/';
const session=()=>({csrfToken:'a'.repeat(64),expiresAtUtc:new Date(Date.now()+30*60_000).toISOString(),idleMinutes:30});
const empty={state:'anonymous',restoring:false,token:null,key:false,nonce:'',completing:false,qr:false,hasCsrf:false};
async function setup(page:Page,authenticated=false){
  let starts=0,completes=0;const proofs=new Map<string,KeyObject>();
  await page.route('**/api/v1/**',r=>r.fulfill({status:404,body:''}));
  await page.route('**'+prefix+'**',async r=>{
    const op=new URL(r.request().url()).pathname.slice(prefix.length);
    if(op==='browser/restore')return authenticated?r.fulfill({json:session()}):r.fulfill({status:401,body:''});
    if(op==='login')return r.fulfill({json:{challenge:'synthetic-challenge',stepUpRequired:true}});
    if(op==='mfa/verify')return r.fulfill({json:session()});
    if(op==='terms')return r.fulfill({json:{version:'synthetic',hash:'a'.repeat(64),text:'Synthetic terms'}});
    if(op==='sessions')return r.fulfill({json:{sessions:[]}});
    if(op==='profile/read')return r.fulfill({json:{displayName:'Synthetic',language:'es',timeZone:'UTC',hasPhoto:false}});
    if(op==='pairings/start'){
      const data=r.request().postDataJSON() as {publicKey:string;signature:string};
      const key=createPublicKey({key:Buffer.from(data.publicKey,'hex'),format:'der',type:'spki'});
      expect(verify('sha256',Buffer.from('CRECISOL:C05:PAIR:START'),{key,dsaEncoding:'ieee-p1363'},Buffer.from(data.signature,'hex'))).toBe(true);
      const token='pair-'+(++starts);proofs.set(token,key);
      return r.fulfill({json:{token,nonce:'nonce-'+token,fingerprint:'A1B2C3D4E5F6'}});
    }
    if(op==='pairings/complete'){
      completes++;
      const data=r.request().postDataJSON() as {token:string;signature:string};
      const key=proofs.get(data.token);
      expect(key).toBeTruthy();
      expect(verify('sha256',Buffer.from('CRECISOL:C05:PAIR:'+data.token+':nonce-'+data.token),{key:key!,dsaEncoding:'ieee-p1363'},Buffer.from(data.signature,'hex'))).toBe(true);
      return r.fulfill({json:session()});
    }
    return r.fulfill({json:{accepted:true}});
  });
  await page.goto('/cuenta');
  const snapshot=()=>page.evaluate(()=>{
    const el=document.querySelector('cs-identity-portal');if(!el)return null;
    const s=(window as unknown as DebugWindow).ng.getComponent(el).identity;
    return {state:s.state(),restoring:s.restoring(),token:s.pairing()?.token??null,key:s.pairingKey!==null,
      nonce:s.pairingNonce,completing:s.pairingCompleting,qr:s.pairing()?.qr.startsWith('data:image/png;base64,')??false,hasCsrf:!!s.csrfValue};
  });
  await expect.poll(snapshot).toEqual(authenticated?{...empty,state:'authenticated',hasCsrf:true}:empty);
  const invoke=(op:'start'|'complete'|'login'|'mfa'|'passkey'|'clear')=>page.evaluate(async op=>{
    const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity;
    try{
      if(op==='start')await s.startPairing();
      if(op==='complete')await s.completePairing();
      if(op==='login')await s.beginLogin('synthetic@example.test','test-only');
      if(op==='mfa')await s.verifyMfa('123456');
      if(op==='passkey')await s.loginPasskey();
      if(op==='clear')s.clear();
      return true;
    }catch{return false;}
  },op);
  return {snapshot,invoke,counts:()=>({starts,completes})};
}
test('I26 real browser pairing proof and atomic local session acceptance',async({page})=>{
  const f=await setup(page);
  expect(await f.invoke('start')).toBe(true);
  await expect.poll(f.snapshot).toEqual({...empty,token:'pair-1',key:true,nonce:'nonce-pair-1',qr:true});
  expect(await f.invoke('complete')).toBe(true);
  await expect.poll(f.snapshot).toEqual({...empty,state:'authenticated',hasCsrf:true});
  expect(f.counts()).toEqual({starts:1,completes:1});
});
for(const state of ['authenticated','challenge','restoring'] as const)test('I26 pairing unavailable outside settled anonymous context '+state,async({page})=>{
  const f=await setup(page,state==='authenticated');
  if(state==='challenge')expect(await f.invoke('login')).toBe(true);
  if(state==='restoring')await page.evaluate(()=>{
    const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity;s.restoring.set(true);
  });
  expect(await f.invoke('start')).toBe(false);expect(await f.invoke('complete')).toBe(false);
  expect(f.counts()).toEqual({starts:0,completes:0});
});
test('I26 pairing supersedes delayed password login',async({page})=>{
  const f=await setup(page);let seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
  await page.route('**'+prefix+'login',async r=>{seen=true;await held;return r.fulfill({json:{challenge:'obsolete',stepUpRequired:true}});});
  const pending=f.invoke('login');
  try{await expect.poll(()=>seen).toBe(true);expect(await f.invoke('start')).toBe(true);}
  finally{release();}
  expect(await pending).toBe(true);
  await expect.poll(f.snapshot).toEqual({...empty,token:'pair-1',key:true,nonce:'nonce-pair-1',qr:true});
});
test('I26 pairing supersedes delayed passkey options without browser prompt',async({page})=>{
  const f=await setup(page);let seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
  await page.route('**'+prefix+'passkeys/options',async r=>{seen=true;await held;return r.fulfill({json:{challenge:'obsolete',publicKey:{}}});});
  await page.evaluate(()=>{
    const w=window as unknown as DebugWindow;w.i26Prompts=0;
    Object.defineProperty(PublicKeyCredential,'parseRequestOptionsFromJSON',{configurable:true,value:(v:unknown)=>v});
    Object.defineProperty(navigator.credentials,'get',{configurable:true,value:async()=>{w.i26Prompts=(w.i26Prompts??0)+1;return null;}});
  });
  const pending=f.invoke('passkey');
  try{await expect.poll(()=>seen).toBe(true);expect(await f.invoke('start')).toBe(true);}
  finally{release();}
  expect(await pending).toBe(true);expect(await page.evaluate(()=>(window as unknown as DebugWindow).i26Prompts)).toBe(0);
  await expect.poll(f.snapshot).toEqual({...empty,token:'pair-1',key:true,nonce:'nonce-pair-1',qr:true});
});
test('I26 one in-flight completion and retry after genuine denial',async({page})=>{
  const f=await setup(page);expect(await f.invoke('start')).toBe(true);
  let calls=0,release!:()=>void;const held=new Promise<void>(r=>release=r);
  await page.route('**'+prefix+'pairings/complete',async r=>{
    calls++;
    if(calls===1){await held;return r.fulfill({status:401,json:{}});}
    return r.fulfill({json:session()});
  });
  const pending=f.invoke('complete');
  try{await expect.poll(()=>calls).toBe(1);expect(await f.invoke('complete')).toBe(false);expect(calls).toBe(1);}
  finally{release();}
  expect(await pending).toBe(false);
  await expect.poll(f.snapshot).toEqual({...empty,token:'pair-1',key:true,nonce:'nonce-pair-1',qr:true});
  expect(await f.invoke('complete')).toBe(true);expect(calls).toBe(2);
  await expect.poll(f.snapshot).toEqual({...empty,state:'authenticated',hasCsrf:true});
});
for(const mode of ['login','clear','start'] as const)for(const failure of [false,true]){
  test('I26 stale completion '+mode+' '+failure,async({page})=>{
    const f=await setup(page);expect(await f.invoke('start')).toBe(true);
    let seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
    await page.route('**'+prefix+'pairings/complete',async r=>{
      seen=true;await held;return failure?r.fulfill({status:401,json:{}}):r.fulfill({json:session()});
    });
    const pending=f.invoke('complete');
    try{await expect.poll(()=>seen).toBe(true);expect(await f.invoke(mode)).toBe(true);}
    finally{release();}
    expect(await pending).toBe(true);
    const expected=mode==='login'?{...empty,state:'challenge'}:mode==='start'?{...empty,token:'pair-2',key:true,nonce:'nonce-pair-2',qr:true}:empty;
    await expect.poll(f.snapshot).toEqual(expected);
  });
}
test('I26 obsolete timer cannot erase the next pairing and current timer clears key',async({page})=>{
  await page.clock.install();const f=await setup(page);
  expect(await f.invoke('start')).toBe(true);await page.clock.fastForward(110_000);
  expect(await f.invoke('start')).toBe(true);await page.clock.fastForward(15_000);
  await expect.poll(f.snapshot).toEqual({...empty,token:'pair-2',key:true,nonce:'nonce-pair-2',qr:true});
  await page.clock.fastForward(120_000);
  await expect.poll(f.snapshot).toEqual(empty);
  expect(await f.invoke('complete')).toBe(false);expect(f.counts().completes).toBe(0);
});
test('I26 invalid session receipt is rejected, not swallowed as cancellation',async({page})=>{
  const f=await setup(page);expect(await f.invoke('start')).toBe(true);
  await page.route('**'+prefix+'pairings/complete',r=>r.fulfill({json:{...session(),csrfToken:'invalid'}}));
  expect(await f.invoke('complete')).toBe(false);await expect.poll(f.snapshot).toEqual(empty);
});
