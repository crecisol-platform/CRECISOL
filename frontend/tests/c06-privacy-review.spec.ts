/** Browser tests use synthetic review API metadata. Actual authority, TOTP,
 * MySQL and Kestrel are independently exercised by the backend E2 suite. */
import {test,expect,type Page,type TestInfo} from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import {decodeReviewCandidate,decodeReviewPage,decodeReviewReceipt,reviewIntent} from '../src/app/identity/privacy-review-client.model';
import {decodeNoticeCandidate,decodeNoticePage,decodeNoticePublicationReceipt,noticePublicationIntent,
  decodeProfileResolverCandidate,decodeProfileResolverPage,decodeProfileResolverReceipt,profileResolverIntent,
  decodeRectificationCandidate,decodeRectificationPage,decodeRectificationReceipt,rectificationIntent,
  decodePhotoMinimizationCandidate,decodePhotoMinimizationPage,decodePhotoMinimizationReceipt,photoMinimizationIntent,
  decodePhotoRestrictionCandidate,decodePhotoRestrictionPage,decodePhotoRestrictionReceipt,photoRestrictionIntent,
  decodeIdentityMembershipCandidate,decodeIdentityMembershipPage,decodeIdentityMembershipReceipt,identityMembershipIntent} from '../src/app/identity/privacy-notice-client.model';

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

