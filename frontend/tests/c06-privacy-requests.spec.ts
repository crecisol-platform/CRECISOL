/** Synthetic browser presentation only, not legal fulfilment or live authority. */
import {test,expect,type Page,type TestInfo} from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import {decodePrivacyReceipt} from '../src/app/identity/privacy-request-client.model';
import {decodePrivacyNotice,decodeRectificationReceipt,decodePhotoMinimizationReceipt,decodePhotoRestrictionReceipt,decodePrivacyIdentityMembershipAccess,privacyMembershipRoleLabel} from '../src/app/identity/privacy-notice-client.model';
import {decodePrivacyProfileAccess} from '../src/app/identity/privacy-profile-access-client.model';
const sizes=[{width:320,height:720},{width:390,height:844},{width:768,height:1024},{width:1024,height:768},{width:1440,height:900}];
const requestId='11111111-2222-4333-8444-555555555555';
const receipt={requestId,right:'erase',category:'profile',submittedAtUtc:new Date().toISOString(),status:'received',
  assessment:{identity:'mfa-verified',purpose:'pending',legalBasis:'pending',retention:'pending',legalHold:'pending',disposition:'pending'}};
test('C06 intake dates preserve valid UTC and reject calendar normalization',()=>{
  for(const submittedAtUtc of ["2025-02-30T00:00:00Z","2025-01-01T24:00:00Z","2025-04-31T12:30:00.1234567+00:00","2023-02-29T00:00:00Z","1970-01-01T00:00:00Z","2099-01-01T00:00:00Z"])
    expect(()=>decodePrivacyReceipt({...receipt,submittedAtUtc})).toThrow('privacy_invalid');
  for(const submittedAtUtc of ["2024-02-29T12:30:00Z","2024-02-29T12:30:00.1234567+00:00","2024-12-31T23:59:59.9999999Z","2025-04-30T12:30:00.1+00:00"])
    expect(decodePrivacyReceipt({...receipt,submittedAtUtc}).submittedAtUtc).toBe(submittedAtUtc);
});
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


// Synthetic canonical 64x64 RGBA illustration; never a real person's photo.
const profilePhoto='iVBORw0KGgoAAAANSUhEUgAAAEAAAABACAYAAACqaXHeAAAAx0lEQVR42u3ZyxHCMAxAQZVDQ7RByymAAyXAUEF+dmLJe1ABb8eTOEos78935gkAAAAAAAAAAAAAAO6Zx/M1F8A/eG1KAmwJvwMiRo2/CiFGjr8CIUaP740AIEN8TwQAAADkiO+F4AQAAADATRCAr0H7ABshO0FbYf8FAADwDPAadBW2ERo0vBdEZIxviRBZ41shROb4FgiRPf4sQlSIP4MQVeKPIgCoFH8EAUC1+L0IACrG70EAAAAAAAAV47ciOAEAAMwN8AOB294Qo8c4twAAAABJRU5ErkJggg==';
const profileReceipt={requestId,publicationId,revision:'1',recordedAtUtc:new Date().toISOString(),
  displayName:'Perfil sintético de prueba',language:'es-HN',timeZone:'America/Tegucigalpa',
  photoPngBase64:profilePhoto,disposition:'pending'};
