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

/** I30: actual Angular disclosure lifecycle; synthetic codes and HTTP, no real credentials. */
type BackupService=Identity&{
  recoveryCodes():readonly string[];rotateSession():Promise<void>;
  showRecoveryCodes(codes:readonly string[]):void;showBackups(codes:readonly string[]):void;
};
type BackupDebugWindow=Window&{ng:{getComponent(el:Element):{identity:BackupService;platform:BackupService}}};
async function backupValues(page:Page,realm:Realm,selector:string){
  return page.evaluate(({realm,selector})=>{
    const c=(window as unknown as BackupDebugWindow).ng.getComponent(document.querySelector(selector)!);
    return [...(realm==='tenant'?c.identity:c.platform).recoveryCodes()];
  },{realm,selector});
}
async function publishBackup(page:Page,realm:Realm,selector:string,codes:string[]){
  // White-box injection into the real service permits the same lifecycle checks for
  // the operator, whose ordinary recovery issuance ends the authenticated context.
  await page.evaluate(({realm,selector,codes})=>{
    const c=(window as unknown as BackupDebugWindow).ng.getComponent(document.querySelector(selector)!);
    if(realm==='tenant')c.identity.showRecoveryCodes(codes);else c.platform.showBackups(codes);
  },{realm,selector,codes});
}
function rotateBackup(page:Page,realm:Realm,selector:string){
  return page.evaluate(async({realm,selector})=>{
    const c=(window as unknown as BackupDebugWindow).ng.getComponent(document.querySelector(selector)!);
    try{await (realm==='tenant'?c.identity:c.platform).rotateSession();return true;}catch{return false;}
  },{realm,selector});
}
const longBackupReceipt=()=>({...receipt(),expiresAtUtc:new Date(Date.now()+30*60_000).toISOString(),idleMinutes:30});
for(const realm of ['tenant','platform'] as const){
  for(const outcome of ['valid','denied','malformed'] as const){
    test('I30 '+realm+' backup disclosure on rotation '+outcome,async({page})=>{
      const f=await open(page,realm);
      const endpoint=realm==='tenant'?'mfa/verify':'mfa';
      // Tenant uses the ordinary MFA receipt; operator uses the private publisher.
      await page.route('**'+f.prefix+endpoint,r=>r.fulfill({json:{...longBackupReceipt(),recoveryCodes:['synthetic-old']}}));
      await f.login('first');await f.verify();
      if(realm==='platform')await publishBackup(page,realm,f.selector,['synthetic-old']);
      await expect.poll(()=>backupValues(page,realm,f.selector)).toEqual(['synthetic-old']);
      let count=0;
      await page.route('**'+f.prefix+'sessions/rotate',r=>{
        count++;
        if(outcome==='denied')return r.fulfill({status:403,json:{}});
        return r.fulfill({json:{...longBackupReceipt(),csrfToken:outcome==='malformed'?'invalid':'b'.repeat(64)}});
      });
      expect(await rotateBackup(page,realm,f.selector)).toBe(outcome==='valid');expect(count).toBe(1);
      await expect.poll(()=>backupValues(page,realm,f.selector)).toEqual(outcome==='denied'?['synthetic-old']:[]);
      await expect.poll(f.snapshot).toEqual(outcome==='malformed'?f.anonymous:{...f.anonymous,state:'authenticated',hasCsrf:true});
    });
  }
  test('I30 '+realm+' delayed rotation cannot erase replacement disclosure',async({page})=>{
    const f=await open(page,realm);await f.login('first');await f.verify();
    await publishBackup(page,realm,f.selector,['synthetic-old']);
    let seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
    await page.route('**'+f.prefix+'sessions/rotate',async r=>{
      seen=true;await held;return r.fulfill({json:{...longBackupReceipt(),csrfToken:'b'.repeat(64)}});
    });
    const pending=rotateBackup(page,realm,f.selector);
    try{
      await expect.poll(()=>seen).toBe(true);
      await f.login('second');await f.verify();
      await publishBackup(page,realm,f.selector,['synthetic-new']);
    }finally{release();}
    expect(await pending).toBe(true);
    await expect.poll(()=>backupValues(page,realm,f.selector)).toEqual(['synthetic-new']);
  });
  for(const sameArray of [false,true]){
    test('I30 '+realm+' cancelled timer cannot clear newer disclosure '+sameArray,async({page})=>{
      const f=await open(page,realm);await f.login('first');await f.verify();
      const result=await page.evaluate(({realm,selector,sameArray})=>{
        const c=(window as unknown as BackupDebugWindow).ng.getComponent(document.querySelector(selector)!);
        const service=realm==='tenant'?c.identity:c.platform;
        const show=(v:string[])=>realm==='tenant'?service.showRecoveryCodes(v):service.showBackups(v);
        const old=['synthetic-old'],next=sameArray?old:['synthetic-new'];
        const callbacks:(()=>void)[]=[];const native=window.setTimeout;
        window.setTimeout=((callback:()=>void,delay?:number)=>{
          if(delay===300000)callbacks.push(callback);
          return native.call(window,callback,delay);
        }) as typeof window.setTimeout;
        try{
          show(old);show(next);
          if(callbacks.length!==2)throw new Error('Expected two disclosure timers');
          callbacks[0]();
          const afterOld=[...service.recoveryCodes()];
          callbacks[1]();
          return {afterOld,afterCurrent:[...service.recoveryCodes()]};
        }finally{window.setTimeout=native;}
      },{realm,selector:f.selector,sameArray});
      expect(result).toEqual({afterOld:[sameArray?'synthetic-old':'synthetic-new'],afterCurrent:[]});
    });
  }
  test('I30 '+realm+' disclosure expires before a longer session',async({page})=>{
    await page.clock.install();
    const f=await open(page,realm);
    await page.route('**'+f.prefix+(realm==='tenant'?'mfa/verify':'mfa'),r=>r.fulfill({json:longBackupReceipt()}));
    await f.login('first');await f.verify();
    await publishBackup(page,realm,f.selector,['synthetic-time-limited']);
    await page.clock.fastForward(290000);
    await expect.poll(()=>backupValues(page,realm,f.selector)).toEqual(['synthetic-time-limited']);
    await page.clock.fastForward(15000);
    await expect.poll(()=>backupValues(page,realm,f.selector)).toEqual([]);
    await expect.poll(f.snapshot).toEqual({...f.anonymous,state:'authenticated',hasCsrf:true});
  });
}

