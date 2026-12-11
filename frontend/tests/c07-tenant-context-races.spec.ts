/** I19 actual tenant Angular service and Chromium image decoder; synthetic HTTP only. */
import { test, expect, type Page } from '@playwright/test';

type Identity = {
  state(): string; restoring(): boolean; idleMinutes(): number;
  clear(): void; beginLogin(mailbox: string,password:string): Promise<void>; verifyMfa(code:string): Promise<void>;
  rotateSession(): Promise<void>; uploadPhoto(file:File):Promise<void>;
  registerPasskey(code:string):Promise<void>;
  saveProfile(name:string,language:string,zone:string):Promise<void>;
  revokeSession(id:string):Promise<void>; revokeAllSessions(code:string):Promise<void>;
  changePassword(old:string,next:string,code:string):Promise<void>;
  completeMailbox(token:string,code:string):Promise<void>; refreshSessions():Promise<void>;
};
type Mode='same'|'rotation'|'new-login'|'failure';
type Action='upload'|'profile'|'revoke-one'|'revoke-all'|'password'|'mailbox'|'sessions';
type DebugWindow=Window & {ng:{getComponent(el:Element):{identity:Identity}},
  i19Release?:()=>void; i19DecodeSeen?:boolean};
const realm='/api/v1/identity/';
const actions:Record<Action,string>={upload:'profile/photo-upload',profile:'profile/save',
  'revoke-one':'sessions/revoke','revoke-all':'sessions/revoke-all',password:'password/change',
  mailbox:'mailbox/complete',sessions:'sessions'};