test('C06 profile access decoder rejects malformed data and noncanonical media',()=>{
  expect(decodePrivacyProfileAccess(profileReceipt,requestId)).toEqual(profileReceipt);
  expect(decodePrivacyProfileAccess({...profileReceipt,photoPngBase64:null,displayName:''},requestId).photoPngBase64).toBeNull();
  for(const mutation of [
    {requestId:publicationId},{publicationId:requestId},{revision:'01'},{revision:'9223372036854775808'},
    {recordedAtUtc:'2026-02-30T00:00:00Z'},{recordedAtUtc:new Date(Date.now()+60000).toISOString()},
    {displayName:'x'.repeat(81)},{displayName:' Malformed '},{language:'unknown'},{timeZone:'invalid/zone'},
    {photoPngBase64:'https://example.test/photo.png'},{photoPngBase64:profilePhoto.slice(0,-4)},
    {photoPngBase64:profilePhoto.slice(0,40)+'A'+profilePhoto.slice(41)},{photoPngBase64:'A'.repeat(32772)},
    {disposition:'closed'},{subjectId:requestId},{approvalRef:requestId}
  ])expect(()=>decodePrivacyProfileAccess({...profileReceipt,...mutation},requestId)).toThrow('profile_access_invalid');
});
async function setupProfileAccess(page:Page){
  await setup(page);
  await page.route('**/api/v1/identity/privacy/requests/list',route=>route.fulfill({json:{
    items:[{...receipt,right:'access',category:'profile'}],nextCursor:null}}));
  const section=page.getByRole('region',{name:'Derechos de privacidad'});
  await section.getByRole('button',{name:'Gestionar mi privacidad'}).click();
  await expect(section.getByRole('button',{name:'Consultar datos del perfil',exact:true})).toBeVisible();
  return section;
}
for(const viewport of sizes)test('C06 subject profile disclosure responsive '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);
  const section=await setupProfileAccess(page);let reads=0;
  await page.route('**/api/v1/identity/privacy/profile-access/read',route=>{
    reads++;expect(route.request().postDataJSON()).toEqual({requestId});
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    return route.fulfill({json:profileReceipt});
  });
  expect(reads).toBe(0);
  const trigger=section.getByRole('button',{name:'Consultar datos del perfil',exact:true});
  await trigger.focus();await trigger.press('Enter');
  const panel=section.getByRole('region',{name:'Respuesta de acceso al perfil'});
  await expect(panel.getByText(profileReceipt.displayName,{exact:true})).toBeVisible();
  await expect(panel.getByText('Español (Honduras)',{exact:true})).toBeVisible();
  await expect(panel.getByText('America/Tegucigalpa',{exact:true})).toBeVisible();
  if(viewport.width===768){
    // A complete IANA zone must fit within a single line at tablet width.
    const fragments=await panel.getByText('America/Tegucigalpa',{exact:true}).evaluate(el=>{
      const range=document.createRange();range.selectNodeContents(el);
      return Array.from(range.getClientRects()).filter(rect=>rect.width>0&&rect.height>0).length;
    });
    expect(fragments).toBe(1);
  }
  if(viewport.width===1024){
    // Four rights occupy an intentional balanced two-by-two layout, not 3+1.
    const cards=await section.locator('.privacy-actions .privacy-option').evaluateAll(els=>
      els.map(el=>{const b=el.getBoundingClientRect();return {x:b.x,y:b.y,width:b.width};}));
    expect(cards).toHaveLength(4);
    expect(Math.abs(cards[0].y-cards[1].y)).toBeLessThanOrEqual(1);
    expect(Math.abs(cards[2].y-cards[3].y)).toBeLessThanOrEqual(1);
    expect(cards[2].y).toBeGreaterThan(cards[0].y);
    expect(Math.abs(cards[0].x-cards[2].x)).toBeLessThanOrEqual(1);
    expect(Math.abs(cards[1].x-cards[3].x)).toBeLessThanOrEqual(1);
  }
  const photo=panel.getByRole('img',{name:'Fotografía del perfil autorizado'});
  await expect.poll(()=>photo.evaluate((el:HTMLImageElement)=>el.naturalWidth===64&&el.naturalHeight===64)).toBe(true);
  await expect(panel.getByText('No representa una entrega completa de todos tus datos ni el cierre de tu solicitud.',{exact:false})).toBeVisible();
  await panel.getByText('Ver referencia de publicación').click();
  await expect(panel.getByText(publicationId,{exact:true})).toBeVisible();
  expect(reads).toBe(1);
  const persisted=await page.evaluate(()=>JSON.stringify({...localStorage,...sessionStorage}));
  expect(persisted).not.toContain(profileReceipt.displayName);expect(persisted).not.toContain(profilePhoto);
  await capture(page,info,'privacy-profile-access-'+viewport.width);
  await section.getByRole('button',{name:'Cerrar datos del perfil',exact:true}).click();
  await expect(panel).toHaveCount(0);await expect(section.getByText(profileReceipt.displayName,{exact:true})).toHaveCount(0);
});
test('C06 denied or malformed profile disclosure never retains data',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});
  const section=await setupProfileAccess(page);
  for(const mode of ['denied','absent','malformed']){
    await page.route('**/api/v1/identity/privacy/profile-access/read',route=>mode==='malformed'?
      route.fulfill({json:{...profileReceipt,subjectId:requestId}}):route.fulfill({status:mode==='denied'?401:404,body:''}));
    await section.getByRole('button',{name:'Consultar datos del perfil',exact:true}).click();
    await expect(section.getByText('No hay datos del perfil disponibles en este momento.',{exact:false})).toBeVisible();
    await expect(section.getByText(profileReceipt.displayName,{exact:true})).toHaveCount(0);
    await expect(section.getByRole('img',{name:'Fotografía del perfil autorizado'})).toHaveCount(0);
    await capture(page,info,'privacy-profile-access-'+mode+'-390');
    await section.getByRole('button',{name:'Cerrar datos del perfil',exact:true}).click();
    await page.unroute('**/api/v1/identity/privacy/profile-access/read');
  }
});
test('C06 late profile response cannot reopen a refreshed private panel',async({page})=>{
  const section=await setupProfileAccess(page);
  let release!:()=>void,finished!:()=>void;
  const wait=new Promise<void>(resolve=>{release=resolve;});
  const served=new Promise<void>(resolve=>{finished=resolve;});
  await page.route('**/api/v1/identity/privacy/profile-access/read',async route=>{
    await wait;await route.fulfill({json:profileReceipt});finished();
  });
  await section.getByRole('button',{name:'Consultar datos del perfil',exact:true}).click();
  await expect(section.getByText('Verificando la publicación protegida…')).toBeVisible();
  await section.getByRole('button',{name:'Actualizar solicitudes'}).click();
  await expect(section.getByRole('button',{name:'Consultar datos del perfil',exact:true})).toBeVisible();
  release();await served;
  await expect(section.getByText(profileReceipt.displayName,{exact:true})).toHaveCount(0);
});
test('C06 profile disclosure closes on pagehide and does not apply to other rights',async({page})=>{
  const section=await setupProfileAccess(page);
  await page.route('**/api/v1/identity/privacy/profile-access/read',route=>route.fulfill({json:{...profileReceipt,photoPngBase64:null}}));
  await section.getByRole('button',{name:'Consultar datos del perfil',exact:true}).click();
  await expect(section.getByText(profileReceipt.displayName,{exact:true})).toBeVisible();
  await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide')));
  await expect(section.getByText(profileReceipt.displayName,{exact:true})).toHaveCount(0);
  await page.route('**/api/v1/identity/privacy/requests/list',route=>route.fulfill({json:{items:[receipt],nextCursor:null}}));
  await section.getByRole('button',{name:'Actualizar solicitudes'}).click();
  await expect(section.getByRole('listitem').filter({hasText:'Eliminación'})).toBeVisible();
  await expect(section.getByRole('button',{name:'Consultar datos del perfil',exact:true})).toHaveCount(0);
});

