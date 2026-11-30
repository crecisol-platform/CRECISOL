/** Browser tests use synthetic review API metadata. Actual authority, TOTP,
 * MySQL and Kestrel are independently exercised by the backend E2 suite. */
import {test,expect,type Page,type TestInfo} from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import {decodeReviewCandidate,decodeReviewPage,decodeReviewReceipt,reviewIntent} from '../src/app/identity/privacy-review-client.model';

const sizes=[{width:320,height:720},{width:390,height:844},{width:768,height:1024},{width:1024,height:768},{width:1440,height:900}];
const requestId='11111111-2222-4333-8444-555555555555';
const eventId='22222222-3333-4444-8555-666666666666';
const nextCursor=btoa('x'.repeat(52));
function candidate(attest=false){
  return {requestId,right:'rectify',category:'profile',submittedAtUtc:new Date(Date.now()-1000).toISOString(),
    command:attest?'attest':'assess',expectedRevision:attest?'9007199254740993':'0',policyRevision:'9007199254740995',
    basisRevision:'1',authorityRevision:'2',outcome:'further-review'};
}
function receipt(attest=false){
  return {requestId,eventId,revision:attest?'9007199254740994':'1',outcome:'further-review',
    status:'evaluation-recorded',disposition:'pending'};
}
test('C06 reviewer projection rejects extra data, invalid revisions and false disposition',()=>{
  const c=candidate(true);
  const decoded=decodeReviewCandidate(c),intent=reviewIntent(decoded);
  expect(intent.expectedRevision).toBe('9007199254740993');
  expect(Object.keys(intent).sort()).toEqual(['requestId','command','expectedRevision','policyRevision','basisRevision','authorityRevision','outcome'].sort());
  expect(decodeReviewReceipt(receipt(true),intent).revision).toBe('9007199254740994');
  expect(decodeReviewPage({items:[],nextCursor}).nextCursor).toBe(nextCursor);
  for(const value of ['00','0','-1','9223372036854775807','9223372036854775808',9007199254740992,null])
    expect(()=>decodeReviewCandidate({...c,expectedRevision:value})).toThrow('privacy_review_invalid');
  expect(()=>decodeReviewCandidate({...c,command:'resolve'})).toThrow('privacy_review_invalid');
  expect(()=>decodeReviewCandidate({...c,outcome:'erase-now'})).toThrow('privacy_review_invalid');
  expect(()=>decodeReviewCandidate({...c,subjectId:requestId})).toThrow('privacy_review_invalid');
  expect(()=>decodeReviewCandidate({...c,requestId:'00000000-0000-0000-0000-000000000000'})).toThrow('privacy_review_invalid');
  expect(()=>decodeReviewPage({items:[c,{...c,requestId:c.requestId.toUpperCase()}],nextCursor:null})).toThrow('privacy_review_invalid');
  expect(()=>decodeReviewPage({items:[c,c,c,c],nextCursor:null})).toThrow('privacy_review_invalid');
  expect(()=>decodeReviewPage({items:[],nextCursor:'tampered'})).toThrow('privacy_review_invalid');
  for(const modified of [{disposition:'completed'},{revision:'9007199254740995'},{outcome:'deferred'},
    {eventId:'00000000-0000-0000-0000-000000000000'},{requestId:eventId},{privateDetail:'synthetic'}])
    expect(()=>decodeReviewReceipt({...receipt(true),...modified},intent)).toThrow('privacy_review_invalid');
});