const expiry=(minutes=30)=>new Date(Date.now()+minutes*60_000).toISOString();
async function snapshot(page:Page) {
  return page.evaluate(()=>{
    const identity=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity;
    return {state:identity.state(),idle:identity.idleMinutes(),restoring:identity.restoring()};
  });
}
async function replaceContext(page:Page,mode:Mode) {
  await page.evaluate(async mode=>{
    const i=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity;
    if(mode==='rotation')await i.rotateSession();
    if(mode==='new-login'){i.clear();await i.beginLogin('synthetic-next@example.test','test-only');await i.verifyMfa('123456');}
  },mode);
  await expect.poll(()=>snapshot(page)).toEqual({state:'authenticated',idle:30,restoring:false});
}
async function setup(page:Page,action:Action,mode:Mode,holdDecode=false) {
  const csrf='a'.repeat(64),rotated='b'.repeat(64),logged='c'.repeat(64);
  const events:{op:string;csrf:string;pixels?:number}[]=[];
  let release!:()=>void,mark!:()=>void;
  const held=new Promise<void>(resolve=>release=resolve),seen=new Promise<void>(resolve=>mark=resolve);
  let captured=false,armed=false;
  await page.route('**/api/v1/**',r=>r.fulfill({status:404,body:''}));
  await page.route('**'+realm+'**',async r=>{
    const op=new URL(r.request().url()).pathname.slice(realm.length);
    const header=r.request().headers()['x-crecisol-csrf']??'';
    let pixels:number|undefined;
    if(op==='profile/photo-upload'){
      const body=r.request().postDataJSON(); expect(Object.keys(body)).toEqual(['pixels']);
      pixels=Buffer.from(body.pixels,'base64').length;
    }
    events.push({op,csrf:header,pixels});
    if(op==='browser/restore')return r.fulfill({json:{csrfToken:csrf,expiresAtUtc:expiry(),idleMinutes:30}});
    if(op==='login')return r.fulfill({json:{challenge:'d'.repeat(64),stepUpRequired:true}});
    if(op==='mfa/verify')return r.fulfill({json:{csrfToken:logged,expiresAtUtc:expiry(),idleMinutes:30}});
    if(op==='sessions/rotate')return r.fulfill({json:{csrfToken:rotated,expiresAtUtc:expiry(),idleMinutes:30}});
    if(armed&&op===actions[action]&&!captured&&!holdDecode&&
       !(action==='sessions'&&header!==csrf)){
      captured=true;mark();await held;
      if(mode==='failure'||action==='sessions')return r.fulfill({status:action==='sessions'?401:503,body:''});
      return r.fulfill({json:{accepted:true},headers:{'X-Crecisol-Session-Expires-At':expiry(5),'X-Crecisol-Idle-Minutes':'5'}});
    }
    if(op==='sessions')return r.fulfill({json:{sessions:[]}});
    if(op==='profile/read')return r.fulfill({json:{displayName:'Synthetic',language:'es',timeZone:'UTC',hasPhoto:false}});
    return r.fulfill({json:{accepted:true}});
  });
  await page.goto('/cuenta?vista=resumen');
  await expect.poll(async()=>{try{return await snapshot(page)}catch{return null}})
    .toEqual({state:'authenticated',idle:30,restoring:false});
  armed=true;
  return {events,seen,release,captured:()=>captured};
}
async function invoke(page:Page,action:Action,holdDecode=false) {
  return page.evaluate(async({action,holdDecode})=>{
    const win=window as unknown as DebugWindow;
    const i=win.ng.getComponent(document.querySelector('cs-identity-portal')!).identity;
    try {
      if(action==='upload'){
        const canvas=document.createElement('canvas');canvas.width=16;canvas.height=16;
        const ctx=canvas.getContext('2d')!;ctx.fillStyle='#336699';ctx.fillRect(0,0,16,16);
        const blob=await new Promise<Blob>((resolve,reject)=>canvas.toBlob(b=>b?resolve(b):reject(new Error('PNG')),'image/png'));
        const file=new File([blob],'synthetic.png',{type:'image/png'});
        if(holdDecode){
          const real=file.arrayBuffer.bind(file);
          file.arrayBuffer=async()=>{win.i19DecodeSeen=true;await new Promise<void>(resolve=>win.i19Release=resolve);return real();};
        }
        await i.uploadPhoto(file);
      }
      if(action==='profile')await i.saveProfile('Synthetic','es','UTC');
      if(action==='revoke-one')await i.revokeSession('00000000-0000-0000-0000-000000000001');
      if(action==='revoke-all')await i.revokeAllSessions('123456');
      if(action==='password')await i.changePassword('test-only','next-test-only','123456');
      if(action==='mailbox')await i.completeMailbox('e'.repeat(64),'123456');
      if(action==='sessions')await i.refreshSessions();
      return true;
    }catch{return false;}
  },{action,holdDecode});
}
for(const mode of ['same','rotation','new-login'] as const) {
  test('I19 tenant PNG decode '+mode,async({page})=>{
    await page.setViewportSize(mode==='rotation'?{width:390,height:844}:{width:1280,height:900});
    const f=await setup(page,'upload',mode,true);
    const start=invoke(page,'upload',true);
    try{
      await expect.poll(()=>page.evaluate(()=>(window as unknown as DebugWindow).i19DecodeSeen===true)).toBe(true);
      await replaceContext(page,mode);
    }finally{await page.evaluate(()=>(window as unknown as DebugWindow).i19Release?.());}
    expect(await start).toBe(mode==='same');
    const uploads=f.events.filter(e=>e.op==='profile/photo-upload');
    expect(uploads.length).toBe(mode==='same'?1:0);
    if(mode==='same')expect(uploads[0]).toMatchObject({csrf:'a'.repeat(64),pixels:16384});
    await expect.poll(()=>snapshot(page)).toEqual({state:'authenticated',idle:30,restoring:false});
  });
}
for(const action of ['upload','profile','revoke-one','revoke-all','password','mailbox'] as const){
  for(const mode of ['same','rotation','new-login','failure'] as const){
    test('I19 tenant delayed receipt '+action+' '+mode,async({page})=>{
      const f=await setup(page,action,mode);
      const start=invoke(page,action);
      let before=0;
      try{
        await Promise.race([f.seen,start.then(()=>{if(!f.captured())throw new Error('Expected request not sent');})]);
        await replaceContext(page,mode);
        const follow=action==='revoke-one'?'sessions':'profile/read';
        before=f.events.filter(e=>e.op===follow).length;
      }finally{f.release();}
      expect(await start).toBe(mode!=='failure');
      const clears=['revoke-all','password','mailbox'].includes(action);
      const expectedState=mode==='same'&&clears?'anonymous':'authenticated';
      await expect.poll(()=>snapshot(page)).toEqual({state:expectedState,idle:mode==='same'&&!clears?5:30,restoring:false});
      if(!clears){
        const follow=action==='revoke-one'?'sessions':'profile/read';
        expect(f.events.filter(e=>e.op===follow).length).toBe(before+(mode==='same'?1:0));
      }
      expect(f.events.filter(e=>e.op===actions[action]).length).toBe(1);
    });
  }
}