test('C06 reviewer dates preserve valid UTC and reject calendar normalization',()=>{
  for(const submittedAtUtc of ["2025-02-30T00:00:00Z","2025-01-01T24:00:00Z","2025-04-31T12:30:00.1234567+00:00","2023-02-29T00:00:00Z","1970-01-01T00:00:00Z","2099-01-01T00:00:00Z"])
    expect(()=>decodeReviewCandidate({...candidate(true),submittedAtUtc})).toThrow('privacy_review_invalid');
  for(const submittedAtUtc of ["2024-02-29T12:30:00Z","2024-02-29T12:30:00.1234567+00:00","2024-12-31T23:59:59.9999999Z","2025-04-30T12:30:00.1+00:00"])
    expect(decodeReviewCandidate({...candidate(true),submittedAtUtc}).submittedAtUtc).toBe(submittedAtUtc);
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
  const namedWidth=/-([0-9]+)$/.exec(name);
  if(namedWidth)expect(page.viewportSize()?.width).toBe(Number(namedWidth[1]));
  const png=await page.screenshot({path:info.outputPath(name+'.png'),fullPage:true,animations:'disabled'});
  // PNG IHDR records the actual pixel width. Do not accept a mislabeled artifact.
  if(namedWidth)expect(png.readUInt32BE(16)).toBe(Number(namedWidth[1]));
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
  await expect(s.getByText('Página 1 · 0 evaluaciones disponibles',{exact:true})).toBeVisible();
  await capture(page,info,'review-empty-page-390');
  const next=s.getByRole('button',{name:'Siguiente página'});
  await next.focus();await page.keyboard.press('Enter');
  await expect(s.getByRole('heading',{name:'Solicitudes asignadas'})).toBeFocused();
  await expect(s.getByText('Página 2 · 1 evaluación disponible',{exact:true})).toBeVisible();
  await expect(s.getByRole('button',{name:'Volver al inicio'})).toBeVisible();
  await capture(page,info,'review-page2-390');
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

function noticeCandidate(id=requestId){
  return {requestId:id,right:'access',category:'identity',submittedAtUtc:new Date(Date.now()-1000).toISOString(),
    expectedRevision:'9007199254740993',planRevision:'2',recipientRevision:'3',authorityRevision:'4',attestationRevision:'5',
    outcome:'needs-evidence',disposition:'pending'};
}
function noticeReceipt(id=requestId){
  return {requestId:id,publicationId:eventId,revision:'9007199254740994',status:'evidence-requested',
    recordedAtUtc:new Date().toISOString(),disposition:'pending'};
}
test('C06 resolver decoder enforces closed notice scope, continuation and exact revision',()=>{
  const candidate=noticeCandidate(),row=decodeNoticeCandidate(candidate),intent=noticePublicationIntent(row);
  expect(Object.keys(intent).sort()).toEqual(['requestId','expectedRevision','planRevision','recipientRevision','authorityRevision','attestationRevision'].sort());
  expect(intent.expectedRevision).toBe('9007199254740993');
  expect(decodeNoticePublicationReceipt(noticeReceipt(),intent,row.outcome).revision).toBe('9007199254740994');
  for(const extra of [{subjectId:requestId},{outcome:'further-review'},{disposition:'complete'},
    {expectedRevision:'9223372036854775807'},{expectedRevision:9007199254740992},{expectedRevision:'01'},
    {planRevision:'0'},{recipientRevision:'0'},{authorityRevision:'0'},{attestationRevision:'1'},
    {submittedAtUtc:'2026-02-30T00:00:00Z'}])
    expect(()=>decodeNoticeCandidate({...candidate,...extra})).toThrow();
  const others=[noticeCandidate('33333333-4444-4555-8666-777777777777'),noticeCandidate('44444444-5555-4666-8777-888888888888')];
  expect(decodeNoticePage({items:[candidate,...others],nextCursor},'start').nextCursor).toBe(nextCursor);
  for(const bad of [{items:[candidate],nextCursor},{items:[candidate,...others],nextCursor:'bad'},
    {items:[candidate,...others],nextCursor,extra:'not-public'},{items:[candidate,candidate],nextCursor:null}])
    expect(()=>decodeNoticePage(bad,'start')).toThrow();
  expect(()=>decodeNoticePage({items:[candidate,...others],nextCursor},nextCursor)).toThrow();
  for(const extra of [{requestId:eventId},{publicationId:requestId},{status:'deferred'},{revision:'9007199254740995'},
    {disposition:'complete'},{subjectId:eventId}])
    expect(()=>decodeNoticePublicationReceipt({...noticeReceipt(),...extra},intent,row.outcome)).toThrow();
});
type NoticeTestMode='ok'|'denied'|'malformed'|'empty'|'paged'|'inspect-denied'|'confirm-denied'|'wrong-receipt';
async function setupNoticeResolver(page:Page,mode:NoticeTestMode='ok'){
  const ids=[requestId,'33333333-4444-4555-8666-777777777777','44444444-5555-4666-8777-888888888888','55555555-6666-4777-8888-999999999999'];
  const rows=ids.map(noticeCandidate),writes:Record<string,string>[]=[],reads:Record<string,string>[]=[];
  let committed=false;
  await page.route('**/api/v1/**',route=>route.fulfill({status:404,body:''}));
  await page.route('**/api/v1/identity/browser/restore',route=>route.fulfill({json:{
    csrfToken:'a'.repeat(64),expiresAtUtc:new Date(Date.now()+30*60_000).toISOString(),idleMinutes:30}}));
  await page.route('**/api/v1/identity/sessions/keepalive',route=>route.fulfill({json:{accepted:true}}));
  await page.route('**/api/v1/identity/privacy/notice/catalog',route=>{
    const body=route.request().postDataJSON();reads.push(body);
    expect(Object.keys(body)).toEqual(['cursor']);
    if(mode==='denied')return route.fulfill({status:401,body:''});
    if(mode==='malformed')return route.fulfill({json:{items:[{...rows[0],subjectId:eventId}],nextCursor:null}});
    if(mode==='empty'||committed)return route.fulfill({json:{items:[],nextCursor:null}});
    if(mode==='paged'){
      if(body.cursor==='start')return route.fulfill({json:{items:rows.slice(0,3),nextCursor}});
      expect(body.cursor).toBe(nextCursor);
      return route.fulfill({json:{items:[rows[3]],nextCursor:null}});
    }
    return route.fulfill({json:{items:[rows[0]],nextCursor:null}});
  });
  await page.route('**/api/v1/identity/privacy/notice/inspect',route=>{
    const body=route.request().postDataJSON();reads.push(body);
    expect(Object.keys(body)).toEqual(['requestId']);
    const selected=rows.find(r=>r.requestId===body.requestId);
    expect(selected).toBeTruthy();
    return mode==='inspect-denied'?route.fulfill({status:401,body:''}):route.fulfill({json:selected});
  });
  await page.route('**/api/v1/identity/privacy/notice/prepare',route=>{
    const body=route.request().postDataJSON();writes.push(body);
    expect(body).toEqual(noticePublicationIntent(decodeNoticeCandidate(rows.find(r=>r.requestId===body.requestId))));
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    return route.fulfill({json:{challenge:'c'.repeat(64),expiresAtUtc:new Date(Date.now()+240_000).toISOString()}});
  });
  await page.route('**/api/v1/identity/privacy/notice/confirm',route=>{
    const body=route.request().postDataJSON();writes.push(body);
    expect(body).toEqual({...writes[0],challenge:'c'.repeat(64),code:'123456'});
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    if(mode==='confirm-denied')return route.fulfill({status:401,body:''});
    committed=true;
    return route.fulfill({json:mode==='wrong-receipt'?{...noticeReceipt(body.requestId),disposition:'complete'}:noticeReceipt(body.requestId)});
  });
  await page.goto('/cuenta?vista=administracion');
  await expect(page.getByRole('navigation',{name:'Mi cuenta'})).toBeVisible();
  return {writes,reads,ids};
}
function noticeSection(page:Page){return page.getByRole('region',{name:'Publicación de avisos de privacidad'});}
function noticeDialog(page:Page){return page.getByRole('dialog',{name:'Publicación de aviso'});}
async function openNoticeQueue(page:Page){
  const s=noticeSection(page);await expect(s).toBeVisible();
  await s.getByRole('button',{name:'Abrir bandeja de avisos'}).click();
  await expect(s.getByRole('heading',{name:'Avisos disponibles'})).toBeVisible();
}
async function selectNotice(page:Page){
  await noticeSection(page).getByRole('button',{name:/Revisar aviso de Acceso a datos personales/}).first().click();
  await expect(noticeDialog(page)).toBeVisible();
}
async function noticeActionInsideContent(page:Page,action:string,withCode=false){
  const d=noticeDialog(page),region=d.getByRole('region',{name:'Contenido de la operación'});
  await expect.poll(async()=>{
    const frame=await region.boundingBox(),button=await d.getByRole('button',{name:action,exact:true}).boundingBox();
    if(!frame||!button||button.height<43)return false;
    const inside=(b:typeof button)=>b.x>=frame.x-1&&b.y>=frame.y-1&&b.x+b.width<=frame.x+frame.width+1&&b.y+b.height<=frame.y+frame.height+1;
    if(!inside(button))return false;
    if(!withCode)return true;
    const field=await d.getByLabel('Código de seis dígitos').boundingBox();
    return !!field&&inside(field);
  }).toBe(true);
}
for(const viewport of sizes)test('C06 notice resolver protected publication '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const {writes,reads}=await setupNoticeResolver(page);
  await openNoticeQueue(page);const s=noticeSection(page);
  await expect(s.getByRole('list',{name:'Avisos autorizados'}).getByRole('listitem')).toHaveCount(1);
  expect(reads.filter(x=>x.cursor==='start').length).toBeGreaterThanOrEqual(2);
  await capture(page,info,'resolver-catalog-'+viewport.width);
  await selectNotice(page);const d=noticeDialog(page);
  await expect(d.getByText(requestId,{exact:true})).toBeVisible();
  await expect(d.getByText('No acredita entrega ni autoriza modificar datos.',{exact:true})).toBeVisible();
  await expect(d.locator('textarea,select')).toHaveCount(0);
  await noticeActionInsideContent(page,'Preparar verificación');
  await capture(page,info,'resolver-inspect-'+viewport.width);
  await d.getByRole('button',{name:'Preparar verificación'}).click();
  await expect(d.getByLabel('Código de seis dígitos')).toBeVisible();
  await noticeActionInsideContent(page,'Confirmar publicación',true);
  await capture(page,info,'resolver-mfa-'+viewport.width);
  await d.getByLabel('Código de seis dígitos').fill('123456');
  await d.getByRole('button',{name:'Confirmar publicación'}).click();
  await expect(d).not.toBeVisible();
  await expect(s.getByText('Aviso registrado',{exact:true})).toBeVisible();
  await expect(s.getByText('La disposición de datos sigue pendiente.',{exact:true})).toBeVisible();
  await expect(s.getByRole('heading',{name:'Avisos disponibles'})).toBeFocused();
  await expect(s.getByText('No hay avisos elegibles en esta página')).toBeVisible();
  expect(writes).toHaveLength(2);
  expect(await page.evaluate(()=>JSON.stringify({...localStorage,...sessionStorage}))).not.toMatch(/123456|c{64}|11111111-2222-4333-8444-555555555555/);
  await capture(page,info,'resolver-receipt-'+viewport.width);
});
for(const mode of ['denied','empty','malformed'] as const)test('C06 notice resolver hidden for '+mode,async({page})=>{
  const {reads}=await setupNoticeResolver(page,mode);
  await expect.poll(()=>reads.filter(r=>r.cursor==='start').length).toBeGreaterThanOrEqual(1);
  await expect.poll(async()=>page.evaluate(()=>performance.getEntriesByType('resource').some(e=>e.name.includes('/privacy/notice/catalog')))).toBe(true);
  await page.evaluate(()=>new Promise<void>(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve()))));
  await expect(noticeSection(page)).toHaveCount(0);
  await expect(page.locator('cs-privacy-notice-resolver')).toBeHidden();
});
// Local page labels never express authority or a total of tenant records.
for(const viewport of sizes)test('C06 notice pagination keyboard focus and compact cards '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const {writes,reads}=await setupNoticeResolver(page,'paged');
  await openNoticeQueue(page);const s=noticeSection(page);
  const heading=s.getByRole('heading',{name:'Avisos disponibles'});
  await expect(s.getByText('Página 1 · 3 avisos disponibles',{exact:true})).toBeVisible();
  await expect(s.getByRole('listitem')).toHaveCount(3);
  const geometry=await s.getByRole('listitem').evaluateAll(cards=>cards.every(card=>{
    const action=card.querySelector('button');if(!action)return false;
    const b=card.getBoundingClientRect(),a=action.getBoundingClientRect();
    return a.height>=43&&a.left>=b.left&&a.right<=b.right+1&&a.top>=b.top&&a.bottom<=b.bottom+1;
  }));
  expect(geometry).toBe(true);
  await capture(page,info,'resolver-page1-three-cards-'+viewport.width);
  const next=s.getByRole('button',{name:'Siguiente página'});
  await next.focus();await page.keyboard.press('Enter');
  await expect(heading).toBeFocused();
  await expect(s.getByText('Página 2 · 1 aviso disponible',{exact:true})).toBeVisible();
  await expect(s.getByRole('listitem')).toHaveCount(1);
  await expect(next).toHaveCount(0);
  expect(reads.some(x=>x.cursor===nextCursor)).toBe(true);
  await capture(page,info,'resolver-page2-keyboard-'+viewport.width);
  const restart=s.getByRole('button',{name:'Volver al inicio'});
  await restart.focus();await page.keyboard.press('Enter');
  await expect(heading).toBeFocused();
  await expect(s.getByText('Página 1 · 3 avisos disponibles',{exact:true})).toBeVisible();
  await expect(s.getByRole('listitem')).toHaveCount(3);
  await expect(s.getByRole('button',{name:'Actualizar bandeja'})).toBeVisible();
  expect(reads.filter(x=>x.cursor==='start').length).toBeGreaterThanOrEqual(3);
  expect(writes).toHaveLength(0);
});
test('C06 notice resolver actual server cursor only and canceled proof cleared',async({page})=>{
  const {writes,reads,ids}=await setupNoticeResolver(page,'paged');
  await openNoticeQueue(page);const s=noticeSection(page);
  await expect(s.getByRole('listitem')).toHaveCount(3);
  await s.getByRole('button',{name:'Siguiente página'}).click();
  await expect(s.getByRole('listitem')).toHaveCount(1);
  expect(reads.some(x=>x.cursor===nextCursor)).toBe(true);
  await selectNotice(page);
  const d=noticeDialog(page);
  await expect(d.getByText(ids[3],{exact:true})).toBeVisible();
  await d.getByRole('button',{name:'Preparar verificación'}).click();
  await d.getByLabel('Código de seis dígitos').fill('654321');
  await d.getByRole('button',{name:'Cerrar ventana'}).click();
  await selectNotice(page);
  await d.getByRole('button',{name:'Preparar verificación'}).click();
  await expect(d.getByLabel('Código de seis dígitos')).toHaveValue('');
  expect(writes).toHaveLength(2);expect(writes.every(x=>!Object.hasOwn(x,'code'))).toBe(true);
});
test('C06 notice resolver denied inspection discards previous candidates',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});const {writes}=await setupNoticeResolver(page,'inspect-denied');
  await openNoticeQueue(page);
  await noticeSection(page).getByRole('button',{name:/Revisar aviso de/}).click();
  await expect(noticeSection(page).getByText('Consulta no disponible')).toBeVisible();
  await expect(noticeDialog(page)).not.toBeVisible();
  await expect(noticeSection(page).getByRole('listitem')).toHaveCount(0);
  expect(writes).toHaveLength(0);
  await capture(page,info,'resolver-revoked-390');
});
for(const mode of ['confirm-denied','wrong-receipt'] as const)test('C06 notice resolver uncertain '+mode+' never retries',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});const {writes}=await setupNoticeResolver(page,mode);
  await openNoticeQueue(page);await selectNotice(page);const d=noticeDialog(page);
  await d.getByRole('button',{name:'Preparar verificación'}).click();
  await d.getByLabel('Código de seis dígitos').fill('123456');
  await d.getByRole('button',{name:'Confirmar publicación'}).click();
  await expect(d.getByText('No se pudo confirmar el resultado.',{exact:false})).toHaveCount(1);
  await expect(d.getByLabel('Código de seis dígitos')).toHaveCount(0);
  expect(writes).toHaveLength(2);
  await capture(page,info,'resolver-'+mode+'-390');
  await d.getByRole('button',{name:'Cerrar ventana'}).click();
  await expect(noticeSection(page).getByText('Aviso registrado',{exact:true})).toHaveCount(0);
});


