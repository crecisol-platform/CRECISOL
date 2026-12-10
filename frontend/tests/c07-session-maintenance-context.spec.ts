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
