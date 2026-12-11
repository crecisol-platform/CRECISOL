/** Product Angular services with synthetic HTTP and deterministic response ordering. */
import { test, expect, type Page } from '@playwright/test';

type Realm='tenant'|'platform';
type Mode='same'|'rotation'|'new-login'|'logout';
type Signal<T>={():T;set(value:T):void};
type Session={id:string;device:string;lastSeenAtUtc:string;expiresAtUtc:string};
type Profile={displayName:string;language:string;timeZone:string;hasPhoto:boolean};
type Policy={idleMinutes:number;revision:number;canManage:boolean};
type Service={
  state():string;restoring():boolean;sessionEndedNotice():boolean;clear():void;rotateSession():Promise<void>;
  beginLogin(mailbox:string,password:string):Promise<void>;verifyMfa(code:string):Promise<void>;
  login(mailbox:string,password:string):Promise<void>;mfa(code:string):Promise<void>;
  activityLastSent:number;activityInFlight:boolean;onRealActivity():void;
  post(...args:unknown[]):Promise<unknown>;
  loadAbuse():Promise<void>;loadSessionPolicy():Promise<void>;updateSessionPolicy(minutes:string,revision:string,code:string):Promise<void>;
  loadSessions():Promise<void>;loadProfile():Promise<void>;
  abuse:Signal<{kind:string;count:number}[]>;abuseLoaded:Signal<boolean>;
  sessionPolicy:Signal<Policy|null>;sessions:Signal<Session[]>;sessionsLoaded:Signal<boolean>;
  profile:Signal<Profile|null>;profileLoaded:Signal<boolean>;photo:Signal<string>;
};
type DebugWindow=Window&{ng:{getComponent(el:Element):{identity:Service;platform:Service}},i23Settled?:number};
const profile=(name:string,hasPhoto=false):Profile=>({displayName:name,language:'es',timeZone:'UTC',hasPhoto});
const sessions=(name:string):Session[]=>[{id:name,device:'Synthetic',lastSeenAtUtc:new Date().toISOString(),expiresAtUtc:new Date(Date.now()+300000).toISOString()}];
const policy=(revision:number):Policy=>({idleMinutes:30,revision,canManage:revision!==1});
const signal=(name:string)=>[{kind:name,count:1}];
async function setup(page:Page,realm:Realm){
  const prefix=realm==='tenant'?'/api/v1/identity/':'/api/v1/platform-identity/';
  const selector=realm==='tenant'?'cs-identity-portal':'cs-platform-identity-panel';
  const restore=realm==='tenant'?'browser/restore':'restore',mfa=realm==='tenant'?'mfa/verify':'mfa';
  const expiry=()=>new Date(Date.now()+30*60_000).toISOString();
  await page.route('**/api/v1/**',r=>r.fulfill({status:404,body:''}));
  await page.route('**'+prefix+'**',r=>{
    const op=new URL(r.request().url()).pathname.slice(prefix.length);
    if(op===restore)return r.fulfill({json:{csrfToken:'a'.repeat(64),expiresAtUtc:expiry(),idleMinutes:30}});
    if(op==='login')return r.fulfill({json:{challenge:'d'.repeat(64),stepUpRequired:true}});
    if(op===mfa)return r.fulfill({json:{csrfToken:'c'.repeat(64),expiresAtUtc:expiry(),idleMinutes:30}});
    if(op==='sessions/rotate')return r.fulfill({json:{csrfToken:'b'.repeat(64),expiresAtUtc:expiry(),idleMinutes:30}});
    if(op==='sessions')return r.fulfill({json:{sessions:[]}});
    if(op==='profile/read')return r.fulfill({json:profile('Synthetic')});
    return r.fulfill({json:{accepted:true}});
  });
  await page.goto(realm==='tenant'?'/cuenta?vista=resumen':'/cuenta?vista=operadores');
  const snapshot=()=>page.evaluate(({realm,selector})=>{
    const el=document.querySelector(selector);if(!el)return null;
    const c=(window as unknown as DebugWindow).ng.getComponent(el),s=realm==='tenant'?c.identity:c.platform;
    return {state:s.state(),restoring:s.restoring(),busy:s.activityInFlight,ended:s.sessionEndedNotice()};
  },{realm,selector});
  await expect.poll(snapshot).toEqual({state:'authenticated',restoring:false,busy:false,ended:false});
  const replace=(mode:Mode)=>page.evaluate(async({realm,selector,mode})=>{
    const c=(window as unknown as DebugWindow).ng.getComponent(document.querySelector(selector)!),s=realm==='tenant'?c.identity:c.platform;
    if(mode==='rotation')await s.rotateSession();
    if(mode==='logout')s.clear();
    if(mode==='new-login'){s.clear();if(realm==='tenant'){await s.beginLogin('next@example.test','test-only');await s.verifyMfa('123456');}
      else{await s.login('next@example.test','test-only');await s.mfa('123456');}}
  },{realm,selector,mode});
  return {prefix,selector,snapshot,replace};
}
async function observeActivity(page:Page,realm:Realm,selector:string){
  // Observe completion without replacing real HTTP, response handling or guards.
  await page.evaluate(({realm,selector})=>{
    const w=window as unknown as DebugWindow,c=w.ng.getComponent(document.querySelector(selector)!);
    const s=realm==='tenant'?c.identity:c.platform;w.i23Settled=0;
    const original=s.post.bind(s);
    s.post=(...args:unknown[])=>original(...args).finally(()=>{
      if(args[0]==='sessions/keepalive')w.i23Settled=(w.i23Settled??0)+1;
    });
  },{realm,selector});
  return {
    start:()=>page.evaluate(({realm,selector})=>{
      const c=(window as unknown as DebugWindow).ng.getComponent(document.querySelector(selector)!),s=realm==='tenant'?c.identity:c.platform;
      s.activityLastSent=0;s.onRealActivity();
    },{realm,selector}),
    settled:()=>page.evaluate(()=>(window as unknown as DebugWindow).i23Settled??0)
  };
}
for(const realm of ['tenant','platform'] as const){
  for(const mode of ['same','rotation','new-login','logout'] as const)for(const status of [200,401]){
    test('I23 '+realm+' keepalive '+mode+' '+status,async({page})=>{
      const f=await setup(page,realm),activity=await observeActivity(page,realm,f.selector);
      let seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
      await page.route('**'+f.prefix+'sessions/keepalive',async r=>{
        expect(r.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
        seen=true;await held;return r.fulfill({status,json:{accepted:true}});
      });
      await activity.start();
      try{await expect.poll(()=>seen).toBe(true);await expect.poll(async()=>(await f.snapshot())?.busy).toBe(true);
        await f.replace(mode);if(mode!=='same')await expect.poll(async()=>(await f.snapshot())?.busy).toBe(false);}
      finally{release();}
      await expect.poll(activity.settled).toBe(1);
      const denied=mode==='same'&&status===401;
      await expect.poll(f.snapshot).toEqual({state:denied||mode==='logout'?'anonymous':'authenticated',restoring:false,busy:false,ended:denied});
    });
  }
  for(const mode of ['rotation','new-login'] as const)for(const status of [200,401]){
    test('I23 '+realm+' old finalizer owns no new request '+mode+' '+status,async({page})=>{
      const f=await setup(page,realm),activity=await observeActivity(page,realm,f.selector);
      let first!:()=>void,second!:()=>void;
      const a=new Promise<void>(r=>first=r),b=new Promise<void>(r=>second=r);
      const headers:string[]=[];
      await page.route('**'+f.prefix+'sessions/keepalive',async r=>{
        headers.push(r.request().headers()['x-crecisol-csrf']??'');
        if(headers.length===1){await a;return r.fulfill({status,json:{accepted:true}});}
        await b;return r.fulfill({json:{accepted:true}});
      });
      await activity.start();
      try{
        await expect.poll(()=>headers.length).toBe(1);await f.replace(mode);await activity.start();
        await expect.poll(()=>headers).toEqual(['a'.repeat(64),(mode==='rotation'?'b':'c').repeat(64)]);
        first();await expect.poll(activity.settled).toBe(1);
        await expect.poll(f.snapshot).toEqual({state:'authenticated',restoring:false,busy:true,ended:false});
        await activity.start();expect(headers.length).toBe(2);
      }finally{first();second();}
      await expect.poll(activity.settled).toBe(2);
      await expect.poll(f.snapshot).toEqual({state:'authenticated',restoring:false,busy:false,ended:false});
    });
  }
}
type Action='abuse'|'policy'|'update'|'sessions'|'profile';
const ops:Record<Action,string>={abuse:'abuse-summary',policy:'session-policy',update:'session-policy/update',sessions:'sessions',profile:'profile/read'};
const data=(action:Action,name:string)=>action==='abuse'?{signals:signal(name)}:
  action==='policy'||action==='update'?policy(name==='old'?1:2):
  action==='sessions'?{sessions:sessions(name)}:profile(name);
async function view(page:Page){
  return page.evaluate(()=>{
    const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-platform-identity-panel')!).platform;
    return {state:s.state(),abuse:s.abuse().map(x=>x.kind),abuseLoaded:s.abuseLoaded(),
      policy:s.sessionPolicy(),sessions:s.sessions().map(x=>x.id),sessionsLoaded:s.sessionsLoaded(),
      profile:s.profile()?.displayName??'',profileLoaded:s.profileLoaded(),photo:s.photo()};
  });
}
async function invoke(page:Page,action:Action){
  return page.evaluate(async action=>{
    const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-platform-identity-panel')!).platform;
    try{
      if(action==='abuse')await s.loadAbuse();
      if(action==='policy')await s.loadSessionPolicy();
      if(action==='update')await s.updateSessionPolicy('30','1','123456');
      if(action==='sessions')await s.loadSessions();
      if(action==='profile')await s.loadProfile();
      return true;
    }catch{return false;}
  },action);
}
const selected=(v:Awaited<ReturnType<typeof view>>,action:Action)=>action==='abuse'?[v.abuse,v.abuseLoaded]:
  action==='policy'||action==='update'?v.policy:action==='sessions'?[v.sessions,v.sessionsLoaded]:[v.profile,v.profileLoaded,v.photo];
const expected=(action:Action,name:string)=>action==='abuse'||action==='sessions'?name?[[name],true]:[[],false]:
  action==='policy'||action==='update'?name?policy(name==='old'?1:2):null:[name,!!name,''];
for(const action of Object.keys(ops) as Action[])for(const mode of ['same','rotation','new-login','logout'] as const)for(const fail of [false,true]){
  test('I23 operator read '+action+' '+mode+' '+fail,async({page})=>{
    const f=await setup(page,'platform');let seen=false,release!:()=>void;
    const held=new Promise<void>(r=>release=r);
    await page.route('**'+f.prefix+ops[action],async r=>{
      if(seen||r.request().headers()['x-crecisol-csrf']!=='a'.repeat(64))return r.fallback();
      seen=true;await held;return fail?r.fulfill({status:403,json:{}}):r.fulfill({json:data(action,'old')});
    });
    const pending=invoke(page,action);
    try{
      await expect.poll(()=>seen).toBe(true);await f.replace(mode);
      if(mode!=='logout')await page.evaluate(({action,sampleProfile,sampleSessions,samplePolicy,sampleSignal})=>{
        const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-platform-identity-panel')!).platform;
        if(action==='abuse'){s.abuse.set(sampleSignal);s.abuseLoaded.set(true);}
        if(action==='policy'||action==='update')s.sessionPolicy.set(samplePolicy);
        if(action==='sessions'){s.sessions.set(sampleSessions);s.sessionsLoaded.set(true);}
        if(action==='profile'){s.profile.set(sampleProfile);s.profileLoaded.set(true);s.photo.set('');}
      },{action,sampleProfile:profile('fresh'),sampleSessions:sessions('fresh'),samplePolicy:policy(2),sampleSignal:signal('fresh')});
    }finally{release();}
    expect(await pending).toBe(!fail);
    const name=mode==='same'?(fail?'':'old'):mode==='logout'?'':'fresh';
    await expect.poll(async()=>selected(await view(page),action)).toEqual(expected(action,name));
    await expect.poll(async()=>(await view(page)).state).toBe(mode==='logout'?'anonymous':'authenticated');
  });
}
for(const boundary of ['read','photo'] as const)for(const mode of ['same','rotation','new-login'] as const){
  test('I23 profile asynchronous boundary '+boundary+' '+mode,async({page})=>{
    const f=await setup(page,'platform');let seen=false,release!:()=>void,photos=0;
    const held=new Promise<void>(r=>release=r);
    await page.route('**'+f.prefix+'profile/read',async r=>{
      if(r.request().headers()['x-crecisol-csrf']!=='a'.repeat(64))return r.fallback();
      if(boundary==='read'){seen=true;await held;}
      return r.fulfill({json:profile('old',true)});
    });
    await page.route('**'+f.prefix+'profile/photo',async r=>{
      photos++;if(boundary==='photo'){seen=true;await held;}
      return r.fulfill({json:{png:'YWJj'}});
    });
    const pending=invoke(page,'profile');
    try{
      await expect.poll(()=>seen).toBe(true);await f.replace(mode);
      if(mode!=='same')await page.evaluate(sample=>{
        const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-platform-identity-panel')!).platform;
        s.profile.set(sample);s.profileLoaded.set(true);s.photo.set('data:image/png;base64,ZGVm');
      },profile('fresh'));
    }finally{release();}
    expect(await pending).toBe(true);
    expect(photos).toBe(boundary==='read'&&mode!=='same'?0:1);
    await expect.poll(async()=>selected(await view(page),'profile')).toEqual(mode==='same'?['old',true,'data:image/png;base64,YWJj']:['fresh',true,'data:image/png;base64,ZGVm']);
  });
}
test('I23 rotation discards cached operator policy and abuse summary',async({page})=>{
  const f=await setup(page,'platform');
  await page.evaluate(({p,a})=>{
    const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-platform-identity-panel')!).platform;
    s.sessionPolicy.set(p);s.abuse.set(a);s.abuseLoaded.set(true);
  },{p:policy(2),a:signal('old')});
  await f.replace('rotation');
  await expect.poll(async()=>{const v=await view(page);return {policy:v.policy,abuse:v.abuse,loaded:v.abuseLoaded};})
    .toEqual({policy:null,abuse:[],loaded:false});
});

/** I31: profiles must not retain a previously authorized name or image after denial/rotation. */
const i31Png='iVBORw0KGgoAAAANSUhEUgAAAEAAAABACAIAAAAlC+aJAAAAUUlEQVR42u3PMQ0AMAgAMJga5CAH+VPBQdI6aFZPXPbiOAEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAYF9H31nAXDA2Uj3AAAAAElFTkSuQmCC';
const i31Photo={png:i31Png,mime:'image/png',width:64,height:64};
const i31Image='data:image/png;base64,'+i31Png;
type I31Service=Service&{rememberOwnPhotoRestriction(context:number):void;delegationContext():number;photoRestrictionKnown():boolean};
async function i31View(page:Page,realm:Realm,selector:string){
  return page.evaluate(({realm,selector})=>{
    const c=(window as unknown as DebugWindow).ng.getComponent(document.querySelector(selector)!);
    const s=realm==='tenant'?c.identity:c.platform;
    return {name:s.profile()?.displayName??'',photo:s.photo(),loaded:realm==='platform'?s.profileLoaded():null};
  },{realm,selector});
}
function i31Load(page:Page,realm:Realm,selector:string){
  return page.evaluate(async({realm,selector})=>{
    const c=(window as unknown as DebugWindow).ng.getComponent(document.querySelector(selector)!);
    try{await (realm==='tenant'?c.identity:c.platform).loadProfile();return true;}catch{return false;}
  },{realm,selector});
}
function i31Rotate(page:Page,realm:Realm,selector:string){
  return page.evaluate(async({realm,selector})=>{
    const c=(window as unknown as DebugWindow).ng.getComponent(document.querySelector(selector)!);
    try{await (realm==='tenant'?c.identity:c.platform).rotateSession();return true;}catch{return false;}
  },{realm,selector});
}
const i31Expected=(realm:Realm,name='',photo='')=>({name,photo,loaded:realm==='platform'?!!name:null});
async function i31Seed(page:Page,realm:Realm,prefix:string,selector:string){
  await page.route('**'+prefix+'profile/read',r=>r.fulfill({json:profile('Previous synthetic profile',true)}));
  await page.route('**'+prefix+'profile/photo',r=>r.fulfill({json:i31Photo}));
  expect(await i31Load(page,realm,selector)).toBe(true);
  await expect.poll(()=>i31View(page,realm,selector)).toEqual(i31Expected(realm,'Previous synthetic profile',i31Image));
}
for(const realm of ['tenant','platform'] as const){
  test('I31 '+realm+' denied new read clears previously loaded profile',async({page})=>{
    const f=await setup(page,realm);await i31Seed(page,realm,f.prefix,f.selector);
    let seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
    await page.route('**'+f.prefix+'profile/read',async r=>{seen=true;await held;return r.fulfill({status:403,json:{}});});
    const pending=i31Load(page,realm,f.selector);
    try{await expect.poll(()=>seen).toBe(true);await expect.poll(()=>i31View(page,realm,f.selector)).toEqual(i31Expected(realm));}
    finally{release();}
    expect(await pending).toBe(false);
    await expect.poll(()=>i31View(page,realm,f.selector)).toEqual(i31Expected(realm));
  });
  for(const mode of ['valid','denied','malformed'] as const){
    test('I31 '+realm+' profile cache on rotation '+mode,async({page})=>{
      const f=await setup(page,realm);await i31Seed(page,realm,f.prefix,f.selector);
      await page.route('**'+f.prefix+'sessions/rotate',r=>mode==='denied'?r.fulfill({status:403,json:{}}):r.fulfill({json:{csrfToken:mode==='malformed'?'invalid':'b'.repeat(64),expiresAtUtc:new Date(Date.now()+30*60_000).toISOString(),idleMinutes:30}}));
      expect(await i31Rotate(page,realm,f.selector)).toBe(mode==='valid');
      await expect.poll(()=>i31View(page,realm,f.selector)).toEqual(mode==='denied'?i31Expected(realm,'Previous synthetic profile',i31Image):i31Expected(realm));
      await expect.poll(async()=>(await f.snapshot())?.state).toBe(mode==='malformed'?'anonymous':'authenticated');
    });
  }
  for(const boundary of ['read','photo'] as const)for(const oldFails of [false,true])for(const latestFails of [false,true]){
    test('I31 '+realm+' profile ownership '+boundary+' '+oldFails+' '+latestFails,async({page})=>{
      const f=await setup(page,realm);await i31Seed(page,realm,f.prefix,f.selector);
      let reads=0,photos=0,seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
      await page.route('**'+f.prefix+'profile/read',async r=>{
        if(++reads===1){if(boundary==='read'){seen=true;await held;if(oldFails)return r.fulfill({status:403,json:{}});}return r.fulfill({json:profile('Obsolete synthetic',true)});}
        return latestFails?r.fulfill({status:403,json:{}}):r.fulfill({json:profile('Fresh synthetic',false)});
      });
      await page.route('**'+f.prefix+'profile/photo',async r=>{
        photos++;if(boundary==='photo'){seen=true;await held;if(oldFails)return r.fulfill({status:403,json:{}});}
        return r.fulfill({json:i31Photo});
      });
      const old=i31Load(page,realm,f.selector);
      try{
        await expect.poll(()=>seen).toBe(true);
        expect(await i31Load(page,realm,f.selector)).toBe(!latestFails);
        await expect.poll(()=>i31View(page,realm,f.selector)).toEqual(i31Expected(realm,latestFails?'':'Fresh synthetic'));
      }finally{release();}
      expect(await old).toBe(!oldFails);
      await expect.poll(()=>i31View(page,realm,f.selector)).toEqual(i31Expected(realm,latestFails?'':'Fresh synthetic'));
      expect(photos).toBe(boundary==='photo'?1:0);
    });
  }
}
for(const failure of ['denied','mime','width','format'] as const){
  test('I31 tenant rejected photo preserves only fresh authorized metadata '+failure,async({page})=>{
    const f=await setup(page,'tenant');await i31Seed(page,'tenant',f.prefix,f.selector);
    await page.route('**'+f.prefix+'profile/read',r=>r.fulfill({json:profile('Fresh synthetic',true)}));
    await page.route('**'+f.prefix+'profile/photo',r=>failure==='denied'?r.fulfill({status:403,json:{}}):r.fulfill({json:{...i31Photo,...(failure==='mime'?{mime:'image/jpeg'}:failure==='width'?{width:32}:{png:'?bad?'})}}));
    expect(await i31Load(page,'tenant',f.selector)).toBe(false);
    await expect.poll(()=>i31View(page,'tenant',f.selector)).toEqual(i31Expected('tenant','Fresh synthetic'));
  });
}
for(const timing of ['before-read','during-photo'] as const){
  test('I31 tenant photo restriction '+timing,async({page})=>{
    const f=await setup(page,'tenant');await i31Seed(page,'tenant',f.prefix,f.selector);
    const restrict=()=>page.evaluate(()=>{
      const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity as I31Service;
      s.rememberOwnPhotoRestriction(s.delegationContext());
    });
    let seen=false,photos=0,release!:()=>void;const held=new Promise<void>(r=>release=r);
    await page.route('**'+f.prefix+'profile/read',r=>r.fulfill({json:profile('Fresh synthetic',true)}));
    await page.route('**'+f.prefix+'profile/photo',async r=>{photos++;seen=true;await held;return r.fulfill({json:i31Photo});});
    if(timing==='before-read')await restrict();
    const pending=i31Load(page,'tenant',f.selector);
    try{if(timing==='during-photo'){await expect.poll(()=>seen).toBe(true);await restrict();}}
    finally{release();}
    expect(await pending).toBe(true);
    await expect.poll(()=>i31View(page,'tenant',f.selector)).toEqual(i31Expected('tenant','Fresh synthetic'));
    expect(photos).toBe(timing==='during-photo'?1:0);
    expect(await page.evaluate(()=>{
      const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity as I31Service;
      return s.photoRestrictionKnown();
    })).toBe(true);
  });
}

/** I32: one session rotation owns the entire request and subsequent session-list refresh. */
const i32Receipt=(token:string)=>({csrfToken:token.repeat(64),expiresAtUtc:new Date(Date.now()+30*60_000).toISOString(),idleMinutes:30});
function i32Rotate(page:Page,realm:Realm,selector:string){
  return page.evaluate(async({realm,selector})=>{
    const c=(window as unknown as DebugWindow).ng.getComponent(document.querySelector(selector)!);
    try{await (realm==='tenant'?c.identity:c.platform).rotateSession();return true;}catch{return false;}
  },{realm,selector});
}
function i32Csrf(page:Page,realm:Realm,selector:string){
  return page.evaluate(({realm,selector})=>{
    const c=(window as unknown as DebugWindow).ng.getComponent(document.querySelector(selector)!);
    const s=(realm==='tenant'?c.identity:c.platform) as Service&{csrfValue?:string|null;csrf?:string};
    return (realm==='tenant'?s.csrfValue:s.csrf)||'';
  },{realm,selector});
}
for(const realm of ['tenant','platform'] as const){
  for(const mode of ['anonymous','challenge'] as const){
    test('I32 '+realm+' rotation rejected without authenticated context '+mode,async({page})=>{
      const f=await setup(page,realm);await f.replace('logout');
      if(mode==='challenge')await page.evaluate(async({realm,selector})=>{
        const c=(window as unknown as DebugWindow).ng.getComponent(document.querySelector(selector)!);
        if(realm==='tenant')await c.identity.beginLogin('synthetic@example.test','test-only');
        else await c.platform.login('synthetic@example.test','test-only');
      },{realm,selector:f.selector});
      let calls=0;await page.route('**'+f.prefix+'sessions/rotate',r=>{calls++;return r.fulfill({status:403,json:{}});});
      expect(await i32Rotate(page,realm,f.selector)).toBe(false);expect(calls).toBe(0);
      await expect.poll(async()=>(await f.snapshot())?.state).toBe(mode);
    });
  }
  test('I32 '+realm+' rotation single owner through list refresh',async({page})=>{
    const f=await setup(page,realm);
    const sent:string[]=[],lists:string[]=[];let releaseRotate!:()=>void,releaseList!:()=>void;
    const rotateWait=new Promise<void>(r=>releaseRotate=r),listWait=new Promise<void>(r=>releaseList=r);
    await page.route('**'+f.prefix+'sessions/rotate',async r=>{
      sent.push(r.request().headers()['x-crecisol-csrf']||'');
      if(sent.length===1){await rotateWait;return r.fulfill({json:i32Receipt('b')});}
      return r.fulfill({status:403,json:{}});
    });
    await page.route('**'+f.prefix+'sessions',async r=>{
      lists.push(r.request().headers()['x-crecisol-csrf']||'');
      if(lists.length===1)await listWait;
      return r.fulfill({json:{sessions:[]}});
    });
    const first=i32Rotate(page,realm,f.selector);
    try{
      await expect.poll(()=>sent).toEqual(['a'.repeat(64)]);
      expect(await i32Rotate(page,realm,f.selector)).toBe(false);expect(sent).toHaveLength(1);
      releaseRotate();await expect.poll(()=>lists).toEqual(['b'.repeat(64)]);
      expect(await i32Rotate(page,realm,f.selector)).toBe(false);expect(sent).toHaveLength(1);
    }finally{releaseRotate();releaseList();}
    expect(await first).toBe(true);
    // A failed server request is expected here; it must reach transport after release.
    expect(await i32Rotate(page,realm,f.selector)).toBe(false);expect(sent).toEqual(['a'.repeat(64),'b'.repeat(64)]);
  });
  for(const failure of ['denied','malformed','reload'] as const){
    test('I32 '+realm+' rotation releases owner after '+failure,async({page})=>{
      const f=await setup(page,realm);let calls=0,lists=0;
      await page.route('**'+f.prefix+'sessions/rotate',r=>{
        if(++calls===1){
          if(failure==='denied')return r.fulfill({status:403,json:{}});
          if(failure==='malformed')return r.fulfill({json:{...i32Receipt('b'),csrfToken:'invalid'}});
        }
        return r.fulfill({json:i32Receipt(calls===1?'b':'d')});
      });
      await page.route('**'+f.prefix+'sessions',r=>{
        if(++lists===1&&failure==='reload')return r.fulfill({status:403,json:{}});
        return r.fulfill({json:{sessions:[]}});
      });
      expect(await i32Rotate(page,realm,f.selector)).toBe(false);
      expect(calls).toBe(1);
      await expect.poll(async()=>(await f.snapshot())?.state).toBe(failure==='malformed'?'anonymous':'authenticated');
      if(failure==='malformed')await f.replace('new-login');
      expect(await i32Rotate(page,realm,f.selector)).toBe(true);expect(calls).toBe(2);
      await expect.poll(()=>i32Csrf(page,realm,f.selector)).toBe('d'.repeat(64));
    });
  }
  for(const boundary of ['rotation','reload'] as const)for(const oldFails of [false,true]){
    test('I32 '+realm+' obsolete '+boundary+' cannot release new rotation '+oldFails,async({page})=>{
      const f=await setup(page,realm);const sent:string[]=[],lists:string[]=[];
      let seen=false,releaseOld!:()=>void,releaseNew!:()=>void;
      const oldWait=new Promise<void>(r=>releaseOld=r),newWait=new Promise<void>(r=>releaseNew=r);
      await page.route('**'+f.prefix+'sessions/rotate',async r=>{
        sent.push(r.request().headers()['x-crecisol-csrf']||'');const n=sent.length;
        if(n===1){if(boundary==='rotation'){seen=true;await oldWait;if(oldFails)return r.fulfill({status:403,json:{}});}return r.fulfill({json:i32Receipt('b')});}
        if(n===2){await newWait;return r.fulfill({json:i32Receipt('d')});}
        return r.fulfill({status:403,json:{}});
      });
      await page.route('**'+f.prefix+'sessions',async r=>{
        const csrf=r.request().headers()['x-crecisol-csrf']||'';lists.push(csrf);
        if(boundary==='reload'&&csrf==='b'.repeat(64)){seen=true;await oldWait;if(oldFails)return r.fulfill({status:403,json:{}});}
        return r.fulfill({json:{sessions:[]}});
      });
      const old=i32Rotate(page,realm,f.selector);let fresh:Promise<boolean>|undefined;
      try{
        await expect.poll(()=>seen).toBe(true);await f.replace('new-login');
        fresh=i32Rotate(page,realm,f.selector);await expect.poll(()=>sent).toEqual(['a'.repeat(64),'c'.repeat(64)]);
        releaseOld();expect(await old).toBe(!oldFails);
        await expect.poll(()=>i32Csrf(page,realm,f.selector)).toBe('c'.repeat(64));
        expect(await i32Rotate(page,realm,f.selector)).toBe(false);expect(sent).toHaveLength(2);
        releaseNew();expect(await fresh).toBe(true);
      }finally{releaseOld();releaseNew();await Promise.allSettled(fresh?[old,fresh]:[old]);}
      await expect.poll(()=>i32Csrf(page,realm,f.selector)).toBe('d'.repeat(64));
      expect(lists).toEqual(boundary==='reload'?['b'.repeat(64),'d'.repeat(64)]:['d'.repeat(64)]);
    });
  }
}
