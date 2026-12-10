/** Real Angular service with synthetic HTTP. Private transport gates are
 * exercised separately from the public decoders and C06 rendered workflows. */
import { test, expect, type Page } from '@playwright/test';
type Mode='same'|'rotation'|'new-login'|'logout'|'failure';
type Row={id:string;requestedAtUtc:string;mailboxHint:string};
type Signal<T>={():T;set(value:T):void};
type Service={
  state():string;restoring():boolean;delegationContext():number;clear():void;
  beginLogin(mailbox:string,password:string):Promise<void>;verifyMfa(code:string):Promise<void>;rotateSession():Promise<void>;
  photo:Signal<string>;photoRestrictionKnown():boolean;rememberOwnPhotoRestriction(context:number):void;
  pendingMemberships:Signal<readonly Row[]>;pendingLoaded:Signal<boolean>;pendingDenied:Signal<boolean>;pendingNextCursor:Signal<string|null>;
  loadPendingMemberships(next?:boolean):Promise<void>;decideMembership(id:string,decision:string,reason:string,code:string):Promise<void>;
};
type DebugWindow=Window&{ng:{getComponent(el:Element):{identity:Service}}};
type Gate={name:string;op:string;args:unknown[];kind:'transport'|'notice'|'profile'|'restriction'};
const requestId='11111111-2222-4333-8444-555555555555',publicationId='22222222-3333-4444-8555-666666666666';
const marker={i22Fixture:true};
const gates:Gate[]=[
  {name:'delegationPost',op:'delegation/catalog',args:['catalog',marker],kind:'transport'},
  {name:'ownerRolePost',op:'owner/roles/catalog',args:['catalog',marker],kind:'transport'},
  {name:'ownerCeilingPost',op:'owner/ceilings/catalog',args:['catalog',marker],kind:'transport'},
  {name:'privacyPost',op:'privacy/requests/list',args:['list',marker],kind:'transport'},
  {name:'privacyDecisionPost',op:'privacy/review/catalog',args:['review','catalog',marker],kind:'transport'},
  {name:'privacyNotice',op:'privacy/notice/read',args:[requestId],kind:'notice'},
  {name:'privacyProfileAccess',op:'privacy/profile-access/read',args:[requestId],kind:'profile'},
  {name:'privacyPhotoRestrictionReceipt',op:'privacy/profile-photo-restriction/read',args:[requestId],kind:'restriction'}
];
const prefix='/api/v1/identity/';
const row=(id:string):Row=>({id,requestedAtUtc:new Date().toISOString(),mailboxHint:'s***'});
function receipt(kind:Gate['kind']){
  const common={requestId,publicationId,revision:'1',recordedAtUtc:new Date().toISOString(),disposition:'pending'};
  if(kind==='notice')return {...common,status:'evidence-requested'};
  if(kind==='profile')return {...common,displayName:'Synthetic profile',language:'es-HN',timeZone:'America/Tegucigalpa',photoPngBase64:null};
  if(kind==='restriction')return {...common,status:'category-action-recorded',effect:'profile-photo-restriction'};
  return {synthetic:true};
}
async function setup(page:Page){
  const expiry=()=>new Date(Date.now()+30*60_000).toISOString();
  await page.route('**/api/v1/**',r=>r.fulfill({status:404,body:''}));
  await page.route('**'+prefix+'**',r=>{
    const op=new URL(r.request().url()).pathname.slice(prefix.length);
    if(op==='browser/restore')return r.fulfill({json:{csrfToken:'a'.repeat(64),expiresAtUtc:expiry(),idleMinutes:30}});
    if(op==='login')return r.fulfill({json:{challenge:'d'.repeat(64),stepUpRequired:true}});
    if(op==='mfa/verify')return r.fulfill({json:{csrfToken:'c'.repeat(64),expiresAtUtc:expiry(),idleMinutes:30}});
    if(op==='sessions/rotate')return r.fulfill({json:{csrfToken:'b'.repeat(64),expiresAtUtc:expiry(),idleMinutes:30}});
    if(op==='sessions')return r.fulfill({json:{sessions:[]}});
    if(op==='profile/read')return r.fulfill({json:{displayName:'Synthetic',language:'es',timeZone:'UTC',hasPhoto:false}});
    return r.fulfill({status:403,body:'{}'});
  });
  await page.goto('/cuenta?vista=resumen');
  const snapshot=()=>page.evaluate(()=>{
    const el=document.querySelector('cs-identity-portal');if(!el)return null;
    const i=(window as unknown as DebugWindow).ng.getComponent(el).identity;
    return {state:i.state(),restoring:i.restoring(),context:i.delegationContext(),photo:i.photo(),
      restricted:i.photoRestrictionKnown(),ids:i.pendingMemberships().map(x=>x.id),loaded:i.pendingLoaded(),
      denied:i.pendingDenied(),cursor:i.pendingNextCursor()};
  });
  await expect.poll(async()=>{const s=await snapshot();return s?{state:s.state,restoring:s.restoring}:null;})
    .toEqual({state:'authenticated',restoring:false});
  const replace=(mode:Mode)=>page.evaluate(async mode=>{
    const i=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity;
    if(mode==='rotation')await i.rotateSession();
    if(mode==='logout')i.clear();
    if(mode==='new-login'){i.clear();await i.beginLogin('next@example.test','test-only');await i.verifyMfa('123456');}
  },mode);
  return {snapshot,replace};
}
for(const gate of gates)for(const mode of ['same','rotation','new-login','logout','failure'] as const){
  test('I22 privileged '+gate.name+' '+mode,async({page})=>{
    const f=await setup(page);const data=receipt(gate.kind);
    let seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
    await page.route('**'+prefix+gate.op,async r=>{
      const body=r.request().postDataJSON() as {i22Fixture?:boolean;requestId?:string};
      if(gate.kind==='transport'?!body.i22Fixture:body.requestId!==requestId)return r.fallback();
      expect(r.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));seen=true;await held;
      return mode==='failure'?r.fulfill({status:403,body:'{}'}):r.fulfill({json:data});
    });
    const pending=page.evaluate(async gate=>{
      const i=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity;
      const transport=i as unknown as Record<string,(...args:unknown[])=>Promise<unknown>>;
      try{return {ok:true,value:await transport[gate.name](...gate.args)}}catch{return {ok:false}}
    },gate);
    try{
      await expect.poll(()=>seen).toBe(true);await f.replace(mode);
      // A newer private photo may not be cleared by an obsolete restriction.
      if(mode!=='logout')await page.evaluate(()=>{
        const i=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity;
        i.photo.set('data:image/png;base64,c3ludGhldGlj');
      });
    }finally{release();}
    expect(await pending).toEqual(mode==='same'?{ok:true,value:data}:{ok:false});
    await expect.poll(async()=>{const s=await f.snapshot();return {state:s?.state,photo:s?.photo};}).toEqual({
      state:mode==='logout'?'anonymous':'authenticated',
      photo:mode==='logout'||(mode==='same'&&gate.kind==='restriction')?'':'data:image/png;base64,c3ludGhldGlj'});
  });
}
for(const action of ['read','denial','decision'] as const)for(const mode of ['same','rotation','new-login','logout'] as const){
  test('I22 membership '+action+' '+mode,async({page})=>{
    const f=await setup(page);let seen=false,reads=0,release!:()=>void;const held=new Promise<void>(r=>release=r);
    await page.route('**'+prefix+'memberships/pending',async r=>{
      reads++;
      if(action!=='decision'&&!seen){seen=true;await held;return action==='denial'?r.fulfill({status:403,body:'{}'}):
        r.fulfill({json:{requests:[row('old')],nextCursor:'old-cursor'}});}
      return r.fulfill({json:{requests:[row('updated')],nextCursor:null}});
    });
    await page.route('**'+prefix+'memberships/decide',async r=>{seen=true;await held;return r.fulfill({json:{accepted:true}});});
    const pending=page.evaluate(async action=>{
      const i=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity;
      try{if(action==='decision')await i.decideMembership('00000000-0000-4000-8000-000000000001','approve','Synthetic purpose','123456');
      else await i.loadPendingMemberships();return true;}catch{return false;}
    },action);
    let before=0;
    try{
      await expect.poll(()=>seen).toBe(true);await f.replace(mode);
      if(mode!=='logout')await page.evaluate(fresh=>{
        const i=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity;
        i.pendingMemberships.set([fresh]);i.pendingLoaded.set(true);i.pendingDenied.set(false);i.pendingNextCursor.set('current-cursor');
      },row('current'));
      before=reads;
    }finally{release();}
    expect(await pending).toBe(action!=='denial');
    const ids=mode==='logout'?[]:mode!=='same'?['current']:action==='denial'?[]:action==='decision'?['updated']:['old'];
    await expect.poll(async()=>{const s=await f.snapshot();return {ids:s?.ids,loaded:s?.loaded,denied:s?.denied,cursor:s?.cursor};}).toEqual({
      ids,loaded:mode!=='logout'&&!(mode==='same'&&action==='denial'),denied:mode==='same'&&action==='denial',
      cursor:mode==='logout'?null:mode!=='same'?'current-cursor':action==='read'?'old-cursor':null});
    expect(reads).toBe(before+(action==='decision'&&mode==='same'?1:0));
  });
}
for(const restricted of [false,true])test('I22 rotation resets private context, retains own restriction '+restricted,async({page})=>{
  const f=await setup(page);const old=await f.snapshot();
  await page.evaluate(({restricted,fresh})=>{
    const i=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-identity-portal')!).identity;
    i.pendingMemberships.set([fresh]);i.pendingNextCursor.set('next');i.pendingLoaded.set(true);i.pendingDenied.set(true);
    if(restricted)i.rememberOwnPhotoRestriction(i.delegationContext());
  },{restricted,fresh:row('old')});
  await f.replace('rotation');
  await expect.poll(async()=>{const s=await f.snapshot();return {context:s?.context,ids:s?.ids,cursor:s?.cursor,loaded:s?.loaded,denied:s?.denied,restricted:s?.restricted};})
    .toEqual({context:old!.context+1,ids:[],cursor:null,loaded:false,denied:false,restricted});
});