const rectificationReceipt={requestId,publicationId,revision:'9007199254740994',recordedAtUtc:new Date().toISOString(),
  status:'category-action-recorded',disposition:'pending',effect:'profile-rectification'};
test('C06 rectification receipt decoder rejects cross-effect and invalid metadata',()=>{
  expect(decodeRectificationReceipt(rectificationReceipt,requestId)).toEqual(rectificationReceipt);
  expect(decodeRectificationReceipt(rectificationReceipt,requestId,'9007199254740993').revision).toBe('9007199254740994');
  for(const change of [{effect:'profile-access'},{requestId:publicationId},{publicationId:requestId},
    {revision:'01'},{revision:'9223372036854775808'},{recordedAtUtc:'2026-02-30T00:00:00Z'},
    {recordedAtUtc:new Date(Date.now()+60000).toISOString()},{disposition:'closed'},{replacement:'private'}])
    expect(()=>decodeRectificationReceipt({...rectificationReceipt,...change},requestId)).toThrow();
  expect(()=>decodeRectificationReceipt(rectificationReceipt,requestId,'0')).toThrow();
  const {effect,...withoutEffect}=rectificationReceipt;expect(effect).toBe('profile-rectification');
  expect(()=>decodeRectificationReceipt(withoutEffect,requestId)).toThrow();
});
async function setupRectificationReceipt(page:Page){
  await setup(page);
  await page.route('**/api/v1/identity/privacy/requests/list',route=>route.fulfill({json:{
    items:[{...receipt,right:'rectify',category:'profile'}],nextCursor:null}}));
  const section=page.getByRole('region',{name:'Derechos de privacidad'});
  await section.getByRole('button',{name:'Gestionar mi privacidad'}).click();
  await expect(section.getByRole('button',{name:'Consultar recibo de rectificación',exact:true})).toBeVisible();
  return section;
}
for(const viewport of sizes)test('C06 subject rectification receipt responsive '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const section=await setupRectificationReceipt(page);let reads=0;
  await page.route('**/api/v1/identity/privacy/profile-rectification/read',route=>{
    reads++;expect(route.request().postDataJSON()).toEqual({requestId});
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    return route.fulfill({json:rectificationReceipt});
  });
  expect(reads).toBe(0);
  const button=section.getByRole('button',{name:'Consultar recibo de rectificación',exact:true});
  await button.focus();await button.press('Enter');
  const panel=section.getByRole('region',{name:'Recibo de rectificación del perfil'});
  await expect(panel.getByText('Cambio autorizado aplicado',{exact:true})).toBeVisible();
  await expect(panel.getByText(/no el cierre de tu solicitud/)).toBeVisible();
  await capture(page,info,'privacy-rectification-receipt-'+viewport.width);
  await panel.getByText('Ver referencia de rectificación').click();
  await expect(panel.getByText(publicationId,{exact:true})).toBeVisible();
  await expect(panel.getByText(rectificationReceipt.revision,{exact:true})).toBeVisible();
  expect(reads).toBe(1);
  const persisted=await page.evaluate(()=>JSON.stringify({...localStorage,...sessionStorage}));
  expect(persisted).not.toContain(publicationId);
  await capture(page,info,'privacy-rectification-receipt-details-'+viewport.width);
  await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide')));
  await expect(panel).toHaveCount(0);
  await expect(section.getByRole('button',{name:'Consultar datos del perfil',exact:true})).toHaveCount(0);
});
test('C06 rectification receipt denial or malformed effect is neutral',async({page},info)=>{
  await page.setViewportSize(sizes[1]);const section=await setupRectificationReceipt(page);
  for(const mode of ['denied','absent','malformed']){
    await page.route('**/api/v1/identity/privacy/profile-rectification/read',route=>mode==='malformed'?
      route.fulfill({json:{...rectificationReceipt,effect:'profile-access'}}):route.fulfill({status:mode==='denied'?401:404,body:''}));
    await section.getByRole('button',{name:'Consultar recibo de rectificación',exact:true}).click();
    await expect(section.getByText(/No hay un recibo de rectificación disponible/)).toBeVisible();
    await expect(section.getByText('Cambio autorizado aplicado',{exact:true})).toHaveCount(0);
    await capture(page,info,'privacy-rectification-'+mode+'-390');
    await section.getByRole('button',{name:'Cerrar recibo de rectificación',exact:true}).click();
    await page.unroute('**/api/v1/identity/privacy/profile-rectification/read');
  }
});
test('C06 late rectification response cannot reopen refreshed panel',async({page})=>{
  const section=await setupRectificationReceipt(page);
  let release!:()=>void,finished!:()=>void;
  const wait=new Promise<void>(resolve=>{release=resolve;});
  const served=new Promise<void>(resolve=>{finished=resolve;});
  await page.route('**/api/v1/identity/privacy/profile-rectification/read',async route=>{
    await wait;await route.fulfill({json:rectificationReceipt});finished();
  });
  await section.getByRole('button',{name:'Consultar recibo de rectificación',exact:true}).click();
  await expect(section.getByText('Verificando el recibo protegido…')).toBeVisible();
  await page.route('**/api/v1/identity/privacy/requests/list',route=>route.fulfill({json:{items:[receipt],nextCursor:null}}));
  await section.getByRole('button',{name:'Actualizar solicitudes'}).click();
  await expect(section.getByRole('listitem').filter({hasText:'Eliminación'})).toBeVisible();
  release();await served;
  await expect(section.getByText('Cambio autorizado aplicado',{exact:true})).toHaveCount(0);
  await expect(section.getByRole('button',{name:'Consultar recibo de rectificación',exact:true})).toHaveCount(0);
});

