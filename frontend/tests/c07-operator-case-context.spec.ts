/** Angular operator case methods; all responses and identifiers are synthetic. */
import { test, expect, type Page } from '@playwright/test';
type Action='lookup'|'find'|'review'|'share';
type Mode='same'|'rotation'|'logout'|'new-login'|'failure';
type Service={
  state():string; restoring():boolean; clear():void;
  case():{caseId:string}|null; caseLoaded():boolean; locatedCase():string; handoffShare():string;
  lookup(id:string):Promise<void>; findCase(mailbox:string,realm:string,reason:string,code:string):Promise<void>;
  review(id:string,decision:string,hash:string,reason:string,code:string):Promise<void>;
  releaseShare(id:string,code:string):Promise<void>;
  login(mailbox:string,password:string):Promise<void>; mfa(code:string):Promise<void>; rotateSession():Promise<void>;
};
type DebugWindow=Window&{ng:{getComponent(el:Element):{platform:Service}}};
const prefix='/api/v1/platform-identity/';
const ops:Record<Action,string>={lookup:'case',find:'cases/find',review:'review',share:'release-share'};
const actions:Action[]=['lookup','find','review','share'];
const empty={state:'authenticated',restoring:false,caseId:'',loaded:false,located:'',share:''};
const expected=(action:Action,id:string)=>({...empty,caseId:action==='lookup'||action==='review'?id:'',
  loaded:action==='lookup'||action==='review',located:action==='find'?id:'',share:action==='share'?'share-'+id:''});