// Profile resolution is separate from structured notices and contains no subject data.
function profileCandidate(){return {...noticeCandidate(),category:'profile',outcome:'further-review'};}
function profileReceipt(){return {...noticeReceipt(),status:'category-action-recorded'};}
test('C06 profile resolver decoder rejects cross-effect, foreign and extra data',()=>{
  const row=decodeProfileResolverCandidate(profileCandidate()),intent=profileResolverIntent(row);
  expect(decodeProfileResolverReceipt(profileReceipt(),intent).revision).toBe('9007199254740994');
  expect(decodeProfileResolverPage({items:[row],nextCursor:null},'start').items).toHaveLength(1);
  for(const extra of [{outcome:'needs-evidence'},{right:'erase'},{category:'identity'},{displayName:'private'},
    {expectedRevision:'01'},{attestationRevision:'1'},{disposition:'complete'}])
    expect(()=>decodeProfileResolverCandidate({...profileCandidate(),...extra})).toThrow();
  expect(()=>decodeNoticeCandidate(profileCandidate())).toThrow();
  expect(()=>decodeProfileResolverPage({items:[row,row],nextCursor:null},'start')).toThrow();
  expect(()=>decodeProfileResolverPage({items:[row],nextCursor},'start')).toThrow();
  for(const extra of [{status:'evidence-requested'},{requestId:eventId},{publicationId:requestId},
    {revision:'9007199254740995'},{disposition:'complete'},{photoPngBase64:'private'}])
    expect(()=>decodeProfileResolverReceipt({...profileReceipt(),...extra},intent)).toThrow();
});
async function setupProfileResolver(page:Page,denied=false,rectification=false,minimization=false,restriction=false,membership=false){
  const scope=membership?'identity-membership-access':restriction?'profile-photo-restriction':minimization?'profile-photo-minimization':rectification?'profile-rectification':'profile-access';
  const row=membership?{...profileCandidate(),category:'identity'}:restriction?{...profileCandidate(),right:'object'}:minimization?{...profileCandidate(),right:'erase'}:rectification?{...profileCandidate(),right:'rectify'}:profileCandidate();
  const intent=membership?identityMembershipIntent(decodeIdentityMembershipCandidate(row)):restriction?photoRestrictionIntent(decodePhotoRestrictionCandidate(row)):minimization?photoMinimizationIntent(decodePhotoMinimizationCandidate(row)):rectification?rectificationIntent(decodeRectificationCandidate(row)):profileResolverIntent(decodeProfileResolverCandidate(row));
  const writes:Record<string,string>[]=[];let committed=false;
  await page.route('**/api/v1/**',route=>route.fulfill({status:404,body:''}));
  await page.route('**/api/v1/identity/browser/restore',route=>route.fulfill({json:{
    csrfToken:'a'.repeat(64),expiresAtUtc:new Date(Date.now()+30*60_000).toISOString(),idleMinutes:30}}));
  await page.route('**/api/v1/identity/sessions/keepalive',route=>route.fulfill({json:{accepted:true}}));
  await page.route('**/api/v1/identity/privacy/'+scope+'/catalog',route=>{
    expect(route.request().postDataJSON()).toEqual({cursor:'start'});
    return route.fulfill({json:{items:committed?[]:[row],nextCursor:null}});
  });
  await page.route('**/api/v1/identity/privacy/'+scope+'/inspect',route=>{
    expect(route.request().postDataJSON()).toEqual({requestId});
    return route.fulfill({json:row});
  });
  await page.route('**/api/v1/identity/privacy/'+scope+'/prepare',route=>{
    const body=route.request().postDataJSON();writes.push(body);
    expect(body).toEqual(intent);
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    return route.fulfill({json:{challenge:'d'.repeat(64),expiresAtUtc:new Date(Date.now()+240_000).toISOString()}});
  });
  await page.route('**/api/v1/identity/privacy/'+scope+'/confirm',route=>{
    const body=route.request().postDataJSON();writes.push(body);
    expect(body).toEqual({...writes[0],challenge:'d'.repeat(64),code:'123456'});
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    if(denied)return route.fulfill({status:401,body:''});
    committed=true;return route.fulfill({json:membership?{...profileReceipt(),effect:'identity-membership-access'}:restriction?{...profileReceipt(),effect:'profile-photo-restriction'}:minimization?{...profileReceipt(),effect:'profile-photo-minimization'}:rectification?{...profileReceipt(),effect:'profile-rectification'}:profileReceipt()});
  });
  await page.goto('/cuenta?vista=administracion');await expect(page.getByRole('navigation',{name:'Mi cuenta'})).toBeVisible();
  return writes;
}
for(const viewport of sizes)test('C06 profile resolver independent publication '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const writes=await setupProfileResolver(page);
  const s=page.getByRole('region',{name:'Publicación de acceso al perfil'});
  await s.getByRole('button',{name:'Abrir bandeja de accesos'}).click();
  await expect(s.getByRole('list',{name:'Accesos autorizados'}).getByRole('listitem')).toHaveCount(1);
  await capture(page,info,'profile-resolver-catalog-'+viewport.width);
  await s.getByRole('button',{name:/Revisar acceso de/}).click();
  const d=page.getByRole('dialog',{name:'Publicación de acceso'});
  await expect(d.getByText('El resolutor no consulta ni modifica el perfil.')).toBeVisible();
  await capture(page,info,'profile-resolver-inspect-'+viewport.width);
  await d.getByRole('button',{name:'Preparar verificación'}).click();
  const field=d.getByLabel('Código de seis dígitos'),action=d.getByRole('button',{name:'Confirmar publicación'});
  await expect(field).toBeVisible();
  const region=d.getByRole('region',{name:'Contenido de la operación'});
  await expect.poll(async()=>{
    const frame=await region.boundingBox(),button=await action.boundingBox(),code=await field.boundingBox();
    if(!frame||!button||!code||button.height<43)return false;
    return [button,code].every(b=>b.x>=frame.x-1&&b.y>=frame.y-1&&b.x+b.width<=frame.x+frame.width+1&&b.y+b.height<=frame.y+frame.height+1);
  }).toBe(true);
  await capture(page,info,'profile-resolver-mfa-'+viewport.width);
  await field.fill('123456');await action.click();
  await expect(s.getByText('Publicación registrada',{exact:true})).toBeVisible();
  await expect(s.getByText('Versión autorizada registrada para consulta del titular.',{exact:true})).toBeVisible();
  await expect(s.getByText('El recibo no acredita que el titular haya consultado el perfil.',{exact:true})).toBeVisible();
  await expect(s.getByText('La disposición de datos sigue pendiente.')).toBeVisible();
  await expect(s.getByText(profileReceipt().revision,{exact:true})).not.toBeVisible();
  await expect(s.getByRole('listitem')).toHaveCount(0);expect(writes).toHaveLength(2);
  await capture(page,info,'profile-resolver-receipt-'+viewport.width);
  await s.getByText('Consultar recibo',{exact:true}).click();
  await expect(s.getByText('Revisión técnica',{exact:true})).toBeVisible();
  await expect(s.getByText(profileReceipt().revision,{exact:true})).toBeVisible();
  await expect(s.getByText(profileReceipt().publicationId,{exact:true})).toBeVisible();
  await expect(s.getByText(profileReceipt().requestId,{exact:true})).toBeVisible();
  expect(writes).toHaveLength(2);
  await capture(page,info,'profile-resolver-receipt-details-'+viewport.width);
});
for(const viewport of sizes)test('C06 profile resolver denied confirmation clears proof without retry '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const writes=await setupProfileResolver(page,true);
  const s=page.getByRole('region',{name:'Publicación de acceso al perfil'});
  await s.getByRole('button',{name:'Abrir bandeja de accesos'}).click();
  await s.getByRole('button',{name:/Revisar acceso de/}).click();
  const d=page.getByRole('dialog',{name:'Publicación de acceso'});
  await d.getByRole('button',{name:'Preparar verificación'}).click();
  await d.getByLabel('Código de seis dígitos').fill('123456');
  await d.getByRole('button',{name:'Confirmar publicación'}).click();
  await expect(d.getByText(/No se pudo confirmar el resultado/)).toBeVisible();
  await expect(d.getByLabel('Código de seis dígitos')).toHaveCount(0);
  await expect(s.getByText('Publicación registrada',{exact:true})).toHaveCount(0);
  await expect(d.getByRole('button',{name:'Confirmar publicación'})).toHaveCount(0);
  await expect(d.getByRole('button',{name:'Cerrar ventana'})).toBeVisible();
  expect(writes).toHaveLength(2);
  await capture(page,info,'profile-resolver-denied-'+viewport.width);
  await d.getByRole('button',{name:'Cerrar ventana'}).click();
  await expect(d).not.toBeVisible();
  await expect(s.getByText('Publicación registrada',{exact:true})).toHaveCount(0);
  expect(writes).toHaveLength(2);
});