const photoMinimizationReceipt={requestId,publicationId,revision:'9007199254740994',recordedAtUtc:new Date().toISOString(),
  status:'category-action-recorded',disposition:'pending',effect:'profile-photo-minimization'};
test('C06 photo minimization receipt decoder rejects cross-effect and invalid metadata',()=>{
  expect(decodePhotoMinimizationReceipt(photoMinimizationReceipt,requestId)).toEqual(photoMinimizationReceipt);
  expect(decodePhotoMinimizationReceipt(photoMinimizationReceipt,requestId,'9007199254740993').revision).toBe('9007199254740994');
  for(const change of [{effect:'profile-access'},{requestId:publicationId},{publicationId:requestId},
    {revision:'01'},{revision:'9223372036854775808'},{recordedAtUtc:'2026-02-30T00:00:00Z'},
    {recordedAtUtc:new Date(Date.now()+60000).toISOString()},{disposition:'closed'},{replacement:'private'}])
    expect(()=>decodePhotoMinimizationReceipt({...photoMinimizationReceipt,...change},requestId)).toThrow();
  expect(()=>decodePhotoMinimizationReceipt(photoMinimizationReceipt,requestId,'0')).toThrow();
  const {effect,...withoutEffect}=photoMinimizationReceipt;expect(effect).toBe('profile-photo-minimization');
  expect(()=>decodePhotoMinimizationReceipt(withoutEffect,requestId)).toThrow();
  expect(()=>decodeRectificationReceipt(photoMinimizationReceipt,requestId)).toThrow();
  expect(()=>decodePhotoMinimizationReceipt({...photoMinimizationReceipt,effect:'profile-rectification'},requestId)).toThrow();
});
async function setupPhotoMinimizationReceipt(page:Page){
  await setup(page);
  await page.route('**/api/v1/identity/privacy/requests/list',route=>route.fulfill({json:{
    items:[{...receipt,right:'erase',category:'profile'}],nextCursor:null}}));
  const section=page.getByRole('region',{name:'Derechos de privacidad'});
  await section.getByRole('button',{name:'Gestionar mi privacidad'}).click();
  await expect(section.getByRole('button',{name:'Consultar recibo de supresión de fotografía',exact:true})).toBeVisible();
  return section;
}
for(const viewport of sizes)test('C06 subject photo minimization receipt responsive '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const section=await setupPhotoMinimizationReceipt(page);let reads=0;
  await page.route('**/api/v1/identity/privacy/profile-photo-minimization/read',route=>{
    reads++;expect(route.request().postDataJSON()).toEqual({requestId});
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    return route.fulfill({json:photoMinimizationReceipt});
  });
  expect(reads).toBe(0);
  const button=section.getByRole('button',{name:'Consultar recibo de supresión de fotografía',exact:true});
  await button.focus();await button.press('Enter');
  const panel=section.getByRole('region',{name:'Recibo de supresión de fotografía'});
  await expect(panel.getByText('Fotografía retirada del perfil',{exact:true})).toBeVisible();
  await expect(panel.getByText(/ni el cierre de tu solicitud/)).toBeVisible();
  await expect(panel.getByText(/No acredita una purga de respaldos/)).toBeVisible();
  await capture(page,info,'privacy-photo-minimization-receipt-'+viewport.width);
  await panel.getByText('Ver referencia de supresión').click();
  await expect(panel.getByText(publicationId,{exact:true})).toBeVisible();
  await expect(panel.getByText(photoMinimizationReceipt.revision,{exact:true})).toBeVisible();
  expect(reads).toBe(1);
  const persisted=await page.evaluate(()=>JSON.stringify({...localStorage,...sessionStorage}));
  expect(persisted).not.toContain(publicationId);
  await capture(page,info,'privacy-photo-minimization-receipt-details-'+viewport.width);
  await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide')));
  await expect(panel).toHaveCount(0);
  await expect(section.getByRole('button',{name:'Consultar datos del perfil',exact:true})).toHaveCount(0);
});
test('C06 photo minimization receipt denial or malformed effect is neutral',async({page},info)=>{
  await page.setViewportSize(sizes[1]);const section=await setupPhotoMinimizationReceipt(page);
  for(const mode of ['denied','absent','malformed']){
    await page.route('**/api/v1/identity/privacy/profile-photo-minimization/read',route=>mode==='malformed'?
      route.fulfill({json:{...photoMinimizationReceipt,effect:'profile-access'}}):route.fulfill({status:mode==='denied'?401:404,body:''}));
    await section.getByRole('button',{name:'Consultar recibo de supresión de fotografía',exact:true}).click();
    await expect(section.getByText(/No hay un recibo de supresión de fotografía disponible/)).toBeVisible();
    await expect(section.getByText('Fotografía retirada del perfil',{exact:true})).toHaveCount(0);
    await capture(page,info,'privacy-photo-minimization-'+mode+'-390');
    await section.getByRole('button',{name:'Cerrar recibo de supresión de fotografía',exact:true}).click();
    await page.unroute('**/api/v1/identity/privacy/profile-photo-minimization/read');
  }
});
test('C06 late photo minimization response cannot reopen refreshed panel',async({page})=>{
  const section=await setupPhotoMinimizationReceipt(page);
  let release!:()=>void,finished!:()=>void;
  const wait=new Promise<void>(resolve=>{release=resolve;});
  const served=new Promise<void>(resolve=>{finished=resolve;});
  await page.route('**/api/v1/identity/privacy/profile-photo-minimization/read',async route=>{
    await wait;await route.fulfill({json:photoMinimizationReceipt});finished();
  });
  await section.getByRole('button',{name:'Consultar recibo de supresión de fotografía',exact:true}).click();
  await expect(section.getByText('Verificando el recibo protegido…')).toBeVisible();
  await page.route('**/api/v1/identity/privacy/requests/list',route=>route.fulfill({json:{items:[{...receipt,category:'identity'}],nextCursor:null}}));
  await section.getByRole('button',{name:'Actualizar solicitudes'}).click();
  await expect(section.getByRole('listitem').filter({hasText:'Eliminación'})).toBeVisible();
  release();await served;
  await expect(section.getByText('Fotografía retirada del perfil',{exact:true})).toHaveCount(0);
  await expect(section.getByRole('button',{name:'Consultar recibo de supresión de fotografía',exact:true})).toHaveCount(0);
});

