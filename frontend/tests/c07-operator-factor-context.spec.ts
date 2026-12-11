/** Actual Angular operator service and QR generator; synthetic HTTP only. */
import { test, expect, type Page } from '@playwright/test';
type Kind='factor'|'recovery';
type Mode='same'|'rotation'|'logout'|'new-login'|'discard';
type Service={
  state():string; restoring():boolean; csrf:string; factorChallenge:string;
  factorSecret():string; factorQr():string; operatorRecoverySeed():string; operatorRecoveryQr():string;
  recoveryReference():string; recoveryCodes():readonly string[];
  replaceFactor(password:string,code:string):Promise<void>; confirmFactor(code:string):Promise<void>;
  completeRecovery(caseId:string,a:string,b:string,password:string):Promise<void>; confirmRecovery(code:string):Promise<void>;
  requestRecovery(mailbox:string):Promise<boolean>; discardFactorSetup():void; discardRecoverySetup():void;
  clear():void; login(mailbox:string,password:string):Promise<void>; mfa(code:string):Promise<void>; rotateSession():Promise<void>;
};
type DebugWindow=Window&{ng:{getComponent(el:Element):{platform:Service}}};
const prefix='/api/v1/platform-identity/';
const ops={factor:{setup:'factor/replace',confirm:'factor/confirm'},recovery:{setup:'operator-recovery/complete',confirm:'operator-recovery/enroll'}};
const SEED='JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP';
const NEXT='A'.repeat(32);
const receipt=(secret:string)=>({challenge:'synthetic-'+secret.slice(0,4),secret,
  uri:'otpauth://totp/CRECISOL%3Acuenta-01234567?secret='+secret+'&issuer=CRECISOL&algorithm=SHA1&digits=6&period=30'});