/** I33: teardown owns the restoring indicator until its original logout settles. */
type I33Identity=Identity&{logout():Promise<void>;restore():Promise<void>};
function i33Action(page:Page,realm:Realm,selector:string,op:'logout'|'restore'|'passkey'){
  return page.evaluate(async({realm,selector,op})=>{
    const c=(window as unknown as DebugWindow).ng.getComponent(document.querySelector(selector)!);
    const s=(realm==='tenant'?c.identity:c.platform) as I33Identity;
    try{
      if(op==='logout')await s.logout();
      if(op==='restore')await s.restore();
      if(op==='passkey')await s.loginPasskey();
      return true;
    }catch{return false;}
  },{realm,selector,op});
}
for(const realm of ['tenant','platform'] as const){
  for(const failed of [false,true]){
    test('I33 '+realm+' teardown rejects duplicated logout and login '+failed,async({page})=>{
      const f=await open(page,realm);await f.login('first');await f.verify();
      let calls=0,options=0,release!:()=>void;const held=new Promise<void>(r=>release=r);
      await page.route('**'+f.prefix+'logout',async r=>{
        if(++calls>1)return r.fulfill({status:403,json:{}});
        expect(r.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
        await held;return r.fulfill({status:failed?503:200,json:{}});
      });
      if(realm==='tenant')await page.route('**'+f.prefix+'passkeys/options',r=>{options++;return r.fulfill({status:403,json:{}});});
      const pending=i33Action(page,realm,f.selector,'logout');
      try{
        await expect.poll(()=>calls).toBe(1);
        await expect.poll(f.snapshot).toEqual({...f.anonymous,restoring:true});
        expect(await i33Action(page,realm,f.selector,'logout')).toBe(false);
        expect(calls).toBe(1);
        expect(await settled(f.login('second'))).toBe(false);
        expect(f.counts().loginCount).toBe(1);
        if(realm==='tenant'){
          expect(await i33Action(page,realm,f.selector,'passkey')).toBe(false);
          expect(options).toBe(0);
        }
        await expect.poll(f.snapshot).toEqual({...f.anonymous,restoring:true});
      }finally{release();}
      expect(await pending).toBe(true);
      await expect.poll(f.snapshot).toEqual(f.anonymous);
      await f.login('second');
      await expect.poll(f.snapshot).toEqual({...f.anonymous,state:'challenge',challenge:'second'});
    });
  }
  // Invoke private restore on the real service to deterministically stage an old
  // receipt while a logout has a CSRF proof; normal restore runs at construction.
  for(const restoreFails of [false,true])for(const restoreFirst of [false,true]){
    test('I33 '+realm+' obsolete restore cannot unlock teardown '+restoreFails+' '+restoreFirst,async({page})=>{
      const f=await open(page,realm);await f.login('first');await f.verify();
      let restoreSeen=false,logoutSeen=false,releaseRestore!:()=>void,releaseLogout!:()=>void;
      const restoreWait=new Promise<void>(r=>releaseRestore=r),logoutWait=new Promise<void>(r=>releaseLogout=r);
      await page.route('**'+f.prefix+(realm==='tenant'?'browser/restore':'restore'),async r=>{
        restoreSeen=true;await restoreWait;
        return restoreFails?r.fulfill({status:403,json:{}}):r.fulfill({json:receipt()});
      });
      await page.route('**'+f.prefix+'logout',async r=>{logoutSeen=true;await logoutWait;return r.fulfill({json:{}});});
      const old=i33Action(page,realm,f.selector,'restore');let closing:Promise<boolean>|undefined;
      try{
        await expect.poll(()=>restoreSeen).toBe(true);
        closing=i33Action(page,realm,f.selector,'logout');
        await expect.poll(()=>logoutSeen).toBe(true);
        await expect.poll(f.snapshot).toEqual({...f.anonymous,restoring:true});
        if(restoreFirst){
          releaseRestore();expect(await old).toBe(true);
          await expect.poll(f.snapshot).toEqual({...f.anonymous,restoring:true});
          releaseLogout();expect(await closing).toBe(true);
          await expect.poll(f.snapshot).toEqual(f.anonymous);
        }else{
          releaseLogout();expect(await closing).toBe(true);
          await expect.poll(f.snapshot).toEqual(f.anonymous);
          await f.login('second');releaseRestore();expect(await old).toBe(true);
          await expect.poll(f.snapshot).toEqual({...f.anonymous,state:'challenge',challenge:'second'});
        }
      }finally{releaseRestore();releaseLogout();await Promise.allSettled(closing?[old,closing]:[old]);}
    });
  }
  test('I33 '+realm+' anonymous teardown preserves transport policy and releases guard',async({page})=>{
    const f=await open(page,realm);let calls=0;
    await page.route('**'+f.prefix+'logout',r=>{calls++;return r.fulfill({json:{}});});
    expect(await i33Action(page,realm,f.selector,'logout')).toBe(true);
    expect(calls).toBe(realm==='tenant'?0:1);
    await expect.poll(f.snapshot).toEqual(f.anonymous);
    await f.login('first');
    await expect.poll(f.snapshot).toEqual({...f.anonymous,state:'challenge',challenge:'first'});
  });
}

/** I35: actual tenant service; backend single-seed contract with synthetic HTTP. */
type I35Identity=Identity&{enrollMfa():Promise<void>;enrollmentSecret():string;enrollmentQr():string};
const i35Seed='JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP';
const i35Next='GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ';
const i35Receipt=(secret:string)=>({secret,uri:'otpauth://totp/CRECISOL%3Acuenta-01234567?secret='+secret+'&issuer=CRECISOL&algorithm=SHA1&digits=6&period=30'});
const i35Enroll=(page:Page)=>page.evaluate(async()=>{
  const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity as I35Identity;
  try{await s.enrollMfa();return true;}catch{return false;}
});
const i35View=(page:Page)=>page.evaluate(()=>{
  const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity as I35Identity;
  return {seed:s.enrollmentSecret(),qr:s.enrollmentQr().startsWith('data:image/png;base64,')};
});
const i35Empty={seed:'',qr:false};
const i35Challenge=(page:Page,prefix:string)=>page.route('**'+prefix+'login',r=>r.fulfill({json:{stepUpRequired:true,challenge:'same-synthetic',enrollmentRequired:true}}));
test('I35 tenant one seed and mutually exclusive verification',async({page})=>{
  const f=await open(page,'tenant');await i35Challenge(page,f.prefix);await f.login('first');
  let enrolls=0,verifies=0,releaseEnroll!:()=>void,releaseVerify!:()=>void;
  const enrollmentWait=new Promise<void>(r=>releaseEnroll=r),verificationWait=new Promise<void>(r=>releaseVerify=r);
  await page.route('**'+f.prefix+'mfa/enroll',async r=>{
    if(++enrolls!==1)return r.fulfill({status:403,json:{}});
    await enrollmentWait;return r.fulfill({json:i35Receipt(i35Seed)});
  });
  await page.route('**'+f.prefix+'mfa/verify',async r=>{
    verifies++;await verificationWait;return r.fulfill({json:receipt()});
  });
  expect(await settled(f.verify())).toBe(false);expect(verifies).toBe(0);
  const pending=i35Enroll(page);
  let verification:Promise<boolean>|undefined;
  try{
    await expect.poll(()=>enrolls).toBe(1);
    expect(await i35Enroll(page)).toBe(false);
    expect(await settled(f.verify())).toBe(false);expect(enrolls).toBe(1);expect(verifies).toBe(0);
    releaseEnroll();expect(await pending).toBe(true);
    await expect.poll(()=>i35View(page)).toEqual({seed:i35Seed,qr:true});
    expect(await i35Enroll(page)).toBe(true);expect(enrolls).toBe(1);
    await expect.poll(()=>i35View(page)).toEqual({seed:i35Seed,qr:true});
    verification=settled(f.verify());await expect.poll(()=>verifies).toBe(1);
    expect(await i35Enroll(page)).toBe(false);expect(enrolls).toBe(1);
    releaseVerify();expect(await verification).toBe(true);
  }finally{releaseEnroll();releaseVerify();await Promise.allSettled(verification?[pending,verification]:[pending]);}
  await expect.poll(f.snapshot).toEqual({...f.anonymous,state:'authenticated',hasCsrf:true});
  await expect.poll(()=>i35View(page)).toEqual(i35Empty);
});
for(const failure of ['http','qr'] as const){
  test('I35 tenant retry after failed enrollment '+failure,async({page})=>{
    const f=await open(page,'tenant');await i35Challenge(page,f.prefix);await f.login('first');
    let enrolls=0,verifies=0;
    await page.route('**'+f.prefix+'mfa/enroll',r=>{
      if(++enrolls===1)return failure==='http'?r.fulfill({status:403,json:{}}):r.fulfill({json:{secret:'invalid',uri:'invalid'}});
      return r.fulfill({json:i35Receipt(i35Seed)});
    });
    await page.route('**'+f.prefix+'mfa/verify',r=>++verifies===1?r.fulfill({status:403,json:{}}):r.fulfill({json:receipt()}));
    expect(await i35Enroll(page)).toBe(false);
    await expect.poll(()=>i35View(page)).toEqual(i35Empty);
    expect(await settled(f.verify())).toBe(false);expect(verifies).toBe(0);
    expect(await i35Enroll(page)).toBe(true);expect(enrolls).toBe(2);
    expect(await settled(f.verify())).toBe(false);expect(verifies).toBe(1);
    await expect.poll(()=>i35View(page)).toEqual({seed:i35Seed,qr:true});
    expect(await settled(f.verify())).toBe(true);expect(verifies).toBe(2);
    await expect.poll(()=>i35View(page)).toEqual(i35Empty);
    await expect.poll(f.snapshot).toEqual({...f.anonymous,state:'authenticated',hasCsrf:true});
  });
}
for(const failure of [false,true]){
  test('I35 tenant old enrollment cannot release replacement challenge '+failure,async({page})=>{
    const f=await open(page,'tenant');await i35Challenge(page,f.prefix);await f.login('first');
    let enrolls=0,verifies=0,releaseOld!:()=>void,releaseNew!:()=>void;
    const oldWait=new Promise<void>(r=>releaseOld=r),newWait=new Promise<void>(r=>releaseNew=r);
    await page.route('**'+f.prefix+'mfa/enroll',async r=>{
      const n=++enrolls;
      if(n===1){await oldWait;return failure?r.fulfill({status:403,json:{}}):r.fulfill({json:i35Receipt(i35Seed)});}
      if(n===2){await newWait;return r.fulfill({json:i35Receipt(i35Next)});}
      return r.fulfill({status:403,json:{}});
    });
    await page.route('**'+f.prefix+'mfa/verify',r=>{verifies++;return r.fulfill({json:receipt()});});
    const old=i35Enroll(page);let fresh:Promise<boolean>|undefined;
    try{
      await expect.poll(()=>enrolls).toBe(1);await f.login('second');
      fresh=i35Enroll(page);await expect.poll(()=>enrolls).toBe(2);
      releaseOld();expect(await old).toBe(!failure);
      await expect.poll(()=>i35View(page)).toEqual(i35Empty);
      expect(await i35Enroll(page)).toBe(false);expect(await settled(f.verify())).toBe(false);
      expect(enrolls).toBe(2);expect(verifies).toBe(0);
      releaseNew();expect(await fresh).toBe(true);
    }finally{releaseOld();releaseNew();await Promise.allSettled(fresh?[old,fresh]:[old]);}
    await expect.poll(()=>i35View(page)).toEqual({seed:i35Next,qr:true});
  });
  test('I35 tenant old verification cannot release replacement enrollment '+failure,async({page})=>{
    const f=await open(page,'tenant');await f.login('first');
    let enrolls=0,verifies=0,releaseVerify!:()=>void,releaseEnroll!:()=>void;
    const oldWait=new Promise<void>(r=>releaseVerify=r),newWait=new Promise<void>(r=>releaseEnroll=r);
    await page.route('**'+f.prefix+'mfa/verify',async r=>{
      verifies++;await oldWait;return failure?r.fulfill({status:403,json:{}}):r.fulfill({json:receipt()});
    });
    await page.route('**'+f.prefix+'mfa/enroll',async r=>{
      if(++enrolls!==1)return r.fulfill({status:403,json:{}});
      await newWait;return r.fulfill({json:i35Receipt(i35Next)});
    });
    const old=settled(f.verify());let fresh:Promise<boolean>|undefined;
    try{
      await expect.poll(()=>verifies).toBe(1);await i35Challenge(page,f.prefix);await f.login('second');
      fresh=i35Enroll(page);await expect.poll(()=>enrolls).toBe(1);
      releaseVerify();expect(await old).toBe(!failure);
      await expect.poll(f.snapshot).toEqual({...f.anonymous,state:'challenge',challenge:'same-synthetic'});
      expect(await i35Enroll(page)).toBe(false);expect(await settled(f.verify())).toBe(false);
      expect(enrolls).toBe(1);expect(verifies).toBe(1);
      releaseEnroll();expect(await fresh).toBe(true);
    }finally{releaseVerify();releaseEnroll();await Promise.allSettled(fresh?[old,fresh]:[old]);}
    await expect.poll(()=>i35View(page)).toEqual({seed:i35Next,qr:true});
  });
}

/** I36: real tenant service; strict replacement receipt and single-owner HTTP. */
type I36Identity=I35Identity&{
  replaceFactor(password:string,code:string):Promise<void>;
  enrollmentRequired():boolean;
  rotateSession():Promise<void>;
};
const i36Receipt={stepUpRequired:true,challenge:'synthetic-replacement',enrollmentRequired:true};
const i36Replace=(page:Page)=>page.evaluate(async()=>{
  const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity as I36Identity;
  try{await s.replaceFactor('test-only','123456');return true;}catch{return false;}
});
const i36Required=(page:Page)=>page.evaluate(()=>{
  const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity as I36Identity;
  return s.enrollmentRequired();
});
const i36Rotate=(page:Page)=>page.evaluate(async()=>{
  const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity as I36Identity;
  await s.rotateSession();
});
for(const mode of ['anonymous','challenge','logout'] as const){
  test('I36 tenant replacement without live context '+mode,async({page})=>{
    const f=await open(page,'tenant');let calls=0,closing=false,release!:()=>void;
    const held=new Promise<void>(r=>release=r);
    await page.route('**'+f.prefix+'factor/replace',r=>{calls++;return r.fulfill({json:i36Receipt});});
    if(mode==='challenge')await f.login('first');
    let logout:Promise<boolean>|undefined;
    if(mode==='logout'){
      await f.login('first');await f.verify();
      await page.route('**'+f.prefix+'logout',async r=>{closing=true;await held;return r.fulfill({json:{}});});
      logout=i33Action(page,'tenant',f.selector,'logout');
    }
    try{
      if(mode==='logout')await expect.poll(()=>closing).toBe(true);
      expect(await i36Replace(page)).toBe(false);expect(calls).toBe(0);
    }finally{release();if(logout)await logout;}
    await expect.poll(f.snapshot).toEqual(mode==='challenge'?{...f.anonymous,state:'challenge',challenge:'first'}:f.anonymous);
  });
}
for(const failure of [false,true]){
  test('I36 tenant replacement single owner and retry '+failure,async({page})=>{
    const f=await open(page,'tenant');await f.login('first');await f.verify();
    let calls=0,release!:()=>void;const held=new Promise<void>(r=>release=r);
    await page.route('**'+f.prefix+'factor/replace',async r=>{
      if(++calls===1){await held;if(failure)return r.fulfill({status:403,json:{}});}
      return r.fulfill({json:i36Receipt});
    });
    const pending=i36Replace(page);
    try{
      await expect.poll(()=>calls).toBe(1);
      expect(await i36Replace(page)).toBe(false);expect(calls).toBe(1);
    }finally{release();}
    expect(await pending).toBe(!failure);
    if(failure){
      await expect.poll(f.snapshot).toEqual({...f.anonymous,state:'authenticated',hasCsrf:true});
      expect(await i36Replace(page)).toBe(true);expect(calls).toBe(2);
    }
    await expect.poll(f.snapshot).toEqual({...f.anonymous,state:'challenge',challenge:i36Receipt.challenge});
    expect(await i36Required(page)).toBe(true);
    await expect.poll(()=>i35View(page)).toEqual(i35Empty);
  });
}
const i36Malformed:unknown[]=[null,{}, {...i36Receipt,challenge:''},{...i36Receipt,challenge:42},
  {...i36Receipt,enrollmentRequired:false},{...i36Receipt,enrollmentRequired:'true'},
  {...i36Receipt,stepUpRequired:false},{...i36Receipt,sessionToken:'synthetic-invalid'}];
for(const [index,bad] of i36Malformed.entries()){
  test('I36 tenant malformed replacement receipt '+index,async({page})=>{
    const f=await open(page,'tenant');await f.login('first');await f.verify();let calls=0;
    await page.route('**'+f.prefix+'factor/replace',r=>{calls++;return r.fulfill({json:bad});});
    expect(await i36Replace(page)).toBe(false);expect(calls).toBe(1);
    await expect.poll(f.snapshot).toEqual(f.anonymous);
    expect(await i36Required(page)).toBe(false);
    await expect.poll(()=>i35View(page)).toEqual(i35Empty);
  });
}
for(const mode of ['login','rotation'] as const)for(const failure of [false,true]){
  test('I36 tenant old replacement cannot release fresh owner '+mode+' '+failure,async({page})=>{
    const f=await open(page,'tenant');await f.login('first');await f.verify();
    let calls=0,releaseOld!:()=>void,releaseNew!:()=>void;
    const oldWait=new Promise<void>(r=>releaseOld=r),newWait=new Promise<void>(r=>releaseNew=r);
    await page.route('**'+f.prefix+'factor/replace',async r=>{
      const n=++calls;
      if(n===1){await oldWait;return failure?r.fulfill({status:403,json:{}}):r.fulfill({json:{...i36Receipt,challenge:'obsolete'}});}
      if(n===2)await newWait;
      return r.fulfill({json:i36Receipt});
    });
    await page.route('**'+f.prefix+'sessions/rotate',r=>r.fulfill({json:{...receipt(),csrfToken:'b'.repeat(64)}}));
    const old=i36Replace(page);let fresh:Promise<boolean>|undefined;
    try{
      await expect.poll(()=>calls).toBe(1);
      if(mode==='rotation')await i36Rotate(page);else{await f.login('second');await f.verify();}
      fresh=i36Replace(page);await expect.poll(()=>calls).toBe(2);
      releaseOld();expect(await old).toBe(!failure);
      await expect.poll(f.snapshot).toEqual({...f.anonymous,state:'authenticated',hasCsrf:true});
      expect(await i36Required(page)).toBe(false);
      expect(await i36Replace(page)).toBe(false);expect(calls).toBe(2);
      releaseNew();expect(await fresh).toBe(true);
    }finally{releaseOld();releaseNew();await Promise.allSettled(fresh?[old,fresh]:[old]);}
    await expect.poll(f.snapshot).toEqual({...f.anonymous,state:'challenge',challenge:i36Receipt.challenge});
    expect(await i36Required(page)).toBe(true);
    await expect.poll(()=>i35View(page)).toEqual(i35Empty);
  });
}
