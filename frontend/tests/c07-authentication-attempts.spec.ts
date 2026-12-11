/** Actual Angular services; HTTP and WebAuthn responses are synthetic. */
import { test, expect, type Page } from '@playwright/test';

type Realm='tenant'|'platform';
type Identity={
  state():string; restoring():boolean; clear():void;
  beginLogin(mail:string,password:string):Promise<void>; login(mail:string,password:string):Promise<void>;
  verifyMfa(code:string):Promise<void>; mfa(code:string):Promise<void>; loginPasskey():Promise<void>;
  challengeValue?:string|null; challenge?:string; csrfValue?:string|null; csrf?:string;
};
type DebugWindow=Window&{ng:{getComponent(el:Element):{identity:Identity;platform:Identity}}};
const mailbox=(name:string)=>name+'@example.test';
const receipt=()=>({csrfToken:'a'.repeat(64),expiresAtUtc:new Date(Date.now()+300000).toISOString(),idleMinutes:5});
async function open(page:Page,realm:Realm){
  const prefix=realm==='tenant'?'/api/v1/identity/':'/api/v1/platform-identity/';
  const selector=realm==='tenant'?'cs-identity-portal':'cs-platform-identity-panel';
  const restore=realm==='tenant'?'browser/restore':'restore';
  const mfa=realm==='tenant'?'mfa/verify':'mfa';
  const challenge=(name:string)=>({challenge:name,stepUpRequired:true});
  let loginCount=0,mfaCount=0,holdLogin=false,holdMfa=false,releaseLogin!:()=>void,releaseMfa!:()=>void;
  const loginWait=new Promise<void>(r=>releaseLogin=r),mfaWait=new Promise<void>(r=>releaseMfa=r);
  await page.route('**/api/v1/**',r=>r.fulfill({status:404,body:''}));
  await page.route('**'+prefix+'**',async r=>{
    const op=new URL(r.request().url()).pathname.slice(prefix.length);
    if(op===restore)return r.fulfill({status:401,body:''});
    if(op==='login'){
      const n=++loginCount;
      if(n===1&&holdLogin)await loginWait;
      return r.fulfill({json:challenge(n===1?'first':'second')});
    }
    if(op===mfa){
      const n=++mfaCount;
      if(n===1&&holdMfa)await mfaWait;
      return r.fulfill({json:receipt()});
    }
    if(op==='terms')return r.fulfill({json:{version:'synthetic',text:'Synthetic terms',hash:'a'.repeat(64)}});
    if(op==='sessions')return r.fulfill({json:{sessions:[]}});
    if(op==='profile/read')return r.fulfill({json:{displayName:'Synthetic',language:'es',timeZone:'UTC',hasPhoto:false}});
    return r.fulfill({json:{accepted:true}});
  });
  await page.goto(realm==='tenant'?'/cuenta?vista=resumen':'/cuenta?vista=operadores');
  const snapshot=()=>page.evaluate(({realm,selector})=>{
    const el=document.querySelector(selector);
    if(!el)return null;
    const c=(window as unknown as DebugWindow).ng.getComponent(el);
    const s=realm==='tenant'?c.identity:c.platform;
    return {state:s.state(),restoring:s.restoring(),challenge:(realm==='tenant'?s.challengeValue:s.challenge)||'',hasCsrf:!!(realm==='tenant'?s.csrfValue:s.csrf)};
  },{realm,selector});
  const anonymous={state:'anonymous',restoring:false,challenge:'',hasCsrf:false};
  await expect.poll(snapshot).toEqual(anonymous);
  const login=(name:string)=>page.evaluate(async({realm,selector,email})=>{
    const c=(window as unknown as DebugWindow).ng.getComponent(document.querySelector(selector)!);
    const s=realm==='tenant'?c.identity:c.platform;
    if(realm==='tenant')await s.beginLogin(email,'test-only');
    else await s.login(email,'test-only');
  },{realm,selector,email:mailbox(name)});
  const verify=()=>page.evaluate(async({realm,selector})=>{
    const c=(window as unknown as DebugWindow).ng.getComponent(document.querySelector(selector)!);
    const s=realm==='tenant'?c.identity:c.platform;
    if(realm==='tenant')await s.verifyMfa('123456');else await s.mfa('123456');
  },{realm,selector});
  return {snapshot,anonymous,login,verify,prefix,selector,counts:()=>({loginCount,mfaCount}),
    holdLogin:()=>{holdLogin=true},holdMfa:()=>{holdMfa=true},releaseLogin,releaseMfa};
}
for(const realm of ['tenant','platform'] as const){
  test('I20 '+realm+' reordered password receipts',async({page})=>{
    const f=await open(page,realm);f.holdLogin();
    const a=f.login('first');
    try{
      await expect.poll(()=>f.counts().loginCount).toBe(1);
      await f.login('second');
    }finally{f.releaseLogin();}
    await a;
    expect(await f.snapshot()).toEqual({...f.anonymous,state:'challenge',challenge:'second'});
  });
  test('I20 '+realm+' old MFA receipt cannot replace challenge',async({page})=>{
    const f=await open(page,realm);await f.login('first');f.holdMfa();
    const a=f.verify();
    try{
      await expect.poll(()=>f.counts().mfaCount).toBe(1);
      await f.login('second');
    }finally{f.releaseMfa();}
    await a;
    expect(await f.snapshot()).toEqual({...f.anonymous,state:'challenge',challenge:'second'});
    await f.verify();
    await expect.poll(f.snapshot).toEqual({...f.anonymous,state:'authenticated',hasCsrf:true});
  });
  test('I20 '+realm+' obsolete deadline and current deadline',async({page})=>{
    await page.clock.install();
    const f=await open(page,realm);
    const duration=(realm==='tenant'?5:2)*60000;
    await f.login('first');await page.clock.fastForward(duration-10000);
    await f.login('second');await page.clock.fastForward(15000);
    expect(await f.snapshot()).toEqual({...f.anonymous,state:'challenge',challenge:'second'});
    await page.clock.fastForward(duration);
    await expect.poll(f.snapshot).toEqual(f.anonymous);
  });
  test('I20 '+realm+' no MFA request without challenge',async({page})=>{
    const f=await open(page,realm);
    let rejected=false;
    try{await f.verify();}catch(error){rejected=String(error).includes('identity_unavailable');}
    expect(rejected).toBe(true);
    expect(f.counts().mfaCount).toBe(0);
  });
}
test('I20 tenant delayed passkey options do not open browser prompt',async({page})=>{
  const f=await open(page,'tenant');
  let requested=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
  await page.route('**'+f.prefix+'passkeys/options',async r=>{
    requested=true;await held;return r.fulfill({json:{challenge:'obsolete',publicKey:{}}});
  });
  await page.evaluate(()=>{
    const w=window as unknown as {prompts:number};w.prompts=0;
    Object.defineProperty(PublicKeyCredential,'parseRequestOptionsFromJSON',{configurable:true,value:(v:unknown)=>v});
    Object.defineProperty(navigator.credentials,'get',{configurable:true,value:async()=>{w.prompts++;return null;}});
  });
  const action=page.evaluate(async selector=>{
    const c=(window as unknown as DebugWindow).ng.getComponent(document.querySelector(selector)!);
    await c.identity.loginPasskey();
  },f.selector);
  try{await expect.poll(()=>requested).toBe(true);await f.login('first');}
  finally{release();}
  await action;
  expect(await page.evaluate(()=>(window as unknown as {prompts:number}).prompts)).toBe(0);
  expect(await f.snapshot()).toEqual({...f.anonymous,state:'challenge',challenge:'first'});
});