test('C06 rectification client rejects cross-effect and private content',()=>{
  const row={...profileCandidate(),right:'rectify'},c=decodeRectificationCandidate(row),intent=rectificationIntent(c);
  expect(decodeRectificationPage({items:[row],nextCursor:null},'start').items).toHaveLength(1);
  expect(Object.keys(intent).sort()).toEqual(['requestId','expectedRevision','planRevision','recipientRevision','authorityRevision','attestationRevision'].sort());
  expect(()=>decodeRectificationCandidate(profileCandidate())).toThrow();
  expect(()=>decodeProfileResolverCandidate(row)).toThrow();
  for(const extra of [{replacement:'private'},{displayName:'private'},{category:'identity'},{expectedRevision:'01'},{disposition:'closed'}])
    expect(()=>decodeRectificationCandidate({...row,...extra})).toThrow();
  expect(()=>decodeRectificationPage({items:[row,row],nextCursor:null},'start')).toThrow();
  expect(()=>decodeRectificationPage({items:[row],nextCursor},'start')).toThrow();
  const receipt={...profileReceipt(),effect:'profile-rectification'};
  expect(decodeRectificationReceipt(receipt,requestId,intent.expectedRevision).revision).toBe('9007199254740994');
  for(const mutation of [{effect:'profile-access'},{requestId:eventId},{revision:'01'},{revision:'9007199254740995'},
    {replacement:'private'},{disposition:'closed'}])
    expect(()=>decodeRectificationReceipt({...receipt,...mutation},requestId,intent.expectedRevision)).toThrow();
  expect(()=>decodeRectificationReceipt(profileReceipt(),requestId)).toThrow();
  expect(()=>decodeProfileResolverReceipt(receipt,intent)).toThrow();
});
for(const viewport of sizes)for(const denied of [false,true])test('C06 rectification resolver '+(denied?'denied':'confirmed')+' '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const writes=await setupProfileResolver(page,denied,true);
  const s=page.getByRole('region',{name:'Rectificación del perfil'});
  await s.getByRole('button',{name:'Abrir bandeja de rectificaciones'}).click();
  await expect(s.getByRole('list',{name:'Rectificaciones autorizadas'}).getByRole('listitem')).toHaveCount(1);
  await expect(page.getByRole('region',{name:'Publicación de acceso al perfil'})).toHaveCount(0);
  if(!denied)await capture(page,info,'rectification-resolver-catalog-'+viewport.width);
  await s.getByRole('button',{name:/Revisar rectificación de/}).click();
  const d=page.getByRole('dialog',{name:'Rectificación autorizada'});
  await expect(d.getByText(/Solo se aplica el reemplazo exacto/)).toBeVisible();
  if(!denied)await capture(page,info,'rectification-resolver-inspect-'+viewport.width);
  await d.getByRole('button',{name:'Preparar verificación'}).click();
  const field=d.getByLabel('Código de seis dígitos'),action=d.getByRole('button',{name:'Confirmar rectificación'});
  await expect(field).toBeVisible();
  const region=d.getByRole('region',{name:'Contenido de la operación'});
  await expect.poll(async()=>{
    const frame=await region.boundingBox(),button=await action.boundingBox(),code=await field.boundingBox();
    if(!frame||!button||!code||button.height<43)return false;
    return [button,code].every(b=>b.x>=frame.x-1&&b.y>=frame.y-1&&b.x+b.width<=frame.x+frame.width+1&&b.y+b.height<=frame.y+frame.height+1);
  }).toBe(true);
  if(!denied)await capture(page,info,'rectification-resolver-mfa-'+viewport.width);
  await field.fill('123456');await action.click();
  if(denied){
    await expect(d.getByText(/No se pudo confirmar el resultado/)).toBeVisible();
    await expect(field).toHaveCount(0);await expect(action).toHaveCount(0);
    await expect(s.getByText('Rectificación registrada',{exact:true})).toHaveCount(0);
    await capture(page,info,'rectification-resolver-denied-'+viewport.width);
    await d.getByRole('button',{name:'Cerrar ventana'}).click();
    await expect(d).not.toBeVisible();
  }else{
    await expect(s.getByText('Rectificación registrada',{exact:true})).toBeVisible();
    await expect(s.getByText('La solicitud continúa abierta; este recibo solo acredita el cambio autorizado.')).toBeVisible();
    await expect(s.getByRole('listitem')).toHaveCount(0);
    await expect(s.getByText(profileReceipt().revision,{exact:true})).not.toBeVisible();
    await capture(page,info,'rectification-resolver-receipt-'+viewport.width);
    await s.getByText('Consultar recibo',{exact:true}).click();
    await expect(s.getByText(profileReceipt().revision,{exact:true})).toBeVisible();
    await expect(s.getByText(profileReceipt().publicationId,{exact:true})).toBeVisible();
    await capture(page,info,'rectification-resolver-receipt-details-'+viewport.width);
  }
  expect(writes).toHaveLength(2);
});