test('C06 photo minimization pagehide invalidates delayed receipt for the same reopened request',async({page})=>{
  const section=await setupPhotoMinimizationReceipt(page);
  const endpoint='**/api/v1/identity/privacy/profile-photo-minimization/read';
  const fresh={...photoMinimizationReceipt,publicationId:'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee',revision:'9007199254740995'};
  let release!:()=>void,reads=0;
  const delayed=new Promise<void>(resolve=>{release=resolve;});
  await page.route(endpoint,async route=>{
    expect(route.request().postDataJSON()).toEqual({requestId});
    if(++reads===1){await delayed;await route.fulfill({json:photoMinimizationReceipt});}
    else await route.fulfill({json:fresh});
  });
  const button=section.getByRole('button',{name:'Consultar recibo de supresión de fotografía',exact:true});
  const panel=section.getByRole('region',{name:'Recibo de supresión de fotografía'});
  try{
    await button.click();
    await expect(panel.getByText('Verificando el recibo protegido…')).toBeVisible();
    await expect.poll(()=>reads).toBe(1);
    await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide')));
    await expect(panel).toHaveCount(0);
    await button.click();
    await expect(panel.getByText('Fotografía retirada del perfil',{exact:true})).toBeVisible();
    await panel.getByText('Ver referencia de supresión').click();
    await expect(panel.getByText(fresh.publicationId,{exact:true})).toBeVisible();
    await expect(panel.getByText(fresh.revision,{exact:true})).toBeVisible();
    const response=page.waitForResponse(r=>r.url().endsWith('/privacy/profile-photo-minimization/read'));
    release();
    const old=await response;
    expect(await old.finished()).toBeNull();
    expect(await old.json()).toEqual(photoMinimizationReceipt);
    // Let the delivered response and the following Angular render complete.
    await page.evaluate(()=>new Promise<void>(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve()))));
    await expect(panel.getByText(fresh.publicationId,{exact:true})).toBeVisible();
    await expect(panel.getByText(fresh.revision,{exact:true})).toBeVisible();
    await expect(panel.getByText(photoMinimizationReceipt.publicationId,{exact:true})).toHaveCount(0);
    await expect(panel.getByText(photoMinimizationReceipt.revision,{exact:true})).toHaveCount(0);
    expect(reads).toBe(2);
  }finally{release();}
});

const photoRestrictionReceipt={requestId,publicationId,revision:'9007199254740994',recordedAtUtc:new Date().toISOString(),
  status:'category-action-recorded',disposition:'pending',effect:'profile-photo-restriction'};