const backup={recoveryCodes:['synthetic-backup-not-real']};
async function setup(page:Page,anonymous=false){
  let seq=0;
  const session=(csrf:string)=>({csrfToken:csrf.repeat(64),expiresAtUtc:new Date(Date.now()+30*60_000).toISOString(),idleMinutes:30});
  await page.route('**/api/v1/**',r=>r.fulfill({status:404,body:''}));
  await page.route('**'+prefix+'**',r=>{
    const op=new URL(r.request().url()).pathname.slice(prefix.length);
    if(op==='restore')return anonymous?r.fulfill({status:401,body:''}):r.fulfill({json:session('a')});
    if(op==='login')return r.fulfill({json:{challenge:'d'.repeat(64)}});
    if(op==='mfa')return r.fulfill({json:session('c')});
    if(op==='sessions/rotate')return r.fulfill({json:session('b')});
    if(op==='sessions')return r.fulfill({json:{sessions:[]}});
    if(op==='profile/read')return r.fulfill({json:{displayName:'Synthetic',language:'es',timeZone:'UTC',hasPhoto:false}});
    if(op==='factor/replace'||op==='operator-recovery/complete')return r.fulfill({json:receipt(++seq===1?SEED:NEXT)});
    if(op==='factor/confirm'||op==='operator-recovery/enroll')return r.fulfill({json:backup});
    if(op==='operator-recovery/request')return r.fulfill({json:{reference:'synthetic-reference'}});
    return r.fulfill({json:{accepted:true}});
  });
  await page.goto('/cuenta?vista=operadores');
  const snapshot=()=>page.evaluate(()=>{
    const el=document.querySelector('cs-platform-identity-panel');if(!el)return null;
    const s=(window as unknown as DebugWindow).ng.getComponent(el).platform;
    return {state:s.state(),restoring:s.restoring(),factor:s.factorSecret(),factorQr:s.factorQr().startsWith('data:image/png;base64,'),
      recovery:s.operatorRecoverySeed(),recoveryQr:s.operatorRecoveryQr().startsWith('data:image/png;base64,'),
      ref:s.recoveryReference(),codes:[...s.recoveryCodes()]};
  });
  await expect.poll(async()=>{const s=await snapshot();return s?{state:s.state,restoring:s.restoring}:null;})
    .toEqual({state:anonymous?'anonymous':'authenticated',restoring:false});
  const invoke=(kind:Kind,confirm=false)=>page.evaluate(async({kind,confirm})=>{
    const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-platform-identity-panel')!).platform;
    try{
      if(kind==='factor'){if(confirm)await s.confirmFactor('123456');else await s.replaceFactor('test-only','123456');}
      else {if(confirm)await s.confirmRecovery('123456');else await s.completeRecovery('synthetic-case','synthetic-a','synthetic-b','test-only');}
      return true;
    }catch{return false;}
  },{kind,confirm});
  const replace=(kind:Kind,mode:Mode)=>page.evaluate(async({kind,mode})=>{
    const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-platform-identity-panel')!).platform;
    if(mode==='rotation')await s.rotateSession();
    if(mode==='logout')s.clear();
    if(mode==='new-login'){s.clear();await s.login('next@example.test','test-only');await s.mfa('123456');}
    if(mode==='discard'){if(kind==='factor')s.discardFactorSetup();else s.discardRecoverySetup();}
  },{kind,mode});
  const request=(name:string)=>page.evaluate(async name=>{
    const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-platform-identity-panel')!).platform;
    return s.requestRecovery(name+'@example.test');
  },name);
  return {snapshot,invoke,replace,request};
}
function selected(s:Awaited<ReturnType<Awaited<ReturnType<typeof setup>>['snapshot']>>,kind:Kind){
  return kind==='factor'?[s?.factor,s?.factorQr]:[s?.recovery,s?.recoveryQr];
}
for(const kind of ['factor','recovery'] as const){
  for(const action of ['setup','confirm'] as const)for(const mode of ['same','rotation','logout','new-login','discard'] as const){
    test('I24 operator '+kind+' '+action+' '+mode,async({page})=>{
      const f=await setup(page);
      if(action==='confirm'){expect(await f.invoke(kind)).toBe(true);await expect.poll(async()=>selected(await f.snapshot(),kind)).toEqual([SEED,true]);}
      let seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
      await page.route('**'+prefix+ops[kind][action],async r=>{
        expect(r.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
        seen=true;await held;return r.fulfill({json:action==='setup'?receipt(SEED):backup});
      });
      const pending=f.invoke(kind,action==='confirm');
      try{await expect.poll(()=>seen).toBe(true);await f.replace(kind,mode);}
      finally{release();}
      expect(await pending).toBe(true);
      await expect.poll(async()=>selected(await f.snapshot(),kind)).toEqual(action==='setup'&&mode==='same'?[SEED,true]:['',false]);
      const expectedState=mode==='logout'||(mode==='same'&&action==='confirm')?'anonymous':'authenticated';
      await expect.poll(async()=>{const s=await f.snapshot();return {state:s?.state,codes:s?.codes};})
        .toEqual({state:expectedState,codes:action==='confirm'&&mode==='same'?backup.recoveryCodes:[]});
    });
  }
  test('I24 '+kind+' new setup owns its timer',async({page})=>{
    await page.clock.install();const f=await setup(page);
    expect(await f.invoke(kind)).toBe(true);await expect.poll(async()=>selected(await f.snapshot(),kind)).toEqual([SEED,true]);
    await page.clock.fastForward(5*60_000-10_000);
    expect(await f.invoke(kind)).toBe(true);await expect.poll(async()=>selected(await f.snapshot(),kind)).toEqual([NEXT,true]);
    await page.clock.fastForward(15_000);expect(selected(await f.snapshot(),kind)).toEqual([NEXT,true]);
    await page.clock.fastForward(5*60_000);await expect.poll(async()=>selected(await f.snapshot(),kind)).toEqual(['',false]);
  });
}
for(const mode of ['same','rotation','logout','new-login','discard'] as const)for(const fail of [false,true])test('I25 recovery reference '+mode+' '+fail,async({page})=>{
  const f=await setup(page);let seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
  await page.route('**'+prefix+'operator-recovery/request',async r=>{
    seen=true;await held;return fail?r.fulfill({status:403,json:{}}):r.fulfill({json:{reference:'old'}});
  });
  const pending=f.request('old').catch(()=>'denied' as const);
  try{await expect.poll(()=>seen).toBe(true);await f.replace('recovery',mode);}finally{release();}
  expect(await pending).toBe(mode==='same'?(fail?'denied':true):false);
  await expect.poll(async()=>(await f.snapshot())?.ref).toBe(mode==='same'&&!fail?'old':'');
});
test('I24 later recovery request owns reference',async({page})=>{
  const f=await setup(page);let seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
  await page.route('**'+prefix+'operator-recovery/request',async r=>{
    const body=r.request().postDataJSON() as {mailbox:string};
    if(body.mailbox==='old@example.test'){seen=true;await held;return r.fulfill({json:{reference:'old'}});}
    return r.fulfill({json:{reference:'new'}});
  });
  const pending=f.request('old');
  try{await expect.poll(()=>seen).toBe(true);await f.request('new');}finally{release();}
  await pending;await expect.poll(async()=>(await f.snapshot())?.ref).toBe('new');
});
for(const mode of ['anonymous','missing-csrf'] as const)test('I24 factor denied before HTTP '+mode,async({page})=>{
  const f=await setup(page,mode==='anonymous');let calls=0;
  await page.route('**'+prefix+'factor/**',r=>{calls++;return r.fulfill({json:{accepted:true}});});
  await page.evaluate(mode=>{
    const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-platform-identity-panel')!).platform;
    if(mode==='missing-csrf')s.csrf='';s.factorChallenge='synthetic';
  },mode);
  expect(await f.invoke('factor')).toBe(false);expect(await f.invoke('factor',true)).toBe(false);expect(calls).toBe(0);
});
test('I24 anonymous recovery remains available without granting a session',async({page})=>{
  const f=await setup(page,true);
  expect(await f.invoke('recovery')).toBe(true);
  await expect.poll(async()=>selected(await f.snapshot(),'recovery')).toEqual([SEED,true]);
  expect(await f.invoke('recovery',true)).toBe(true);
  await expect.poll(async()=>{const s=await f.snapshot();return {state:s?.state,codes:s?.codes};})
    .toEqual({state:'anonymous',codes:backup.recoveryCodes});
});

test('I25 starting recovery discards earlier QR and ignores its late result',async({page})=>{
  const f=await setup(page,true);let seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
  await page.route('**'+prefix+'operator-recovery/complete',async r=>{seen=true;await held;return r.fulfill({json:receipt(SEED)});});
  const pending=f.invoke('recovery');
  try{
    await expect.poll(()=>seen).toBe(true);expect(await f.request('new')).toBe(true);
  }finally{release();}
  expect(await pending).toBe(true);
  await expect.poll(async()=>selected(await f.snapshot(),'recovery')).toEqual(['',false]);
  await expect.poll(async()=>(await f.snapshot())?.ref).toBe('synthetic-reference');
});
test('I25 starting proof discards earlier pending reference',async({page})=>{
  const f=await setup(page,true);let seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
  await page.route('**'+prefix+'operator-recovery/request',async r=>{seen=true;await held;return r.fulfill({json:{reference:'old'}});});
  const pending=f.request('old');
  try{await expect.poll(()=>seen).toBe(true);expect(await f.invoke('recovery')).toBe(true);}
  finally{release();}
  expect(await pending).toBe(false);
  await expect.poll(async()=>selected(await f.snapshot(),'recovery')).toEqual([SEED,true]);
  await expect.poll(async()=>(await f.snapshot())?.ref).toBe('');
});
test('I25 loaded recovery reference is cleared by dismissal',async({page})=>{
  const f=await setup(page,true);expect(await f.request('old')).toBe(true);
  await expect.poll(async()=>(await f.snapshot())?.ref).toBe('synthetic-reference');
  await f.replace('recovery','discard');await expect.poll(async()=>(await f.snapshot())?.ref).toBe('');
});
for(const mode of ['accepted','dismissed-success','dismissed-error'] as const)test('I25 wizard feedback '+mode,async({page})=>{
  const f=await setup(page,true);let seen=false,release!:()=>void;const held=new Promise<void>(r=>release=r);
  await page.route('**'+prefix+'operator-recovery/request',async r=>{
    seen=true;await held;return mode==='dismissed-error'?r.fulfill({status:403,json:{}}):r.fulfill({json:{reference:'synthetic-reference'}});
  });
  await page.getByRole('button',{name:'Recuperar acceso de operador de plataforma',exact:true}).click();
  await page.locator('#operator-recovery-mail').fill('synthetic@example.test');
  await page.locator('input[name="unavailable"]').check();
  await page.getByRole('button',{name:'Solicitar recuperación de operador',exact:true}).click();
  try{
    await expect.poll(()=>seen).toBe(true);
    if(mode!=='accepted'){
      // Model programmatic teardown, not a permitted user click while busy.
      await page.evaluate(()=>{
        const dialog=document.querySelector('#operator-recovery-mail')?.closest('dialog');
        if(!dialog||!dialog.open)throw Error('recovery dialog missing');
        dialog.close();
      });
      await expect(page.locator('dialog[open]')).toHaveCount(0);
    }
  }finally{release();}
  const wizard=()=>page.evaluate(()=>{
    const panel=(window as unknown as {ng:{getComponent(e:Element):{busy():boolean;recoveryStep():number;message():string;error():string}}}).ng.getComponent(document.querySelector('cs-platform-identity-panel')!);
    return {busy:panel.busy(),step:panel.recoveryStep(),message:panel.message(),error:panel.error()};
  });
  await expect.poll(async()=>(await wizard()).busy).toBe(false);
  if(mode==='accepted'){
    expect((await wizard()).step).toBe(2);
    await expect(page.getByLabel('Referencia de recuperación de operador')).toHaveText('synthetic-reference');
  }else{
    expect(await wizard()).toEqual({busy:false,step:1,message:'',error:''});
    await expect.poll(async()=>(await f.snapshot())?.ref).toBe('');
  }
});

/** I34: one shared confirmation owner for operator factor replacement and account recovery. */
for(const kind of ['factor','recovery'] as const){
  const other:Kind=kind==='factor'?'recovery':'factor';
  for(const failure of [false,true]){
    test('I34 '+kind+' rejects duplicate and competing confirmation '+failure,async({page})=>{
      const f=await setup(page);
      expect(await f.invoke(kind)).toBe(true);expect(await f.invoke(other)).toBe(true);
      let calls=0,competing=0,release!:()=>void;const held=new Promise<void>(r=>release=r);
      await page.route('**'+prefix+ops[kind].confirm,async r=>{
        if(++calls===1){await held;if(failure)return r.fulfill({status:403,json:{}});}
        return r.fulfill({json:backup});
      });
      await page.route('**'+prefix+ops[other].confirm,r=>{competing++;return r.fulfill({status:403,json:{}});});
      const pending=f.invoke(kind,true);
      try{
        await expect.poll(()=>calls).toBe(1);
        expect(await f.invoke(kind,true)).toBe(false);
        expect(await f.invoke(other,true)).toBe(false);
        expect(calls).toBe(1);expect(competing).toBe(0);
      }finally{release();}
      expect(await pending).toBe(!failure);
      if(failure){
        await expect.poll(async()=>(await f.snapshot())?.codes).toEqual([]);
        expect(await f.invoke(kind,true)).toBe(true);expect(calls).toBe(2);
      }
      await expect.poll(async()=>{const s=await f.snapshot();return {state:s?.state,codes:s?.codes};})
        .toEqual({state:'anonymous',codes:backup.recoveryCodes});
    });
  }
  for(const mode of ['discard','rotation','new-login'] as const)for(const failure of [false,true]){
    test('I34 '+kind+' old confirmation ownership '+mode+' '+failure,async({page})=>{
      const f=await setup(page);expect(await f.invoke(kind)).toBe(true);
      let calls=0,releaseOld!:()=>void,releaseNew!:()=>void;
      const oldWait=new Promise<void>(r=>releaseOld=r),newWait=new Promise<void>(r=>releaseNew=r);
      await page.route('**'+prefix+ops[kind].confirm,async r=>{
        const n=++calls;
        if(n===1){await oldWait;return failure?r.fulfill({status:403,json:{}}):r.fulfill({json:{recoveryCodes:['obsolete-synthetic']}});}
        if(n===2){await newWait;return r.fulfill({json:backup});}
        return r.fulfill({status:403,json:{}});
      });
      const old=f.invoke(kind,true);let fresh:Promise<boolean>|undefined;
      try{
        await expect.poll(()=>calls).toBe(1);
        await f.replace(kind,mode);expect(await f.invoke(kind)).toBe(true);
        await expect.poll(async()=>selected(await f.snapshot(),kind)).toEqual([NEXT,true]);
        if(mode==='discard'){
          // Cancellation revokes display authority, not the in-flight HTTP.
          expect(await f.invoke(kind,true)).toBe(false);expect(calls).toBe(1);
          releaseOld();expect(await old).toBe(!failure);
          await expect.poll(async()=>(await f.snapshot())?.codes).toEqual([]);
          await expect.poll(async()=>selected(await f.snapshot(),kind)).toEqual([NEXT,true]);
          fresh=f.invoke(kind,true);await expect.poll(()=>calls).toBe(2);
        }else{
          fresh=f.invoke(kind,true);await expect.poll(()=>calls).toBe(2);
          releaseOld();expect(await old).toBe(!failure);
          await expect.poll(async()=>{const s=await f.snapshot();return {state:s?.state,codes:s?.codes};}).toEqual({state:'authenticated',codes:[]});
          expect(await f.invoke(kind,true)).toBe(false);expect(calls).toBe(2);
        }
        releaseNew();expect(await fresh).toBe(true);
      }finally{releaseOld();releaseNew();await Promise.allSettled(fresh?[old,fresh]:[old]);}
      await expect.poll(async()=>{const s=await f.snapshot();return {state:s?.state,codes:s?.codes};})
        .toEqual({state:'anonymous',codes:backup.recoveryCodes});
    });
  }
}
test('I34 anonymous recovery denial releases confirmation owner',async({page})=>{
  const f=await setup(page,true);expect(await f.invoke('recovery')).toBe(true);
  let calls=0;
  await page.route('**'+prefix+ops.recovery.confirm,r=>++calls===1?r.fulfill({status:403,json:{}}):r.fulfill({json:backup}));
  expect(await f.invoke('recovery',true)).toBe(false);
  await expect.poll(async()=>(await f.snapshot())?.codes).toEqual([]);
  expect(await f.invoke('recovery',true)).toBe(true);expect(calls).toBe(2);
  await expect.poll(async()=>{const s=await f.snapshot();return {state:s?.state,codes:s?.codes};})
    .toEqual({state:'anonymous',codes:backup.recoveryCodes});
});
test('I34 recovery confirmation cannot start during logout',async({page})=>{
  const f=await setup(page);let closing=false,calls=0,release!:()=>void;
  const held=new Promise<void>(r=>release=r);
  await page.route('**'+prefix+'logout',async r=>{closing=true;await held;return r.fulfill({json:{}});});
  await page.route('**'+prefix+ops.recovery.confirm,r=>{calls++;return r.fulfill({json:backup});});
  const pending=page.evaluate(async()=>{
    const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-platform-identity-panel')!).platform as Service&{logout():Promise<void>};
    await s.logout();
  });
  try{
    await expect.poll(()=>closing).toBe(true);
    // White-box setup only: prove the final confirmation guard independently
    // of the disabled UI, without issuing a recovery preparation HTTP.
    await page.evaluate(()=>{
      const s=(window as unknown as DebugWindow).ng.getComponent(document.querySelector('cs-platform-identity-panel')!).platform as Service&{recoveryCase:string;recoveryChallenge:string};
      s.recoveryCase='synthetic-case';s.recoveryChallenge='synthetic-challenge';
    });
    expect(await f.invoke('recovery',true)).toBe(false);expect(calls).toBe(0);
  }finally{release();await pending;}
  await f.replace('recovery','discard');
  expect(await f.invoke('recovery')).toBe(true);
  expect(await f.invoke('recovery',true)).toBe(true);expect(calls).toBe(1);
});
