/** Synthetic browser presentation only, not legal fulfilment or live authority. */
import {test,expect,type Page,type TestInfo} from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import {decodePrivacyNotice} from '../src/app/identity/privacy-notice-client.model';
const sizes=[{width:320,height:720},{width:390,height:844},{width:768,height:1024},{width:1024,height:768},{width:1440,height:900}];
const requestId='11111111-2222-4333-8444-555555555555';
const receipt={requestId,right:'erase',category:'profile',submittedAtUtc:new Date().toISOString(),status:'received',
  assessment:{identity:'mfa-verified',purpose:'pending',legalBasis:'pending',retention:'pending',legalHold:'pending',disposition:'pending'}};
async function setup(page:Page,denied=false,failed=false){
  let submitted=false;const writes:Record<string,string>[]=[];
  await page.route('**/api/v1/**',route=>route.fulfill({status:404,body:''}));
  await page.route('**/api/v1/identity/browser/restore',route=>route.fulfill({json:{csrfToken:'a'.repeat(64),
    expiresAtUtc:new Date(Date.now()+30*60_000).toISOString(),idleMinutes:30}}));
  await page.route('**/api/v1/identity/sessions/keepalive',route=>route.fulfill({json:{accepted:true}}));
  await page.route('**/api/v1/identity/privacy/requests/list',route=>denied?route.fulfill({status:401,body:''}):
    route.fulfill({json:{items:submitted?[receipt]:[],nextCursor:null}}));
  await page.route('**/api/v1/identity/privacy/requests/prepare',route=>{
    const body=route.request().postDataJSON();writes.push(body);
    expect(body.right).toBe('erase');expect(body.category).toBe('profile');
    expect(body).not.toHaveProperty('accountId');expect(body).not.toHaveProperty('tenantId');
    return route.fulfill({json:{challenge:'b'.repeat(64),expiresAtUtc:new Date(Date.now()+240_000).toISOString()}});
  });
  await page.route('**/api/v1/identity/privacy/requests/confirm',route=>{
    const body=route.request().postDataJSON();writes.push(body);
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    expect(body.challenge).toBe('b'.repeat(64));expect(body.code).toBe('123456');
    if(failed)return route.fulfill({status:401,body:''});
    submitted=true;return route.fulfill({json:receipt});
  });
  await page.goto('/cuenta?vista=perfil');await expect(page.getByRole('navigation',{name:'Mi cuenta'})).toBeVisible();
  return writes;
}
async function capture(page:Page,info:TestInfo,name:string){
  expect(await page.evaluate(()=>document.documentElement.scrollWidth-document.documentElement.clientWidth)).toBeLessThanOrEqual(2);
  const axe=await new AxeBuilder({page}).analyze();expect(axe.violations.filter(x=>x.impact==='critical'||x.impact==='serious')).toEqual([]);
  await page.screenshot({path:info.outputPath(name+'.png'),fullPage:true,animations:'disabled'});
}
// "Visible" alone does not exclude clipping by the modal's scrolling region.
// Measure the actual action and control before Playwright scrolls to them.
async function expectMfaInsideContent(page:Page,dialogName:string,actionName:string){
  const modal=page.getByRole('dialog',{name:dialogName});
  const region=modal.getByRole('region',{name:'Contenido de la operación'});
  const code=modal.getByLabel('Código de seis dígitos');
  const submit=modal.getByRole('button',{name:actionName,exact:true});
  await expect.poll(async()=>{
    const frame=await region.boundingBox(),field=await code.boundingBox(),button=await submit.boundingBox();
    if(!frame||!field||!button)return false;
    const inside=(box:typeof field)=>box.x>=frame.x-1&&box.y>=frame.y-1&&
      box.x+box.width<=frame.x+frame.width+1&&box.y+box.height<=frame.y+frame.height+1;
    return inside(field)&&inside(button)&&button.height>=43;
  }).toBe(true);
}
for(const viewport of sizes)test('C06 privacy portal receipt and secure review '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const writes=await setup(page);
  const section=page.getByRole('region',{name:'Derechos de privacidad'});
  await expect(section).toBeVisible();await section.getByRole('button',{name:'Gestionar mi privacidad'}).click();
  await expect(section.getByRole('button',{name:/Acceso a mis datos/})).toBeVisible();
  await expect(section.getByRole('button',{name:/Rectificación/})).toBeVisible();
  await expect(section.getByRole('button',{name:/Oposición/})).toBeVisible();
  // No horizontal page overflow is insufficient: the two new panels must
  // actually span the account grid rather than occupy a narrow half-column.
  const widthRatio=await section.evaluate(el=>{
    const grid=el.closest('.identity-workspace');
    if(!grid)return 0;
    const style=getComputedStyle(grid);
    const available=grid.clientWidth-parseFloat(style.paddingLeft)-parseFloat(style.paddingRight);
    return available>0?el.getBoundingClientRect().width/available:0;
  });
  expect(widthRatio).toBeGreaterThanOrEqual(.95);
  await capture(page,info,'privacy-home-'+viewport.width);
  await section.getByRole('button',{name:/Eliminación/}).click();
  const dialog=page.getByRole('dialog',{name:'Nueva solicitud de privacidad'});
  await expect(dialog).toBeVisible();
  await expect(dialog.getByLabel('Detalle de la solicitud')).toHaveAccessibleDescription(/No incluyas contraseñas/);
  const reviewRegion=dialog.getByRole('region',{name:'Contenido de la operación'});
  const prepareAction=dialog.getByRole('button',{name:'Preparar verificación'});
  await expect.poll(async()=>{
    const frame=await reviewRegion.boundingBox(),action=await prepareAction.boundingBox();
    return !!frame&&!!action&&action.y>=frame.y-1&&action.y+action.height<=frame.y+frame.height+1&&action.height>=43;
  }).toBe(true);
  await capture(page,info,'privacy-review-'+viewport.width);
  await dialog.getByLabel('Categoría de datos').selectOption('profile');
  await dialog.getByLabel('Detalle de la solicitud').fill('Evaluación sintética de mis datos');
  await dialog.getByRole('button',{name:'Preparar verificación'}).click();
  await expect(dialog.getByLabel('Código de seis dígitos')).toBeVisible();
  await expectMfaInsideContent(page,'Nueva solicitud de privacidad','Confirmar solicitud');
  await capture(page,info,'privacy-mfa-'+viewport.width);
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Confirmar solicitud'}).click();
  await expect(dialog).not.toBeVisible();
  await expect(section.getByRole('status').filter({hasText:'Solicitud recibida'})).toBeVisible();
  await expect(section.getByRole('list',{name:'Mis recibos de privacidad'}).getByRole('listitem')).toHaveCount(1);
  expect(writes).toHaveLength(2);expect(writes[1]).toEqual({...writes[0],challenge:'b'.repeat(64),code:'123456'});
  await expect(section.getByText('Recibida · evaluación pendiente')).toBeVisible();
  expect(await page.evaluate(()=>JSON.stringify({...localStorage,...sessionStorage}))).not.toContain('Evaluación sintética');
  await capture(page,info,'privacy-receipt-'+viewport.width);
});
test('C06 absent feature does not expose private portal',async({page})=>{
  await setup(page,true);await expect(page.getByRole('region',{name:'Derechos de privacidad'})).toHaveCount(0);
});
test('C06 uncertain confirmation clears proof and does not imply receipt',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});await setup(page,false,true);
  const section=page.getByRole('region',{name:'Derechos de privacidad'});await section.getByRole('button',{name:'Gestionar mi privacidad'}).click();
  await section.getByRole('button',{name:/Eliminación/}).click();const dialog=page.getByRole('dialog',{name:'Nueva solicitud de privacidad'});
  await dialog.getByLabel('Categoría de datos').selectOption('profile');await dialog.getByLabel('Detalle de la solicitud').fill('Evaluación sintética de mis datos');
  await dialog.getByRole('button',{name:'Preparar verificación'}).click();
  await dialog.getByLabel('Código de seis dígitos').fill('123456');await dialog.getByRole('button',{name:'Confirmar solicitud'}).click();
  await expect(dialog.getByText('No se pudo confirmar el resultado.',{exact:false})).toHaveCount(1);
  await expect(dialog.getByText('No se pudo confirmar el resultado.',{exact:false})).toBeVisible();
  await expect(dialog.getByLabel('Código de seis dígitos')).toHaveCount(0);await capture(page,info,'privacy-denial-390');
  await dialog.getByRole('button',{name:'Cerrar ventana'}).click();
  await expect(section.getByText('Consulta no disponible')).toBeVisible();await expect(section.getByText('Solicitud recibida',{exact:true})).toHaveCount(0);
});

