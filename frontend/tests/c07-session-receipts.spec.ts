/** Real Angular tenant/operator services; synthetic session receipts only. */
import { test, expect } from '@playwright/test';

type Realm = 'tenant'|'platform';
type Operation = 'restore'|'mfa'|'rotate';
type Receipt = 'valid'|'csrf'|'expired'|'idle';
type Service = {
  state():string; restoring():boolean; idleMinutes():number; clear():void;
  beginLogin(mailbox:string,password:string):Promise<void>;
  verifyMfa(code:string):Promise<void>;
  login(mailbox:string,password:string):Promise<void>;
  mfa(code:string):Promise<void>;
  rotateSession():Promise<void>;
  csrfValue?:string|null; csrf?:string;
};
type DebugWindow=Window&{ng:{getComponent(el:Element):{identity:Service;platform:Service}}};
for(const realm of ['tenant','platform'] as const)
for(const operation of ['restore','mfa','rotate'] as const)
for(const receipt of ['valid','csrf','expired','idle'] as const){
  test('I19 session receipt '+realm+' '+operation+' '+receipt,async({page})=>{
    const prefix=realm==='tenant'?'/api/v1/identity/':'/api/v1/platform-identity/';
    const restore=realm==='tenant'?'browser/restore':'restore';
    const mfa=realm==='tenant'?'mfa/verify':'mfa';
    const target=operation==='restore'?restore:operation==='mfa'?mfa:'sessions/rotate';
    const data=(valid:boolean)=>({
      csrfToken:!valid&&receipt==='csrf'?'invalid':'a'.repeat(64),
      expiresAtUtc:new Date(Date.now()+(!valid&&receipt==='expired'?-10000:300000)).toISOString(),
      idleMinutes:!valid&&receipt==='idle'?121:5
    });
    await page.route('**/api/v1/**',route=>route.fulfill({status:404,body:''}));
    await page.route('**'+prefix+'**',async route=>{
      const op=new URL(route.request().url()).pathname.slice(prefix.length);
      if(op===restore||op===mfa||op==='sessions/rotate')
        return route.fulfill({json:data(op!==target||receipt==='valid')});
      if(op==='login')return route.fulfill({json:{challenge:'d'.repeat(64),stepUpRequired:true}});
      if(op==='sessions')return route.fulfill({json:{sessions:[]}});
      if(op==='profile/read')return route.fulfill({json:{displayName:'Synthetic',language:'es',timeZone:'UTC',hasPhoto:false}});
      return route.fulfill({json:{accepted:true}});
    });
    await page.goto(realm==='tenant'?'/cuenta?vista=resumen':'/cuenta?vista=operadores');
    const snapshot=()=>page.evaluate(realm=>{
      const element=document.querySelector(realm==='tenant'?'cs-identity-portal':'cs-platform-identity-panel');
      if(!element)return null;
      const component=(window as unknown as DebugWindow).ng.getComponent(element);
      const service=realm==='tenant'?component.identity:component.platform;
      return {state:service.state(),restoring:service.restoring(),idle:service.idleMinutes(),hasCsrf:!!(realm==='tenant'?service.csrfValue:service.csrf)};
    },realm);
    const accepted={state:'authenticated',restoring:false,idle:5,hasCsrf:true};
    const rejected={state:'anonymous',restoring:false,idle:30,hasCsrf:false};
    await expect.poll(snapshot).toEqual(operation==='restore'&&receipt!=='valid'?rejected:accepted);
    if(operation==='restore')return;
    const result=await page.evaluate(async({realm,operation})=>{
      const component=(window as unknown as DebugWindow).ng.getComponent(document.querySelector(realm==='tenant'?'cs-identity-portal':'cs-platform-identity-panel')!);
      const service=realm==='tenant'?component.identity:component.platform;
      try{
        if(operation==='rotate')await service.rotateSession();
        else {
          service.clear();
          if(realm==='tenant'){await service.beginLogin('synthetic@example.test','test-only');await service.verifyMfa('123456');}
          else{await service.login('synthetic@example.test','test-only');await service.mfa('123456');}
        }
        return true;
      }catch{return false;}
    },{realm,operation});
    expect(result).toBe(receipt==='valid');
    await expect.poll(snapshot).toEqual(receipt==='valid'?accepted:rejected);
  });
}