/** I29: real service ownership; synthetic HTTP and WebAuthn prompts. */
const settled=(p:Promise<void>)=>p.then(()=>true,()=>false);
for(const realm of ['tenant','platform'] as const){
  for(const failure of [false,true]){
    test('I29 '+realm+' duplicate MFA blocked and retry after denial '+failure,async({page})=>{
      const f=await open(page,realm);await f.login('first');
      let calls=0,release!:()=>void;const held=new Promise<void>(r=>release=r);
      const endpoint=realm==='tenant'?'mfa/verify':'mfa';
      await page.route('**'+f.prefix+endpoint,async r=>{
        if(++calls===1){await held;return failure?r.fulfill({status:403,json:{}}):r.fulfill({json:receipt()});}
        return r.fulfill({json:receipt()});
      });
      const first=settled(f.verify());
      try{
        await expect.poll(()=>calls).toBe(1);
        expect(await settled(f.verify())).toBe(false);expect(calls).toBe(1);
      }finally{release();}
      expect(await first).toBe(!failure);
      if(failure){
        expect(await f.snapshot()).toEqual({...f.anonymous,state:'challenge',challenge:'first'});
        expect(await settled(f.verify())).toBe(true);expect(calls).toBe(2);
      }
      await expect.poll(f.snapshot).toEqual({...f.anonymous,state:'authenticated',hasCsrf:true});
    });
    test('I29 '+realm+' obsolete MFA finally preserves replacement owner '+failure,async({page})=>{
      const f=await open(page,realm);await f.login('first');
      let calls=0,releaseOld!:()=>void,releaseNew!:()=>void;
      const oldWait=new Promise<void>(r=>releaseOld=r),newWait=new Promise<void>(r=>releaseNew=r);
      const endpoint=realm==='tenant'?'mfa/verify':'mfa';
      await page.route('**'+f.prefix+endpoint,async r=>{
        const n=++calls;
        if(n===1){await oldWait;return failure?r.fulfill({status:403,json:{}}):r.fulfill({json:receipt()});}
        if(n===2)await newWait;
        return r.fulfill({json:receipt()});
      });
      const old=settled(f.verify());let latest:Promise<boolean>|undefined;
      try{
        await expect.poll(()=>calls).toBe(1);await f.login('second');
        latest=settled(f.verify());await expect.poll(()=>calls).toBe(2);
        releaseOld();expect(await old).toBe(!failure);
        expect(await f.snapshot()).toEqual({...f.anonymous,state:'challenge',challenge:'second'});
        expect(await settled(f.verify())).toBe(false);expect(calls).toBe(2);
        releaseNew();expect(await latest).toBe(true);
      }finally{releaseOld();releaseNew();await Promise.allSettled(latest?[old,latest]:[old]);}
      await expect.poll(f.snapshot).toEqual({...f.anonymous,state:'authenticated',hasCsrf:true});
    });
  }
}
type RegistrationWindow=Window&{
  i29Prompts:number;i29ReleasePrompt?:()=>void;
  ng:{getComponent(el:Element):{identity:Identity&{registerPasskey(code:string):Promise<void>}}};
};
function register(page:Page){
  return page.evaluate(async()=>{
    const i=(window as unknown as RegistrationWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity;
    try{await i.registerPasskey('123456');return true;}catch{return false;}
  });
}
for(const boundary of ['options','prompt','register'] as const)for(const failure of [false,true]){
  test('I29 passkey registration single ceremony '+boundary+' '+failure,async({page})=>{
    const f=await open(page,'tenant');await f.login('first');await f.verify();
    let options=0,registrations=0,release!:()=>void;const held=new Promise<void>(r=>release=r);
    await page.route('**'+f.prefix+'passkeys/register-options',async r=>{
      const n=++options;
      if(n===1&&boundary==='options'){await held;if(failure)return r.fulfill({status:403,json:{}});}
      if(n>1)return r.fulfill({status:403,json:{}});
      return r.fulfill({json:{challenge:'synthetic',publicKey:{}}});
    });
    await page.route('**'+f.prefix+'passkeys/register',async r=>{
      ++registrations;
      if(boundary==='register'){await held;if(failure)return r.fulfill({status:403,json:{}});}
      return r.fulfill({json:{accepted:true}});
    });
    await page.route('**'+f.prefix+'passkeys',r=>r.fulfill({json:{passkeys:[]}}));
    await page.evaluate(({boundary,failure})=>{
      const w=window as unknown as RegistrationWindow;w.i29Prompts=0;
      Object.defineProperty(PublicKeyCredential,'parseCreationOptionsFromJSON',{configurable:true,value:(v:unknown)=>v});
      Object.defineProperty(navigator.credentials,'create',{configurable:true,value:async()=>{
        w.i29Prompts++;
        if(boundary==='prompt'){await new Promise<void>(r=>w.i29ReleasePrompt=r);if(failure)return null;}
        return {toJSON:()=>({id:'synthetic'})};
      }});
    },{boundary,failure});
    const first=register(page);
    try{
      if(boundary==='options')await expect.poll(()=>options).toBe(1);
      if(boundary==='prompt')await expect.poll(()=>page.evaluate(()=>(window as unknown as RegistrationWindow).i29Prompts)).toBe(1);
      if(boundary==='register')await expect.poll(()=>registrations).toBe(1);
      expect(await register(page)).toBe(false);expect(options).toBe(1);
    }finally{
      release();await page.evaluate(()=>(window as unknown as RegistrationWindow).i29ReleasePrompt?.());
    }
    expect(await first).toBe(!failure);
    expect(registrations).toBe(failure&&boundary!=='register'?0:1);
    // A new request must reach transport after the previous owner has settled.
    expect(await register(page)).toBe(false);expect(options).toBe(2);
  });
}
for(const bad of [null,{}, {challenge:''},{challenge:42}]){
  test('I29 passkey malformed options rejected before prompt '+JSON.stringify(bad),async({page})=>{
    const f=await open(page,'tenant');await f.login('first');await f.verify();
    let sent=0;
    await page.route('**'+f.prefix+'passkeys/register-options',r=>r.fulfill({json:bad}));
    await page.route('**'+f.prefix+'passkeys/register',r=>{sent++;return r.fulfill({json:{accepted:true}});});
    await page.evaluate(()=>{
      const w=window as unknown as RegistrationWindow;w.i29Prompts=0;
      Object.defineProperty(PublicKeyCredential,'parseCreationOptionsFromJSON',{configurable:true,value:(v:unknown)=>v});
      Object.defineProperty(navigator.credentials,'create',{configurable:true,value:async()=>{w.i29Prompts++;return null;}});
    });
    expect(await register(page)).toBe(false);
    expect(await page.evaluate(()=>(window as unknown as RegistrationWindow).i29Prompts)).toBe(0);expect(sent).toBe(0);
  });
}