test('C06 photo minimization client rejects cross-effect and private content',()=>{
  const row={...profileCandidate(),right:'erase'},c=decodePhotoMinimizationCandidate(row),intent=photoMinimizationIntent(c);
  expect(decodePhotoMinimizationPage({items:[row],nextCursor:null},'start').items).toHaveLength(1);
  expect(Object.keys(intent).sort()).toEqual(['requestId','expectedRevision','planRevision','recipientRevision','authorityRevision','attestationRevision'].sort());
  expect(()=>decodePhotoMinimizationCandidate(profileCandidate())).toThrow();
  expect(()=>decodeProfileResolverCandidate(row)).toThrow();
  expect(()=>decodeRectificationCandidate(row)).toThrow();
  expect(()=>decodePhotoMinimizationCandidate({...row,right:'rectify'})).toThrow();
  for(const extra of [{replacement:'private'},{displayName:'private'},{category:'identity'},{expectedRevision:'01'},{disposition:'closed'}])
    expect(()=>decodePhotoMinimizationCandidate({...row,...extra})).toThrow();
  expect(()=>decodePhotoMinimizationPage({items:[row,row],nextCursor:null},'start')).toThrow();
  expect(()=>decodePhotoMinimizationPage({items:[row],nextCursor},'start')).toThrow();
  const receipt={...profileReceipt(),effect:'profile-photo-minimization'};
  expect(decodePhotoMinimizationReceipt(receipt,requestId,intent.expectedRevision).revision).toBe('9007199254740994');
  for(const mutation of [{effect:'profile-access'},{requestId:eventId},{revision:'01'},{revision:'9007199254740995'},
    {replacement:'private'},{disposition:'closed'}])
    expect(()=>decodePhotoMinimizationReceipt({...receipt,...mutation},requestId,intent.expectedRevision)).toThrow();
  expect(()=>decodePhotoMinimizationReceipt(profileReceipt(),requestId)).toThrow();
  expect(()=>decodeProfileResolverReceipt(receipt,intent)).toThrow();
  expect(()=>decodeRectificationReceipt(receipt,requestId)).toThrow();
  expect(()=>decodePhotoMinimizationReceipt({...receipt,effect:'profile-rectification'},requestId)).toThrow();
});
for(const viewport of sizes)for(const denied of [false,true])test('C06 photo minimization resolver '+(denied?'denied':'confirmed')+' '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const writes=await setupProfileResolver(page,denied,false,true);
  const s=page.getByRole('region',{name:'Supresión de fotografía'});
  await s.getByRole('button',{name:'Abrir bandeja de supresiones'}).click();
  await expect(s.getByRole('list',{name:'Supresiones autorizadas'}).getByRole('listitem')).toHaveCount(1);
  await expect(page.getByRole('region',{name:'Publicación de acceso al perfil'})).toHaveCount(0);
  await expect(page.getByRole('region',{name:'Rectificación del perfil'})).toHaveCount(0);
  if(!denied)await capture(page,info,'photo-minimization-resolver-catalog-'+viewport.width);
  await s.getByRole('button',{name:/Revisar supresión de/}).click();
  const d=page.getByRole('dialog',{name:'Supresión autorizada'});
  await expect(d.getByText(/Solo se retira la fotografía previamente autorizada/)).toBeVisible();
  if(!denied)await capture(page,info,'photo-minimization-resolver-inspect-'+viewport.width);
  await d.getByRole('button',{name:'Preparar verificación'}).click();
  const field=d.getByLabel('Código de seis dígitos'),action=d.getByRole('button',{name:'Confirmar supresión'});
  await expect(field).toBeVisible();
  const region=d.getByRole('region',{name:'Contenido de la operación'});
  await expect.poll(async()=>{
    const frame=await region.boundingBox(),button=await action.boundingBox(),code=await field.boundingBox();
    if(!frame||!button||!code||button.height<43)return false;
    return [button,code].every(b=>b.x>=frame.x-1&&b.y>=frame.y-1&&b.x+b.width<=frame.x+frame.width+1&&b.y+b.height<=frame.y+frame.height+1);
  }).toBe(true);
  if(!denied)await capture(page,info,'photo-minimization-resolver-mfa-'+viewport.width);
  await field.fill('123456');await action.click();
  if(denied){
    await expect(d.getByText(/No se pudo confirmar el resultado/)).toBeVisible();
    await expect(field).toHaveCount(0);await expect(action).toHaveCount(0);
    await expect(s.getByText('Supresión registrada',{exact:true})).toHaveCount(0);
    await expect(d.getByText('No uses códigos de recuperación para esta verificación. Si continúa el problema, contacta al responsable de seguridad.',{exact:true})).toBeVisible();
    await expect(d.getByText(/utiliza una opción de recuperación disponible/)).toHaveCount(0);
    await capture(page,info,'photo-minimization-resolver-denied-'+viewport.width);
    await d.getByRole('button',{name:'Cerrar ventana'}).click();
    await expect(d).not.toBeVisible();
  }else{
    await expect(s.getByText('Supresión registrada',{exact:true})).toBeVisible();
    await expect(s.getByText('La solicitud sigue abierta. Este recibo no acredita una purga de respaldos.')).toBeVisible();
    await expect(s.getByRole('listitem')).toHaveCount(0);
    await expect(s.getByText(profileReceipt().revision,{exact:true})).not.toBeVisible();
    await capture(page,info,'photo-minimization-resolver-receipt-'+viewport.width);
    await s.getByText('Consultar recibo',{exact:true}).click();
    await expect(s.getByText(profileReceipt().revision,{exact:true})).toBeVisible();
    await expect(s.getByText(profileReceipt().publicationId,{exact:true})).toBeVisible();
    await capture(page,info,'photo-minimization-resolver-receipt-details-'+viewport.width);
  }
  expect(writes).toHaveLength(2);
});


