/** Browser lifecycle tests of the actual, compiled shared product component.
 * Synthetic clocks exercise long intervals without sleeping; the native timer
 * test uses unmodified Chromium clocks. No authentication authority is mocked. */
import { test, expect } from '@playwright/test';
import { readFileSync } from 'node:fs';
import ts from 'typescript';

const source = readFileSync(new URL('../src/app/identity/browser-session-window.ts', import.meta.url), 'utf8');
const compiled = ts.transpileModule(source, {
  compilerOptions: { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.CommonJS, strict: true }
}).outputText;
const script = '(()=>{const exports={};\n'+compiled+'\nObject.defineProperty(window,"TestSessionWindow",{value:exports.BrowserSessionWindow});})();';
type SessionWindow = { establish(expiry:string,idle:number):void; clear():void };
type TestWindow = Window & { TestSessionWindow: new(expired:()=>void)=>SessionWindow };
type EventName = 'focus'|'pageshow'|'visibilitychange';

for (const [event, wallDelta, monoDelta] of [
  ['focus', 60001, 60001], ['pageshow', 61000, 0],
  ['visibilitychange', -30000, 60001], ['focus', 60001, 1]
] as const) {
  test('I19 local deadline recheck '+event+' '+wallDelta+' '+monoDelta,async({page})=>{
    await page.addScriptTag({content:script});
    const result=await page.evaluate(({event,wallDelta,monoDelta})=>{
      const WindowClass=(window as unknown as TestWindow).TestSessionWindow;
      let wall=Date.now(), mono=performance.now(), expired=0;
      Date.now=()=>wall;
      Object.defineProperty(performance,'now',{configurable:true,value:()=>mono});
      const session=new WindowClass(()=>expired++);
      session.establish(new Date(wall+60000).toISOString(),5);
      wall+=wallDelta;mono+=monoDelta;
      const dispatch=(name:EventName)=>name==='visibilitychange'
        ? document.dispatchEvent(new Event(name)) : window.dispatchEvent(new Event(name));
      dispatch(event);dispatch(event);
      return expired;
    },{event,wallDelta,monoDelta});
    expect(result).toBe(1);
  });
}

test('I19 native deadline timer fires once',async({page})=>{
  await page.addScriptTag({content:script});
  await page.evaluate(()=>{
    const w=window as unknown as TestWindow & { deadlineCallbacks:number };
    w.deadlineCallbacks=0;
    const session=new w.TestSessionWindow(()=>w.deadlineCallbacks++);
    session.establish(new Date(Date.now()+200).toISOString(),5);
  });
  await expect.poll(()=>page.evaluate(()=>(window as unknown as {deadlineCallbacks:number}).deadlineCallbacks)).toBe(1);
  await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
  expect(await page.evaluate(()=>(window as unknown as {deadlineCallbacks:number}).deadlineCallbacks)).toBe(1);
});

test('I19 renewal and clear invalidate callbacks from an earlier timer',async({page})=>{
  await page.addScriptTag({content:script});
  const result=await page.evaluate(()=>{
    const WindowClass=(window as unknown as TestWindow).TestSessionWindow;
    let wall=Date.now(),mono=performance.now(),expired=0;
    Date.now=()=>wall;
    Object.defineProperty(performance,'now',{configurable:true,value:()=>mono});
    const callbacks:(()=>void)[]=[];
    window.setTimeout=((fn:()=>void)=>{callbacks.push(fn);return callbacks.length;}) as typeof window.setTimeout;
    window.clearTimeout=()=>{};
    const session=new WindowClass(()=>expired++);
    const receipt=(ms:number)=>new Date(wall+ms).toISOString();
    session.establish(receipt(60000),5);
    const old=callbacks[0];
    wall+=30000;mono+=30000;
    session.establish(receipt(90000),5);
    wall+=30001;mono+=30001;
    old();
    const afterOld=expired;
    window.dispatchEvent(new Event('focus'));
    const afterFocus=expired;
    const current=callbacks.at(-1)!;
    session.clear();
    wall+=100000;mono+=100000;
    current();
    document.dispatchEvent(new Event('visibilitychange'));
    return [afterOld,afterFocus,expired];
  });
  expect(result).toEqual([0,0,0]);
});

test('I19 invalid receipt preserves previously accepted deadline',async({page})=>{
  await page.addScriptTag({content:script});
  const result=await page.evaluate(()=>{
    const WindowClass=(window as unknown as TestWindow).TestSessionWindow;
    let wall=Date.now(),mono=performance.now(),expired=0,denied=0;
    Date.now=()=>wall;
    Object.defineProperty(performance,'now',{configurable:true,value:()=>mono});
    const session=new WindowClass(()=>expired++);
    const receipt=(ms:number)=>new Date(wall+ms).toISOString();
    session.establish(receipt(60000),5);
    for(const [expiry,idle] of [
      ['invalid',5],[receipt(-1),5],[receipt(0),5],[receipt(10000),4],
      [receipt(10000),121],[receipt(10000),5.5],[receipt(391000),5]
    ] as const) {
      try { session.establish(expiry,idle); } catch { denied++; }
    }
    wall+=60001;mono+=60001;
    window.dispatchEvent(new Event('pageshow'));
    return [denied,expired];
  });
  expect(result).toEqual([7,1]);
});