const publicationId='22222222-3333-4444-8555-666666666666';
const noticeReceipt={requestId,publicationId,revision:'1',status:'evidence-requested',
  recordedAtUtc:new Date().toISOString(),disposition:'pending'};
test('C06 notice decoder rejects foreign, extra or invalid response values',()=>{
  expect(decodePrivacyNotice(noticeReceipt,requestId)).toEqual(noticeReceipt);
  for(const status of ['deferred','non-applicability-recorded'])
    expect(decodePrivacyNotice({...noticeReceipt,status},requestId).status).toBe(status);
  for(const mutation of [
    {requestId:publicationId},{publicationId:'00000000-0000-0000-0000-000000000000'},
    {revision:'01'},{revision:'9223372036854775808'},{revision:1},
    {status:'category-action-recorded'},{disposition:'complete'},{subjectId:requestId},
    {recordedAtUtc:'1970-01-01T00:00:00Z'},{recordedAtUtc:'2026-02-30T00:00:00Z'},
    {recordedAtUtc:'2026-01-01T24:00:00Z'},{recordedAtUtc:new Date(Date.now()+60000).toISOString()}
  ])expect(()=>decodePrivacyNotice({...noticeReceipt,...mutation},requestId)).toThrow('notice_invalid');
});
async function setupOwnNotice(page:Page){
  await setup(page);
  await page.route('**/api/v1/identity/privacy/requests/list',route=>route.fulfill({json:{items:[receipt],nextCursor:null}}));
  const section=page.getByRole('region',{name:'Derechos de privacidad'});
  await section.getByRole('button',{name:'Gestionar mi privacidad'}).click();
  await expect(section.getByRole('list',{name:'Mis recibos de privacidad'}).getByRole('listitem')).toHaveCount(1);
  return section;
}
for(const viewport of sizes)test('C06 own protected notice and pending disposition '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);
  const section=await setupOwnNotice(page);let reads=0;
  await page.route('**/api/v1/identity/privacy/notice/read',route=>{
    reads++;
    expect(route.request().postDataJSON()).toEqual({requestId});
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    return route.fulfill({json:noticeReceipt});
  });
  await expect(section.getByText('Se requiere evidencia adicional')).toHaveCount(0);
  expect(reads).toBe(0);
  await section.getByRole('button',{name:'Consultar aviso',exact:true}).click();
  const panel=section.getByRole('status').filter({hasText:'Se requiere evidencia adicional'});
  await expect(panel).toBeVisible();
  const recordedTime=panel.locator('time');
  await expect(recordedTime).toBeVisible();
  const dateText=(await recordedTime.innerText()).trim();
  await expect(recordedTime.locator('..')).toHaveText('Registrado el '+dateText);
  await expect(panel.getByText('La disposición de tu solicitud sigue pendiente.',{exact:false})).toBeVisible();
  await panel.getByText('Ver referencia del aviso').click();
  await expect(panel.getByText(publicationId,{exact:true})).toBeVisible();
  expect(reads).toBe(1);
  expect(await page.evaluate(()=>JSON.stringify({...localStorage,...sessionStorage}))).not.toContain(publicationId);
  await capture(page,info,'privacy-notice-'+viewport.width);
  await section.getByRole('button',{name:'Cerrar aviso',exact:true}).click();
  await expect(panel).toHaveCount(0);
  await expect(section.getByText(publicationId,{exact:true})).toHaveCount(0);
});
test('C06 denied or malformed notice never presents a receipt',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});
  const section=await setupOwnNotice(page);
  for(const mode of ['denied','malformed']){
    await page.route('**/api/v1/identity/privacy/notice/read',route=>mode==='denied'?
      route.fulfill({status:401,body:''}):route.fulfill({json:{...noticeReceipt,requestId:publicationId}}));
    await section.getByRole('button',{name:'Consultar aviso',exact:true}).click();
    await expect(section.getByText('No hay un aviso disponible para consultar en este momento.',{exact:false})).toBeVisible();
    await expect(section.getByText(publicationId,{exact:true})).toHaveCount(0);
    await expect(section.getByText('Se requiere evidencia adicional')).toHaveCount(0);
    await capture(page,info,'privacy-notice-'+mode+'-390');
    await section.getByRole('button',{name:'Cerrar aviso',exact:true}).click();
    await page.unroute('**/api/v1/identity/privacy/notice/read');
  }
});
test('C06 late notice response cannot restore a closed or refreshed panel',async({page})=>{
  const section=await setupOwnNotice(page);
  let release!:()=>void,finished!:()=>void;
  const wait=new Promise<void>(resolve=>{release=resolve;});
  const served=new Promise<void>(resolve=>{finished=resolve;});
  await page.route('**/api/v1/identity/privacy/notice/read',async route=>{
    await wait;
    await route.fulfill({json:noticeReceipt});
    finished();
  });
  await section.getByRole('button',{name:'Consultar aviso',exact:true}).click();
  await expect(section.getByText('Consultando aviso protegido…')).toBeVisible();
  await section.getByRole('button',{name:'Actualizar solicitudes'}).click();
  await expect(section.getByRole('button',{name:'Consultar aviso',exact:true})).toBeVisible();
  release();await served;
  await expect(section.getByText('Se requiere evidencia adicional')).toHaveCount(0);
  await expect(section.getByText(publicationId,{exact:true})).toHaveCount(0);
});