for(const allowed of [true,false])test('C06 photo minimization cached navigation discards MFA and '+(allowed?'reauthorizes':'denies')+' restoration',async({page})=>{
  const writes=await setupProfileResolver(page,false,false,true);
  const s=page.getByRole('region',{name:'Supresión de fotografía'});
  const d=page.getByRole('dialog',{name:'Supresión autorizada'});
  await s.getByRole('button',{name:'Abrir bandeja de supresiones'}).click();
  await s.getByRole('button',{name:/Revisar supresión de/}).click();
  await d.getByRole('button',{name:'Preparar verificación'}).click();
  await d.getByLabel('Código de seis dígitos').fill('123456');
  await expect(d.getByRole('button',{name:'Confirmar supresión'})).toBeVisible();
  expect(writes).toHaveLength(1);

  const removedBeforeFreeze=await page.evaluate(()=>{
    const host=document.querySelector('cs-privacy-photo-minimization-resolver');
    if(!host?.querySelector('dialog[open]'))return false;
    window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:true}));
    return !host.querySelector('dialog');
  });
  expect(removedBeforeFreeze).toBe(true);
  await expect(s).toHaveCount(0);
  await expect(d).toHaveCount(0);
  await expect(page.getByLabel('Código de seis dígitos')).toHaveCount(0);
  expect(writes).toHaveLength(1);

  const catalog='**/api/v1/identity/privacy/profile-photo-minimization/catalog';
  if(!allowed)await page.route(catalog,route=>route.fulfill({status:403,body:''}));
  const fresh=page.waitForResponse(r=>r.url().endsWith('/privacy/profile-photo-minimization/catalog'));
  await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pageshow',{persisted:true})));
  expect((await fresh).status()).toBe(allowed?200:403);
  if(allowed){
    await s.getByRole('button',{name:'Abrir bandeja de supresiones'}).click();
    await s.getByRole('button',{name:/Revisar supresión de/}).click();
    await expect(d.getByRole('button',{name:'Preparar verificación'})).toBeVisible();
    await expect(d.getByRole('button',{name:'Confirmar supresión'})).toHaveCount(0);
    await d.getByRole('button',{name:'Preparar verificación'}).click();
    await expect(d.getByLabel('Código de seis dígitos')).toHaveValue('');
    expect(writes).toHaveLength(2);
  }else{
    await expect(s).toHaveCount(0);
    await expect(d).toHaveCount(0);
    expect(writes).toHaveLength(1);
  }
});