interface Options {attest?:boolean;denied?:boolean;empty?:boolean;malformed?:boolean;confirmDenied?:boolean;inspectDenied?:boolean;wrongReceipt?:boolean;paged?:boolean;shortProof?:boolean}
async function setup(page:Page,options:Options={}){
  const row=candidate(options.attest),writes:Record<string,string>[]=[];
  const reads:Record<string,string>[]=[];
  let committed=false;
  await page.route('**/api/v1/**',route=>route.fulfill({status:404,body:''}));
  await page.route('**/api/v1/identity/browser/restore',route=>route.fulfill({json:{
    csrfToken:'a'.repeat(64),expiresAtUtc:new Date(Date.now()+30*60_000).toISOString(),idleMinutes:30}}));
  await page.route('**/api/v1/identity/sessions/keepalive',route=>route.fulfill({json:{accepted:true}}));
  await page.route('**/api/v1/identity/privacy/review/catalog',route=>{
    const body=route.request().postDataJSON();reads.push(body);
    expect(Object.keys(body)).toEqual(['cursor']);
    if(options.denied)return route.fulfill({status:401,body:''});
    if(options.malformed)return route.fulfill({json:{items:[{...row,subjectId:requestId}],nextCursor:null}});
    if(options.empty||committed)return route.fulfill({json:{items:[],nextCursor:null}});
    if(options.paged&&body.cursor==='start')return route.fulfill({json:{items:[],nextCursor}});
    if(options.paged)expect(body.cursor).toBe(nextCursor);
    return route.fulfill({json:{items:[row],nextCursor:null}});
  });
  await page.route('**/api/v1/identity/privacy/review/inspect',route=>{
    const body=route.request().postDataJSON();reads.push(body);
    expect(body).toEqual({requestId});
    return options.inspectDenied?route.fulfill({status:401,body:''}):route.fulfill({json:row});
  });
  await page.route('**/api/v1/identity/privacy/review/prepare',route=>{
    const body=route.request().postDataJSON();writes.push(body);
    expect(body).toEqual(reviewIntent(decodeReviewCandidate(row)));
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    return route.fulfill({json:{challenge:'b'.repeat(64),expiresAtUtc:new Date(Date.now()+(options.shortProof?4000:240_000)).toISOString()}});
  });
  await page.route('**/api/v1/identity/privacy/review/confirm',route=>{
    const body=route.request().postDataJSON();writes.push(body);
    expect(body).toEqual({...reviewIntent(decodeReviewCandidate(row)),challenge:'b'.repeat(64),code:'123456'});
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    if(options.confirmDenied)return route.fulfill({status:401,body:''});
    committed=true;
    return route.fulfill({json:options.wrongReceipt?{...receipt(options.attest),disposition:'completed'}:receipt(options.attest)});
  });
  await page.goto('/cuenta?vista=administracion');
  await expect(page.getByRole('navigation',{name:'Mi cuenta'})).toBeVisible();
  return {writes,reads};
}
function section(page:Page){return page.getByRole('region',{name:'Revisión de privacidad'});}
function dialog(page:Page){return page.getByRole('dialog',{name:'Evaluación de privacidad'});}
async function openQueue(page:Page){
  const s=section(page);
  await expect(s).toBeVisible();await s.getByRole('button',{name:'Abrir bandeja de revisión'}).click();
  await expect(s.getByRole('heading',{name:'Solicitudes asignadas'})).toBeVisible();
}
async function select(page:Page){
  await section(page).getByRole('button',{name:/Revisar Rectificación/}).click();
  await expect(dialog(page)).toBeVisible();
}
async function prepare(page:Page){
  await dialog(page).getByRole('button',{name:'Preparar verificación'}).click();
  await expect(dialog(page).getByLabel('Código de seis dígitos')).toBeVisible();
}
async function capture(page:Page,info:TestInfo,name:string){
  expect(await page.evaluate(()=>document.documentElement.scrollWidth-document.documentElement.clientWidth)).toBeLessThanOrEqual(2);
  const axe=await new AxeBuilder({page}).analyze();
  expect(axe.violations.filter(v=>v.impact==='critical'||v.impact==='serious')).toEqual([]);
  await page.screenshot({path:info.outputPath(name+'.png'),fullPage:true,animations:'disabled'});
}
async function unclippedPrepare(page:Page){
  const d=dialog(page),region=d.getByRole('region',{name:'Contenido de la operación'});
  await expect.poll(async()=>{
    const frame=await region.boundingBox(),button=await d.getByRole('button',{name:'Preparar verificación',exact:true}).boundingBox();
    return !!frame&&!!button&&button.x>=frame.x-1&&button.y>=frame.y-1&&
      button.x+button.width<=frame.x+frame.width+1&&button.y+button.height<=frame.y+frame.height+1&&button.height>=43;
  }).toBe(true);
}
async function unclipped(page:Page){
  const d=dialog(page),region=d.getByRole('region',{name:'Contenido de la operación'});
  await expect.poll(async()=>{
    const frame=await region.boundingBox(),field=await d.getByLabel('Código de seis dígitos').boundingBox(),
      button=await d.getByRole('button',{name:'Confirmar evaluación',exact:true}).boundingBox();
    if(!frame||!field||!button)return false;
    const inside=(b:typeof field)=>b.x>=frame.x-1&&b.y>=frame.y-1&&
      b.x+b.width<=frame.x+frame.width+1&&b.y+b.height<=frame.y+frame.height+1;
    return inside(field)&&inside(button)&&button.height>=43;
  }).toBe(true);
}
for(const viewport of sizes)test('C06 assigned review and protected MFA '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const {writes,reads}=await setup(page);
  await openQueue(page);
  const s=section(page);
  await expect(s.getByRole('list',{name:'Solicitudes de revisión asignadas'}).getByRole('listitem')).toHaveCount(1);
  expect(reads.filter(r=>r.cursor==='start').length).toBeGreaterThanOrEqual(2);
  const widthRatio=await s.evaluate(el=>{
    const grid=el.closest('.identity-workspace');if(!grid)return 0;
    const style=getComputedStyle(grid),available=grid.clientWidth-parseFloat(style.paddingLeft)-parseFloat(style.paddingRight);
    return available>0?el.getBoundingClientRect().width/available:0;
  });
  expect(widthRatio).toBeGreaterThanOrEqual(.95);
  await capture(page,info,'review-queue-'+viewport.width);
  await select(page);const d=dialog(page);
  await expect(d.getByText(requestId,{exact:true})).toBeVisible();
  await expect(d.getByText('Requiere revisión adicional',{exact:true})).toBeVisible();
  await expect(d.getByRole('combobox')).toHaveCount(0);
  await expect(d.locator('textarea')).toHaveCount(0);
  await expect(d.getByText('No autoriza entregar, rectificar ni eliminar datos.',{exact:true})).toBeVisible();
  await unclippedPrepare(page);
  await capture(page,info,'review-inspect-'+viewport.width);
  const versions=d.locator('details.review-versions');
  await versions.locator('summary').click();
  await expect(versions.getByText('9007199254740995',{exact:true})).toBeVisible();
  await expect(versions.getByText('Recibida',{exact:true})).toBeVisible();
  await versions.locator('summary').click();
  await prepare(page);await unclipped(page);
  await capture(page,info,'review-mfa-'+viewport.width);
  const scope=d.locator('details.review-versions');
  await expect(scope).not.toHaveAttribute('open','');
  await scope.locator('summary').click();
  await expect(scope.getByText(requestId,{exact:true})).toBeVisible();
  await expect(scope.getByText('9007199254740995',{exact:true})).toBeVisible();
  await scope.locator('summary').click();
  await d.getByLabel('Código de seis dígitos').fill('123456');
  await d.getByRole('button',{name:'Confirmar evaluación'}).click();
  await expect(d).not.toBeVisible();
  await expect(s.getByText('Evaluación registrada',{exact:true})).toBeVisible();
  await expect(s.getByText('La disposición de datos sigue pendiente.',{exact:true})).toBeVisible();
  await expect(s.getByText('No hay evaluaciones elegibles en esta página')).toBeVisible();
  expect(writes).toHaveLength(2);
  expect(writes[1]).toEqual({...writes[0],challenge:'b'.repeat(64),code:'123456'});
  await expect(s.getByRole('heading',{name:'Solicitudes asignadas'})).toBeFocused();
  expect(await page.evaluate(()=>JSON.stringify({...localStorage,...sessionStorage}))).not.toMatch(/123456|b{64}|11111111-2222-4333-8444-555555555555/);
  await capture(page,info,'review-receipt-'+viewport.width);
  await s.getByRole('button',{name:'Cerrar bandeja'}).click();
  await expect(s.getByText('Evaluación registrada',{exact:true})).toHaveCount(0);
  await expect(s.getByText(eventId,{exact:true})).toHaveCount(0);
});
test('C06 independent attestation preserves decimal revision and pending disposition',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});const {writes}=await setup(page,{attest:true});
  await openQueue(page);await select(page);
  await expect(dialog(page).getByText('Ratificar evaluación',{exact:true})).toBeVisible();
  await expect(dialog(page).getByText('9007199254740993',{exact:true})).toBeVisible();
  await capture(page,info,'review-attest-390');
  await prepare(page);
  await dialog(page).getByLabel('Código de seis dígitos').fill('123456');
  await dialog(page).getByRole('button',{name:'Confirmar evaluación'}).click();
  await expect(section(page).getByText(/Revisión 9007199254740994/)).toBeVisible();
  expect(writes[0].command).toBe('attest');
});
for(const mode of ['denied','empty','malformed'] as const)test('C06 no reviewer surface for '+mode,async({page})=>{
  const {reads}=await setup(page,{[mode]:true});
  // Wait for the actual probe and rendering after its response.
  await expect.poll(()=>reads.filter(r=>r.cursor==='start').length).toBeGreaterThanOrEqual(1);
  await expect.poll(async()=>page.evaluate(()=>performance.getEntriesByType('resource').some(e=>e.name.includes('/privacy/review/catalog')))).toBe(true);
  await page.evaluate(()=>new Promise<void>(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve()))));
  await expect(section(page)).toHaveCount(0);
  await expect(page.locator('cs-privacy-review')).toBeHidden();
});
test('C06 empty page with continuation remains navigable; canceled MFA cleared',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});const {writes}=await setup(page,{paged:true});
  await openQueue(page);const s=section(page);
  await expect(s.getByText('No hay evaluaciones elegibles en esta página')).toBeVisible();
  await capture(page,info,'review-empty-page-390');
  await s.getByRole('button',{name:'Siguiente página'}).click();
  await select(page);await prepare(page);
  await dialog(page).getByLabel('Código de seis dígitos').fill('654321');
  await dialog(page).getByRole('button',{name:'Cerrar ventana'}).click();
  await expect(dialog(page)).not.toBeVisible();
  await select(page);await prepare(page);
  await expect(dialog(page).getByLabel('Código de seis dígitos')).toHaveValue('');
  expect(writes).toHaveLength(2);
  await dialog(page).getByRole('button',{name:'Cerrar ventana'}).click();
});
test('C06 revoked inspection clears previous queue and exposes no wizard',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});const {writes}=await setup(page,{inspectDenied:true});
  await openQueue(page);
  await section(page).getByRole('button',{name:/Revisar Rectificación/}).click();
  await expect(section(page).getByText('Consulta no disponible')).toBeVisible();
  await expect(dialog(page)).not.toBeVisible();
  await expect(section(page).getByRole('listitem')).toHaveCount(0);
  expect(writes).toHaveLength(0);await capture(page,info,'review-revoked-390');
});
for(const mode of ['confirmDenied','wrongReceipt'] as const)test('C06 uncertain '+mode+' clears proof without automatic retry',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});const {writes}=await setup(page,{[mode]:true});
  await openQueue(page);await select(page);await prepare(page);
  const d=dialog(page);
  await d.getByLabel('Código de seis dígitos').fill('123456');
  await d.getByRole('button',{name:'Confirmar evaluación'}).click();
  await expect(d.getByText('No se pudo confirmar el resultado.',{exact:false})).toHaveCount(1);
  await expect(d.getByLabel('Código de seis dígitos')).toHaveCount(0);
  expect(writes).toHaveLength(2);await capture(page,info,'review-'+mode+'-390');
  await d.getByRole('button',{name:'Cerrar ventana'}).click();
  await expect(section(page).getByText('Consulta no disponible')).toBeVisible();
  await expect(section(page).getByText('Evaluación registrada',{exact:true})).toHaveCount(0);
});
test('C06 expired review challenge is removed before any mutation',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});const {writes}=await setup(page,{shortProof:true});
  await openQueue(page);await select(page);await prepare(page);
  const expired=dialog(page).getByText('La verificación caducó.',{exact:false});
  await expect(expired).toBeVisible();
  await expect(expired).toHaveCount(1);
  await expect(dialog(page).getByLabel('Código de seis dígitos')).toHaveCount(0);
  await expect(dialog(page).getByRole('button',{name:'Confirmar evaluación'})).toHaveCount(0);
  await expect(dialog(page).getByText(requestId,{exact:true})).toHaveCount(0);
  expect(writes).toHaveLength(1);await capture(page,info,'review-expired-390');
  await dialog(page).getByRole('button',{name:'Cerrar ventana'}).click();
  await expect(section(page).getByText('Consulta no disponible')).toBeVisible();
});