async function setup(page:Page,target:Action,mode:Mode='same'){
  let armed=false,seen=false,release!:()=>void;
  const held=new Promise<void>(resolve=>release=resolve);
  const calls:{op:string;csrf:string;id:string}[]=[];
  const expiry=()=>new Date(Date.now()+120*60_000).toISOString();
  await page.route('**/api/v1/**',r=>r.fulfill({status:404,body:''}));
  await page.route('**'+prefix+'**',async r=>{
    const op=new URL(r.request().url()).pathname.slice(prefix.length);
    const csrf=r.request().headers()['x-crecisol-csrf']??'';
    if(op==='restore')return r.fulfill({json:{csrfToken:'a'.repeat(64),expiresAtUtc:expiry(),idleMinutes:120}});
    if(op==='login')return r.fulfill({json:{challenge:'d'.repeat(64)}});
    if(op==='mfa')return r.fulfill({json:{csrfToken:'c'.repeat(64),expiresAtUtc:expiry(),idleMinutes:120}});
    if(op==='sessions/rotate')return r.fulfill({json:{csrfToken:'b'.repeat(64),expiresAtUtc:expiry(),idleMinutes:120}});
    if(op==='sessions')return r.fulfill({json:{sessions:[]}});
    if(op==='profile/read')return r.fulfill({json:{displayName:'Synthetic',language:'es',timeZone:'UTC',hasPhoto:false}});
    if(Object.values(ops).includes(op)){
      const body=r.request().postDataJSON() as {caseId?:string;mailbox?:string};
      const id=body.caseId??body.mailbox?.split('@')[0]??'';
      calls.push({op,csrf,id});
      if(armed&&!seen&&op===ops[target]){seen=true;await held;if(mode==='failure')return r.fulfill({status:403,body:'{}'});}
      const data=op==='case'?{caseId:id,readyAtUtc:null,blocked:false,consumed:false}:
        op==='cases/find'?{caseId:id}:op==='release-share'?{share:'share-'+id}:{accepted:true};
      return r.fulfill({json:data});
    }
    return r.fulfill({json:{accepted:true}});
  });
  await page.goto('/cuenta?vista=operadores');
  const snapshot=()=>page.evaluate(()=>{
    const el=document.querySelector('cs-platform-identity-panel');
    if(!el)return null;
    const i=(window as unknown as DebugWindow).ng.getComponent(el).platform;
    return {state:i.state(),restoring:i.restoring(),caseId:i.case()?.caseId??'',loaded:i.caseLoaded(),located:i.locatedCase(),share:i.handoffShare()};
  });
  await expect.poll(snapshot).toEqual(empty);
  const invoke=(action:Action,id:string)=>page.evaluate(async({action,id})=>{
    const i=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-platform-identity-panel')!).platform;
    try{
      if(action==='lookup')await i.lookup(id);
      if(action==='find')await i.findCase(id+'@example.test','TENANT_IDENTITY','Synthetic purpose','123456');
      if(action==='review')await i.review(id,'approve','a'.repeat(64),'Synthetic purpose','123456');
      if(action==='share')await i.releaseShare(id,'123456');
      return true;
    }catch{return false;}
  },{action,id});
  const replace=(mode:Mode)=>page.evaluate(async mode=>{
    const i=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-platform-identity-panel')!).platform;
    if(mode==='rotation')await i.rotateSession();
    if(mode==='logout')i.clear();
    if(mode==='new-login'){i.clear();await i.login('next@example.test','test-only');await i.mfa('123456');}
  },mode);
  return {snapshot,invoke,replace,calls,arm:()=>{armed=true;},seen:()=>seen,release};
}
for(const action of actions){
  for(const mode of ['same','rotation','logout','new-login','failure'] as const){
    test('I21 operator case '+action+' '+mode,async({page})=>{
      const f=await setup(page,action,mode);f.arm();
      const task=f.invoke(action,'old');
      try{await expect.poll(f.seen).toBe(true);await f.replace(mode);}
      finally{f.release();}
      expect(await task).toBe(mode!=='failure');
      expect(f.calls[0]).toEqual({op:ops[action],csrf:'a'.repeat(64),id:'old'});
      expect(f.calls.length).toBe(action==='review'&&mode==='same'?2:1);
      if(action==='review'&&mode==='same')expect(f.calls[1]).toEqual({op:'case',csrf:'a'.repeat(64),id:'old'});
      await expect.poll(f.snapshot).toEqual(mode==='same'?expected(action,'old'):{...empty,state:mode==='logout'?'anonymous':'authenticated'});
    });
  }
  for(const next of actions){
    test('I21 operator superseded '+action+' by '+next,async({page})=>{
      const f=await setup(page,action);f.arm();
      const task=f.invoke(action,'old');let count=0;
      try{
        await expect.poll(f.seen).toBe(true);
        expect(await f.invoke(next,'new')).toBe(true);
        await expect.poll(f.snapshot).toEqual(expected(next,'new'));
        count=f.calls.length;
      }finally{f.release();}
      expect(await task).toBe(true);
      expect(f.calls.length).toBe(count);
      await expect.poll(f.snapshot).toEqual(expected(next,'new'));
    });
  }
  test('I21 operator anonymous '+action+' sends no request',async({page})=>{
    const f=await setup(page,action);await f.replace('logout');
    expect(await f.invoke(action,'denied')).toBe(false);
    expect(f.calls).toEqual([]);
    await expect.poll(f.snapshot).toEqual({...empty,state:'anonymous'});
  });
}
test('I21 share timer cannot erase a newer share',async({page})=>{
  await page.clock.install();
  const f=await setup(page,'share');
  expect(await f.invoke('share','first')).toBe(true);
  await page.clock.fastForward(30*60_000-10_000);
  expect(await f.invoke('share','second')).toBe(true);
  await page.clock.fastForward(15_000);
  expect(await f.snapshot()).toEqual(expected('share','second'));
  await page.clock.fastForward(30*60_000);
  await expect.poll(f.snapshot).toEqual(empty);
});
test('I21 rotation clears the previously displayed case and share',async({page})=>{
  const f=await setup(page,'lookup');
  expect(await f.invoke('lookup','first')).toBe(true);
  await expect.poll(f.snapshot).toEqual(expected('lookup','first'));
  await f.replace('rotation');
  await expect.poll(f.snapshot).toEqual(empty);
  expect(await f.invoke('share','second')).toBe(true);
  await expect.poll(f.snapshot).toEqual(expected('share','second'));
  await f.replace('rotation');
  await expect.poll(f.snapshot).toEqual(empty);
});