test('C06 photo restriction receipt decoder rejects cross-effect and invalid metadata',()=>{
  expect(decodePhotoRestrictionReceipt(photoRestrictionReceipt,requestId)).toEqual(photoRestrictionReceipt);
  expect(decodePhotoRestrictionReceipt(photoRestrictionReceipt,requestId,'9007199254740993').revision).toBe('9007199254740994');
  for(const change of [{effect:'profile-access'},{requestId:publicationId},{publicationId:requestId},
    {revision:'01'},{revision:'9223372036854775808'},{recordedAtUtc:'2026-02-30T00:00:00Z'},
    {recordedAtUtc:new Date(Date.now()+60000).toISOString()},{disposition:'closed'},{replacement:'private'}])
    expect(()=>decodePhotoRestrictionReceipt({...photoRestrictionReceipt,...change},requestId)).toThrow();
  expect(()=>decodePhotoRestrictionReceipt(photoRestrictionReceipt,requestId,'0')).toThrow();
  const {effect,...withoutEffect}=photoRestrictionReceipt;expect(effect).toBe('profile-photo-restriction');
  expect(()=>decodePhotoRestrictionReceipt(withoutEffect,requestId)).toThrow();
  expect(()=>decodeRectificationReceipt(photoRestrictionReceipt,requestId)).toThrow();
  expect(()=>decodePhotoMinimizationReceipt(photoRestrictionReceipt,requestId)).toThrow();
  expect(()=>decodePhotoRestrictionReceipt({...photoRestrictionReceipt,effect:'profile-rectification'},requestId)).toThrow();
});
async function setupPhotoRestrictionReceipt(page:Page){
  await setup(page);
  await page.route('**/api/v1/identity/privacy/requests/list',route=>route.fulfill({json:{
    items:[{...receipt,right:'object',category:'profile'}],nextCursor:null}}));
  const section=page.getByRole('region',{name:'Derechos de privacidad'});
  await section.getByRole('button',{name:'Gestionar mi privacidad'}).click();
  await expect(section.getByRole('button',{name:'Consultar recibo de oposición al uso de la fotografía',exact:true})).toBeVisible();
  return section;
}
for(const viewport of sizes)test('C06 subject photo restriction receipt responsive '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const section=await setupPhotoRestrictionReceipt(page);let reads=0;
  const addPhoto=page.getByRole('button',{name:'Añadir foto de perfil',exact:true});
  const restricted=page.getByRole('heading',{name:'Carga de fotografía restringida',exact:true});
  await expect(addPhoto).toBeVisible();await expect(restricted).toHaveCount(0);
  await page.route('**/api/v1/identity/privacy/profile-photo-restriction/read',route=>{
    reads++;expect(route.request().postDataJSON()).toEqual({requestId});
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    return route.fulfill({json:photoRestrictionReceipt});
  });
  expect(reads).toBe(0);
  const button=section.getByRole('button',{name:'Consultar recibo de oposición al uso de la fotografía',exact:true});
  await button.focus();await button.press('Enter');
  const panel=section.getByRole('region',{name:'Recibo de oposición al uso de la fotografía'});
  await expect(panel.getByText('Uso ordinario de fotografía restringido',{exact:true})).toBeVisible();
  await expect(panel.getByText(/ni cerrar tu solicitud/)).toBeVisible();
  await expect(panel.getByText(/no equivale a eliminar los datos conservados/)).toBeVisible();
  await expect(restricted).toBeVisible();
  await expect(addPhoto).toHaveCount(0);
  await expect(page.getByLabel('Foto de perfil (PNG, JPEG o WebP, hasta 2 MB)',{exact:true})).toHaveCount(0);
  await expect(page.getByRole('button',{name:'Editar perfil de mi empresa',exact:true})).toBeVisible();
  await capture(page,info,'privacy-photo-restriction-receipt-'+viewport.width);
  await panel.getByText('Ver referencia de oposición').click();
  await expect(panel.getByText(publicationId,{exact:true})).toBeVisible();
  await expect(panel.getByText(photoRestrictionReceipt.revision,{exact:true})).toBeVisible();
  expect(reads).toBe(1);
  const persisted=await page.evaluate(()=>JSON.stringify({...localStorage,...sessionStorage}));
  expect(persisted).not.toContain(publicationId);
  await capture(page,info,'privacy-photo-restriction-receipt-details-'+viewport.width);
  // Closing the receipt must not revive a forbidden upload in this same session.
  await section.getByRole('button',{name:'Cerrar recibo de oposición al uso de la fotografía',exact:true}).click();
  await expect(panel).toHaveCount(0);
  await expect(restricted).toBeVisible();await expect(addPhoto).toHaveCount(0);
  await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide')));
  await expect(panel).toHaveCount(0);
  await expect(section.getByRole('button',{name:'Consultar datos del perfil',exact:true})).toHaveCount(0);
});
test('C06 photo restriction receipt denial or malformed effect is neutral',async({page},info)=>{
  await page.setViewportSize(sizes[1]);const section=await setupPhotoRestrictionReceipt(page);
  for(const mode of ['denied','absent','malformed']){
    await page.route('**/api/v1/identity/privacy/profile-photo-restriction/read',route=>mode==='malformed'?
      route.fulfill({json:{...photoRestrictionReceipt,effect:'profile-access'}}):route.fulfill({status:mode==='denied'?401:404,body:''}));
    await section.getByRole('button',{name:'Consultar recibo de oposición al uso de la fotografía',exact:true}).click();
    await expect(section.getByText(/No hay un recibo de oposición al uso de la fotografía disponible/)).toBeVisible();
    await expect(section.getByText('Uso ordinario de fotografía restringido',{exact:true})).toHaveCount(0);
    await expect(page.getByRole('heading',{name:'Carga de fotografía restringida',exact:true})).toHaveCount(0);
    await expect(page.getByRole('button',{name:'Añadir foto de perfil',exact:true})).toBeVisible();
    await capture(page,info,'privacy-photo-restriction-'+mode+'-390');
    await section.getByRole('button',{name:'Cerrar recibo de oposición al uso de la fotografía',exact:true}).click();
    await page.unroute('**/api/v1/identity/privacy/profile-photo-restriction/read');
  }
});
test('C06 late photo restriction response cannot reopen refreshed panel',async({page})=>{
  const section=await setupPhotoRestrictionReceipt(page);
  let release!:()=>void,finished!:()=>void;
  const wait=new Promise<void>(resolve=>{release=resolve;});
  const served=new Promise<void>(resolve=>{finished=resolve;});
  await page.route('**/api/v1/identity/privacy/profile-photo-restriction/read',async route=>{
    await wait;await route.fulfill({json:photoRestrictionReceipt});finished();
  });
  await section.getByRole('button',{name:'Consultar recibo de oposición al uso de la fotografía',exact:true}).click();
  await expect(section.getByText('Verificando el recibo protegido…')).toBeVisible();
  await page.route('**/api/v1/identity/privacy/requests/list',route=>route.fulfill({json:{items:[{...receipt,category:'identity'}],nextCursor:null}}));
  await section.getByRole('button',{name:'Actualizar solicitudes'}).click();
  await expect(section.getByRole('listitem').filter({hasText:'Eliminación'})).toBeVisible();
  release();await served;
  await expect(section.getByText('Uso ordinario de fotografía restringido',{exact:true})).toHaveCount(0);
  await expect(section.getByRole('button',{name:'Consultar recibo de oposición al uso de la fotografía',exact:true})).toHaveCount(0);
  await expect(page.getByRole('heading',{name:'Carga de fotografía restringida',exact:true})).toHaveCount(0);
});