for(const mode of ['same','rotation','new-login'] as const){
  test('I19 tenant delayed session 401 '+mode,async({page})=>{
    const f=await setup(page,'sessions',mode);
    const start=invoke(page,'sessions');
    try{
      await Promise.race([f.seen,start.then(()=>{if(!f.captured())throw new Error('Expected session validation not sent');})]);
      await replaceContext(page,mode);
    }finally{f.release();}
    expect(await start).toBe(false);
    await expect.poll(()=>snapshot(page)).toEqual({
      state:mode==='same'?'anonymous':'authenticated',idle:30,restoring:false
    });
    expect(f.events.filter(e=>e.op==='sessions'&&e.csrf==='a'.repeat(64)).length).toBeGreaterThanOrEqual(1);
  });
}

/** The WebAuthn dialog is substituted, not a claim of real authenticator certification.
 * Exercise both asynchronous boundaries, with real Angular service and HTTP. */
for(const boundary of ['options','prompt'] as const) {
  for(const mode of ['same','rotation','new-login'] as const) {
    test('I19 tenant passkey '+boundary+' '+mode,async({page})=>{
      await setup(page,'profile',mode);
      let release!:()=>void, mark!:()=>void;
      const held=new Promise<void>(r=>release=r), seen=new Promise<void>(r=>mark=r);
      const requests:string[]=[];
      await page.route('**'+realm+'passkeys/register-options',async r=>{
        requests.push('options');
        if(boundary==='options'){mark();await held;}
        return r.fulfill({json:{challenge:'synthetic-challenge',publicKey:{}}});
      });
      await page.route('**'+realm+'passkeys/register',r=>{
        requests.push('register:'+r.request().headers()['x-crecisol-csrf']);
        return r.fulfill({json:{accepted:true}});
      });
      await page.route('**'+realm+'passkeys',r=>r.fulfill({json:{passkeys:[]}}));
      await page.evaluate(boundary=>{
        const w=window as unknown as {i19Prompt?:boolean;i19ReleasePrompt?:()=>void};
        Object.defineProperty(PublicKeyCredential,'parseCreationOptionsFromJSON',{configurable:true,value:(v:unknown)=>v});
        Object.defineProperty(navigator.credentials,'create',{configurable:true,value:async()=>{
          w.i19Prompt=true;
          if(boundary==='prompt')await new Promise<void>(resolve=>w.i19ReleasePrompt=resolve);
          return {toJSON:()=>({id:'synthetic-credential'})};
        }});
      },boundary);
      const action=page.evaluate(async()=>{
        const i=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity;
        try{await i.registerPasskey('123456');return true;}catch{return false;}
      });
      try{
        if(boundary==='options')await Promise.race([seen,action.then(()=>{throw new Error('Options did not reach fixture');})]);
        else await expect.poll(()=>page.evaluate(()=>(window as unknown as {i19Prompt?:boolean}).i19Prompt===true)).toBe(true);
        await replaceContext(page,mode);
      }finally{
        release();
        await page.evaluate(()=>(window as unknown as {i19ReleasePrompt?:()=>void}).i19ReleasePrompt?.());
      }
      expect(await action).toBe(mode==='same');
      expect(requests).toEqual(mode==='same'?['options','register:'+'a'.repeat(64)]:['options']);
      if(boundary==='options'&&mode!=='same')expect(await page.evaluate(()=>(window as unknown as {i19Prompt?:boolean}).i19Prompt)).toBeUndefined();
      await expect.poll(()=>snapshot(page)).toEqual({state:'authenticated',idle:30,restoring:false});
    });
  }
}