test('C06 photo restriction client rejects cross-effect and private content',()=>{
  const row={...profileCandidate(),right:'object'},c=decodePhotoRestrictionCandidate(row),intent=photoRestrictionIntent(c);
  expect(decodePhotoRestrictionPage({items:[row],nextCursor:null},'start').items).toHaveLength(1);
  expect(Object.keys(intent).sort()).toEqual(['requestId','expectedRevision','planRevision','recipientRevision','authorityRevision','attestationRevision'].sort());
  expect(()=>decodePhotoRestrictionCandidate(profileCandidate())).toThrow();
  expect(()=>decodeProfileResolverCandidate(row)).toThrow();
  expect(()=>decodeRectificationCandidate(row)).toThrow();
  expect(()=>decodePhotoRestrictionCandidate({...row,right:'rectify'})).toThrow();
  for(const extra of [{replacement:'private'},{displayName:'private'},{category:'identity'},{expectedRevision:'01'},{disposition:'closed'}])
    expect(()=>decodePhotoRestrictionCandidate({...row,...extra})).toThrow();
  expect(()=>decodePhotoRestrictionPage({items:[row,row],nextCursor:null},'start')).toThrow();
  expect(()=>decodePhotoRestrictionPage({items:[row],nextCursor},'start')).toThrow();
  const receipt={...profileReceipt(),effect:'profile-photo-restriction'};
  expect(decodePhotoRestrictionReceipt(receipt,requestId,intent.expectedRevision).revision).toBe('9007199254740994');
  for(const mutation of [{effect:'profile-access'},{requestId:eventId},{revision:'01'},{revision:'9007199254740995'},
    {replacement:'private'},{disposition:'closed'}])
    expect(()=>decodePhotoRestrictionReceipt({...receipt,...mutation},requestId,intent.expectedRevision)).toThrow();
  expect(()=>decodePhotoRestrictionReceipt(profileReceipt(),requestId)).toThrow();
  expect(()=>decodeProfileResolverReceipt(receipt,intent)).toThrow();
  expect(()=>decodeRectificationReceipt(receipt,requestId)).toThrow();
  expect(()=>decodePhotoMinimizationReceipt(receipt,requestId)).toThrow();
  expect(()=>decodePhotoRestrictionReceipt({...receipt,effect:'profile-rectification'},requestId)).toThrow();
});
for(const viewport of sizes)for(const denied of [false,true])test('C06 photo restriction resolver '+(denied?'denied':'confirmed')+' '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const writes=await setupProfileResolver(page,denied,false,false,true);
  const s=page.getByRole('region',{name:'Oposición al uso de fotografía'});
  await s.getByRole('button',{name:'Abrir bandeja de oposiciones'}).click();
  await expect(s.getByRole('list',{name:'Oposiciones autorizadas'}).getByRole('listitem')).toHaveCount(1);
  await expect(page.getByRole('region',{name:'Publicación de acceso al perfil'})).toHaveCount(0);
  await expect(page.getByRole('region',{name:'Rectificación del perfil'})).toHaveCount(0);
  if(!denied)await capture(page,info,'photo-restriction-resolver-catalog-'+viewport.width);
  await s.getByRole('button',{name:/Revisar oposición de/}).click();
  const d=page.getByRole('dialog',{name:'Oposición autorizada'});
  await expect(d.getByText(/Se restringen la consulta y carga ordinarias de la fotografía/)).toBeVisible();
  if(!denied)await capture(page,info,'photo-restriction-resolver-inspect-'+viewport.width);
  await d.getByRole('button',{name:'Preparar verificación'}).click();
  const field=d.getByLabel('Código de seis dígitos'),action=d.getByRole('button',{name:'Confirmar oposición'});
  await expect(field).toBeVisible();
  await expect(d.getByText(/No compartas el código\./)).toBeVisible();
  await expect(d.getByText(/No compartas códigos ni partes/)).toHaveCount(0);
  const region=d.getByRole('region',{name:'Contenido de la operación'});
  await expect.poll(async()=>{
    const frame=await region.boundingBox(),button=await action.boundingBox(),code=await field.boundingBox();
    if(!frame||!button||!code||button.height<43)return false;
    return [button,code].every(b=>b.x>=frame.x-1&&b.y>=frame.y-1&&b.x+b.width<=frame.x+frame.width+1&&b.y+b.height<=frame.y+frame.height+1);
  }).toBe(true);
  if(!denied)await capture(page,info,'photo-restriction-resolver-mfa-'+viewport.width);
  await field.fill('123456');await action.click();
  if(denied){
    await expect(d.getByText(/No se pudo confirmar el resultado/)).toBeVisible();
    await expect(field).toHaveCount(0);await expect(action).toHaveCount(0);
    await expect(s.getByText('Oposición registrada',{exact:true})).toHaveCount(0);
    await expect(d.getByText('No uses códigos de recuperación para esta verificación. Si continúa el problema, contacta al responsable de seguridad.',{exact:true})).toBeVisible();
    await expect(d.getByText(/utiliza una opción de recuperación disponible/)).toHaveCount(0);
    await capture(page,info,'photo-restriction-resolver-denied-'+viewport.width);
    await d.getByRole('button',{name:'Cerrar ventana'}).click();
    await expect(d).not.toBeVisible();
  }else{
    await expect(s.getByText('Oposición registrada',{exact:true})).toBeVisible();
    await expect(s.getByText('La solicitud sigue abierta. El recibo no acredita eliminación de datos.')).toBeVisible();
    await expect(s.getByRole('listitem')).toHaveCount(0);
    await expect(s.getByText(profileReceipt().revision,{exact:true})).not.toBeVisible();
    await capture(page,info,'photo-restriction-resolver-receipt-'+viewport.width);
    await s.getByText('Consultar recibo',{exact:true}).click();
    await expect(s.getByText(profileReceipt().revision,{exact:true})).toBeVisible();
    await expect(s.getByText(profileReceipt().publicationId,{exact:true})).toBeVisible();
    await capture(page,info,'photo-restriction-resolver-receipt-details-'+viewport.width);
  }
  expect(writes).toHaveLength(2);
});