test('C06 photo restriction pagehide invalidates delayed receipt for the same reopened request',async({page})=>{
  const section=await setupPhotoRestrictionReceipt(page);
  const endpoint='**/api/v1/identity/privacy/profile-photo-restriction/read';
  const fresh={...photoRestrictionReceipt,publicationId:'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee',revision:'9007199254740995'};
  let release!:()=>void,reads=0;
  const delayed=new Promise<void>(resolve=>{release=resolve;});
  await page.route(endpoint,async route=>{
    expect(route.request().postDataJSON()).toEqual({requestId});
    if(++reads===1){await delayed;await route.fulfill({json:photoRestrictionReceipt});}
    else await route.fulfill({json:fresh});
  });
  const button=section.getByRole('button',{name:'Consultar recibo de oposición al uso de la fotografía',exact:true});
  const panel=section.getByRole('region',{name:'Recibo de oposición al uso de la fotografía'});
  try{
    await button.click();
    await expect(panel.getByText('Verificando el recibo protegido…')).toBeVisible();
    await expect.poll(()=>reads).toBe(1);
    await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide')));
    await expect(panel).toHaveCount(0);
    await button.click();
    await expect(panel.getByText('Uso ordinario de fotografía restringido',{exact:true})).toBeVisible();
    await panel.getByText('Ver referencia de oposición').click();
    await expect(panel.getByText(fresh.publicationId,{exact:true})).toBeVisible();
    await expect(panel.getByText(fresh.revision,{exact:true})).toBeVisible();
    const response=page.waitForResponse(r=>r.url().endsWith('/privacy/profile-photo-restriction/read'));
    release();
    const old=await response;
    expect(await old.finished()).toBeNull();
    expect(await old.json()).toEqual(photoRestrictionReceipt);
    // Let the delivered response and the following Angular render complete.
    await page.evaluate(()=>new Promise<void>(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve()))));
    await expect(panel.getByText(fresh.publicationId,{exact:true})).toBeVisible();
    await expect(panel.getByText(fresh.revision,{exact:true})).toBeVisible();
    await expect(panel.getByText(photoRestrictionReceipt.publicationId,{exact:true})).toHaveCount(0);
    await expect(panel.getByText(photoRestrictionReceipt.revision,{exact:true})).toHaveCount(0);
    expect(reads).toBe(2);
  }finally{release();}
});