/** I27: latest reference wins, independently for each operation; actual service, synthetic HTTP. */
type ReferenceKind='assisted'|'private';
type ReferenceIdentity=Identity&{
  requestAssisted(mailbox:string):Promise<void>;readPrivate(branchId:string,resourceId:string):Promise<void>;
  assistedReference():string;privateReference():string;
};
function referenceValue(page:Page,kind:ReferenceKind){
  return page.evaluate(kind=>{
    const i=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity as ReferenceIdentity;
    return kind==='assisted'?i.assistedReference():i.privateReference();
  },kind);
}
function requestReference(page:Page,kind:ReferenceKind,id:string){
  return page.evaluate(async({kind,id})=>{
    const i=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity as ReferenceIdentity;
    try{
      if(kind==='assisted')await i.requestAssisted(id+'@example.test');
      else await i.readPrivate('synthetic-branch',id);
      return true;
    }catch{return false;}
  },{kind,id});
}
function referenceEndpoint(kind:ReferenceKind){return '**'+realm+(kind==='assisted'?'assisted/request':'private/read');}
for(const kind of ['assisted','private'] as const){
  for(const oldFails of [false,true])for(const newFails of [false,true]){
    test('I27 latest '+kind+' reference '+oldFails+' '+newFails,async({page})=>{
      await setup(page,'profile','same');
      let calls=0,release!:()=>void;const held=new Promise<void>(r=>release=r);
      await page.route(referenceEndpoint(kind),async r=>{
        if(++calls===1){await held;return oldFails?r.fulfill({status:403,json:{}}):r.fulfill({json:{reference:'old-ref'}});}
        return newFails?r.fulfill({status:403,json:{}}):r.fulfill({json:{reference:'new-ref'}});
      });
      const old=requestReference(page,kind,'old');
      try{
        await expect.poll(()=>calls).toBe(1);
        expect(await requestReference(page,kind,'new')).toBe(!newFails);
        await expect.poll(()=>referenceValue(page,kind)).toBe(newFails?'':'new-ref');
      }finally{release();}
      expect(await old).toBe(!oldFails);
      await expect.poll(()=>referenceValue(page,kind)).toBe(newFails?'':'new-ref');
      expect(calls).toBe(2);
    });
  }
  for(const mode of ['rotation','new-login'] as const){
    test('I27 delayed '+kind+' reference after '+mode,async({page})=>{
      await setup(page,'profile','same');
      let seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
      await page.route(referenceEndpoint(kind),async r=>{
        seen=true;await held;return r.fulfill({json:{reference:'old-ref'}});
      });
      const old=requestReference(page,kind,'old');
      try{await expect.poll(()=>seen).toBe(true);await replaceContext(page,mode);}
      finally{release();}
      expect(await old).toBe(true);
      await expect.poll(()=>referenceValue(page,kind)).toBe('');
    });
    test('I27 published '+kind+' reference cleared by '+mode,async({page})=>{
      await setup(page,'profile','same');
      await page.route(referenceEndpoint(kind),r=>r.fulfill({json:{reference:'old-ref'}}));
      expect(await requestReference(page,kind,'old')).toBe(true);
      await expect.poll(()=>referenceValue(page,kind)).toBe('old-ref');
      await replaceContext(page,mode);
      await expect.poll(()=>referenceValue(page,kind)).toBe('');
    });
  }
}
test('I27 reference displayed in challenge is removed when MFA accepts session',async({page})=>{
  await setup(page,'profile','same');
  await page.route(referenceEndpoint('assisted'),r=>r.fulfill({json:{reference:'challenge-ref'}}));
  await page.evaluate(async()=>{
    const i=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity;
    i.clear();await i.beginLogin('synthetic@example.test','test-only');
  });
  expect(await requestReference(page,'assisted','challenge')).toBe(true);
  await expect.poll(()=>referenceValue(page,'assisted')).toBe('challenge-ref');
  await page.evaluate(async()=>{
    const i=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity;
    await i.verifyMfa('123456');
  });
  await expect.poll(()=>referenceValue(page,'assisted')).toBe('');
  await expect.poll(()=>snapshot(page)).toEqual({state:'authenticated',idle:30,restoring:false});
});