for(const allowed of [true,false])test('C06 photo restriction cached navigation discards MFA and '+(allowed?'reauthorizes':'denies')+' restoration',async({page})=>{
  const writes=await setupProfileResolver(page,false,false,false,true);
  const s=page.getByRole('region',{name:'Oposición al uso de fotografía'});
  const d=page.getByRole('dialog',{name:'Oposición autorizada'});
  await s.getByRole('button',{name:'Abrir bandeja de oposiciones'}).click();
  await s.getByRole('button',{name:/Revisar oposición de/}).click();
  await d.getByRole('button',{name:'Preparar verificación'}).click();
  await d.getByLabel('Código de seis dígitos').fill('123456');
  await expect(d.getByRole('button',{name:'Confirmar oposición'})).toBeVisible();
  expect(writes).toHaveLength(1);

  const removedBeforeFreeze=await page.evaluate(()=>{
    const host=document.querySelector('cs-privacy-photo-restriction-resolver');
    if(!host?.querySelector('dialog[open]'))return false;
    window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:true}));
    return !host.querySelector('dialog');
  });
  expect(removedBeforeFreeze).toBe(true);
  await expect(s).toHaveCount(0);
  await expect(d).toHaveCount(0);
  await expect(page.getByLabel('Código de seis dígitos')).toHaveCount(0);
  expect(writes).toHaveLength(1);

  const catalog='**/api/v1/identity/privacy/profile-photo-restriction/catalog';
  if(!allowed)await page.route(catalog,route=>route.fulfill({status:403,body:''}));
  const fresh=page.waitForResponse(r=>r.url().endsWith('/privacy/profile-photo-restriction/catalog'));
  await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pageshow',{persisted:true})));
  expect((await fresh).status()).toBe(allowed?200:403);
  if(allowed){
    await s.getByRole('button',{name:'Abrir bandeja de oposiciones'}).click();
    await s.getByRole('button',{name:/Revisar oposición de/}).click();
    await expect(d.getByRole('button',{name:'Preparar verificación'})).toBeVisible();
    await expect(d.getByRole('button',{name:'Confirmar oposición'})).toHaveCount(0);
    await d.getByRole('button',{name:'Preparar verificación'}).click();
    await expect(d.getByLabel('Código de seis dígitos')).toHaveValue('');
    expect(writes).toHaveLength(2);
  }else{
    await expect(s).toHaveCount(0);
    await expect(d).toHaveCount(0);
    expect(writes).toHaveLength(1);
  }
});

test('C06 membership resolver client rejects profile scope cross-effect and extra data',()=>{
  const row={...profileCandidate(),category:'identity'};
  const intent=identityMembershipIntent(decodeIdentityMembershipCandidate(row));
  expect(decodeIdentityMembershipPage({items:[row],nextCursor:null},'start').items).toHaveLength(1);
  for(const change of [{category:'profile'},{right:'rectify'},{roleCode:'MEMBER'},{disposition:'closed'},{planRevision:'01'}])
    expect(()=>decodeIdentityMembershipCandidate({...row,...change})).toThrow();
  expect(()=>decodeIdentityMembershipPage({items:[row,row],nextCursor:null},'start')).toThrow();
  const value={...profileReceipt(),effect:'identity-membership-access'};
  expect(decodeIdentityMembershipReceipt(value,intent)).toEqual(value);
  for(const change of [{effect:'profile-rectification'},{requestId:eventId},{roleCode:'MEMBER'},
    {publicationId:requestId},{disposition:'closed'},{revision:'01'}])
    expect(()=>decodeIdentityMembershipReceipt({...value,...change},intent)).toThrow();
});
for(const viewport of sizes)for(const denied of [false,true])test('C06 membership resolver '+(denied?'denied':'confirmed')+' '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);
  const writes=await setupProfileResolver(page,denied,false,false,false,true);
  const s=page.getByRole('region',{name:'Publicación de acceso a membresía'});
  await s.getByRole('button',{name:'Abrir bandeja de membresías'}).click();
  await expect(s.getByRole('list',{name:'Accesos a membresía autorizados'}).getByRole('listitem')).toHaveCount(1);
  await expect(page.getByRole('region',{name:'Publicación de acceso al perfil'})).toHaveCount(0);
  if(!denied)await capture(page,info,'identity-membership-resolver-catalog-'+viewport.width);
  await s.getByRole('button',{name:/Revisar membresía de/}).click();
  const d=page.getByRole('dialog',{name:'Publicación de membresía'});
  await expect(d.getByText('El resolutor no consulta ni modifica los datos de la membresía.',{exact:true})).toBeVisible();
  if(!denied)await capture(page,info,'identity-membership-resolver-inspect-'+viewport.width);
  await d.getByRole('button',{name:'Preparar verificación'}).click();
  const field=d.getByLabel('Código de seis dígitos'),action=d.getByRole('button',{name:'Confirmar publicación',exact:true});
  await expect(field).toBeVisible();
  const region=d.getByRole('region',{name:'Contenido de la operación'});
  await expect.poll(async()=>{
    const frame=await region.boundingBox(),button=await action.boundingBox(),code=await field.boundingBox();
    if(!frame||!button||!code||button.height<43)return false;
    return [button,code].every(b=>b.x>=frame.x-1&&b.y>=frame.y-1&&b.x+b.width<=frame.x+frame.width+1&&b.y+b.height<=frame.y+frame.height+1);
  }).toBe(true);
  if(!denied)await capture(page,info,'identity-membership-resolver-mfa-'+viewport.width);
  await field.fill('123456');await action.click();
  if(denied){
    await expect(d.getByText(/No se pudo confirmar el resultado/)).toBeVisible();
    await expect(field).toHaveCount(0);await expect(action).toHaveCount(0);
    await expect(s.getByText('Publicación de membresía registrada',{exact:true})).toHaveCount(0);
    await capture(page,info,'identity-membership-resolver-denied-'+viewport.width);
    await d.getByRole('button',{name:'Cerrar ventana'}).click();
  }else{
    await expect(s.getByText('Publicación de membresía registrada',{exact:true})).toBeVisible();
    await expect(s.getByText('El recibo no acredita que el titular haya consultado su membresía.',{exact:true})).toBeVisible();
    await expect(s.getByText('MEMBER',{exact:true})).toHaveCount(0);
    await expect(s.getByRole('listitem')).toHaveCount(0);
    await expect(s.getByText('No hay accesos a membresía elegibles en esta página',{exact:true})).toBeVisible();
    await capture(page,info,'identity-membership-resolver-receipt-'+viewport.width);
    await s.getByText('Consultar recibo',{exact:true}).click();
    await expect(s.getByText(profileReceipt().revision,{exact:true})).toBeVisible();
    await capture(page,info,'identity-membership-resolver-receipt-details-'+viewport.width);
  }
  expect(writes).toHaveLength(2);
});