function membershipProjection(){
  const now=Date.now();
  return {requestId,publicationId,revision:'9007199254740994',recordedAtUtc:new Date(now-1000).toISOString(),
    roleCode:'MEMBER',profileKind:1,grantedAtUtc:new Date(now-86400000).toISOString(),
    expiresAtUtc:new Date(now+86400000).toISOString(),changedAtUtc:new Date(now-3600000).toISOString(),
    accountCreatedAtUtc:new Date(now-172800000).toISOString(),mailboxVerifiedAtUtc:new Date(now-172000000).toISOString(),
    disposition:'pending',effect:'identity-membership-access'};
}
test('C06 membership access decoder rejects wrong subject effect metadata and expiration',()=>{
  const value=membershipProjection();
  expect(decodePrivacyIdentityMembershipAccess(value,requestId)).toEqual(value);
  for(const change of [{requestId:publicationId},{publicationId:requestId},{effect:'profile-access'},
    {roleCode:'<b>role</b>'},{profileKind:0},{profileKind:'1'},{revision:'01'},{disposition:'closed'},
    {expiresAtUtc:new Date(Date.now()-1000).toISOString()},{grantedAtUtc:'2026-02-30T00:00:00Z'},
    {password:'private'},{mailboxAddress:'private'}])
    expect(()=>decodePrivacyIdentityMembershipAccess({...value,...change},requestId)).toThrow();
});
async function setupMembershipAccess(page:Page){
  await setup(page);
  await page.route('**/api/v1/identity/privacy/requests/list',route=>route.fulfill({json:{
    items:[{...receipt,right:'access',category:'identity'}],nextCursor:null}}));
  const section=page.getByRole('region',{name:'Derechos de privacidad'});
  await section.getByRole('button',{name:'Gestionar mi privacidad'}).click();
  await expect(section.getByRole('button',{name:'Consultar datos de membresía',exact:true})).toBeVisible();
  return section;
}
for(const viewport of sizes)test('C06 subject membership access responsive '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const section=await setupMembershipAccess(page);const value=membershipProjection();let reads=0;
  await page.route('**/api/v1/identity/privacy/identity-membership-access/read',route=>{
    reads++;expect(route.request().postDataJSON()).toEqual({requestId});
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    return route.fulfill({json:value});
  });
  expect(reads).toBe(0);
  const button=section.getByRole('button',{name:'Consultar datos de membresía',exact:true});
  await button.focus();await button.press('Enter');
  const panel=section.getByRole('region',{name:'Respuesta de acceso a tu membresía'});
  await expect(panel.getByText('Miembro básico',{exact:true})).toBeVisible();
  await expect(panel.getByText('MEMBER',{exact:true})).toBeHidden();
  await expect(panel.getByText('Tipo de perfil (código registrado)',{exact:true})).toBeHidden();
  await expect(panel.getByText(/No constituyen una entrega integral/)).toBeVisible();
  await expect(panel.getByText('Vigencia hasta',{exact:true})).toBeVisible();
  await expect(panel.getByRole('img')).toHaveCount(0);
  await capture(page,info,'privacy-membership-access-'+viewport.width);
  await panel.getByText('Ver códigos y referencia de publicación',{exact:true}).click();
  await expect(panel.getByText('MEMBER',{exact:true})).toBeVisible();
  await expect(panel.getByText('Tipo de perfil (código registrado)',{exact:true})).toBeVisible();
  await expect(panel.getByText(String(value.profileKind),{exact:true})).toBeVisible();
  await expect(panel.getByText(publicationId,{exact:true})).toBeVisible();
  await expect(panel.getByText(value.revision,{exact:true})).toBeVisible();
  await capture(page,info,'privacy-membership-access-details-'+viewport.width);
  expect(reads).toBe(1);
  const persisted=await page.evaluate(()=>JSON.stringify({...localStorage,...sessionStorage}));
  expect(persisted).not.toContain(publicationId);
  await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide')));
  await expect(panel).toHaveCount(0);
});
test('C06 membership denied or malformed response is neutral',async({page},info)=>{
  const section=await setupMembershipAccess(page);
  const endpoint='**/api/v1/identity/privacy/identity-membership-access/read';
  for(const malformed of [false,true]){
    await page.route(endpoint,route=>malformed?route.fulfill({json:{...membershipProjection(),mailboxAddress:'private'}}):
      route.fulfill({status:401,body:''}));
    await section.getByRole('button',{name:'Consultar datos de membresía',exact:true}).click();
    const panel=section.getByRole('region',{name:'Respuesta de acceso a tu membresía'});
    await expect(panel.getByText(/No hay datos de membresía disponibles/)).toBeVisible();
    await expect(panel.getByText('MEMBER',{exact:true})).toHaveCount(0);
    await expect(panel.getByText('Miembro básico',{exact:true})).toHaveCount(0);
    await capture(page,info,'privacy-membership-access-'+(malformed?'malformed':'denied'));
    await section.getByRole('button',{name:'Cerrar datos de membresía',exact:true}).click();
    await page.unroute(endpoint);
  }
});


test('C06 membership labels remain presentation only',()=>{
  expect(privacyMembershipRoleLabel('MEMBER')).toBe('Miembro básico');
  expect(privacyMembershipRoleLabel('tenant-branch-manager')).toBe('Responsable de sucursal');
  expect(privacyMembershipRoleLabel('unregistered')).toBe('Rol registrado (consulta el código)');
  expect(privacyMembershipRoleLabel('<script>')).toBe('Rol registrado (consulta el código)');
});