test('C06 delayed catalog cannot restore a discarded page after reopening',async({page})=>{
  await setup(page);
  const s=section(page);await expect(s).toBeVisible();
  let release!:()=>void,entered!:()=>void;
  const gate=new Promise<void>(resolve=>{release=resolve;});
  const started=new Promise<void>(resolve=>{entered=resolve;});
  const stale={...candidate(),requestId:'33333333-4444-4555-8666-777777777777',right:'erase'};
  await page.route('**/api/v1/identity/privacy/review/catalog',async route=>{
    entered();await gate;await route.fulfill({json:{items:[stale],nextCursor:null}});
  },{times:1});
  try{
    await s.getByRole('button',{name:'Abrir bandeja de revisión'}).click();
    await started;
    await expect(s.getByText('Consultando asignaciones')).toBeVisible();
    await s.getByRole('button',{name:'Cerrar bandeja'}).click();
    await s.getByRole('button',{name:'Abrir bandeja de revisión'}).click();
    await expect(s.getByRole('button',{name:/Revisar Rectificación/})).toBeVisible();
    const completed=page.waitForResponse(async response=>response.url().endsWith('/privacy/review/catalog')&&
      response.ok()&&(await response.json()).items?.some((row:{requestId:string})=>row.requestId===stale.requestId));
    release();await completed;
    await page.evaluate(()=>new Promise<void>(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve()))));
    await expect(s.getByRole('button',{name:/Revisar Rectificación/})).toBeVisible();
    await expect(s.getByRole('button',{name:/Revisar Eliminación/})).toHaveCount(0);
    await expect(s.getByRole('listitem')).toHaveCount(1);
  }finally{release();}
});
