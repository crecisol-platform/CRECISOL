/** C06-11 browser presentation tests; synthetic wire, not live authorization.
 * Real MySQL/MFA HTTP is independently exercised by the .NET E2 suite.
 */
import { test, expect, type Page, type TestInfo } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import { decodeDelegationPage, decodeInspection, decodeOwnerRoleCatalog, decodeOwnerRoleReceipt, type OwnerRoleChoice } from '../src/app/identity/delegation-client.model';
const sizes=[{width:320,height:720},{width:390,height:844},{width:768,height:1024},{width:1024,height:768},{width:1440,height:900}];
const selector={branchId:'11111111-2222-4333-8444-555555555555',resourceId:'22222222-3333-4444-8555-666666666666',
  membershipId:'33333333-4444-4555-8666-777777777777',roleId:'44444444-5555-4666-8777-888888888888'};
const other={...selector,membershipId:'55555555-6666-4777-8888-999999999999'};
const rev=(canAssign:boolean,generation=canAssign?'0':'1')=>({roleCode:'tenant-staff',roleRevision:'1',membershipRevision:'9007199254740993',
  ceilingRevision:'1',grantRevision:generation,canAssign,canRevoke:!canAssign,
  maxExpiresAtUtc:canAssign?new Date(Date.now()+60*60_000).toISOString():null});
test('C06 inspection decodes only canonical bounded lifecycle revisions',()=>{
  for(const [command,version] of [[true,'0'],[true,'2'],[true,'9007199254740994'],
    [false,'1'],[false,'3'],[false,'9007199254740995']] as const)
    expect(decodeInspection(rev(command,version)).grantRevision).toBe(version);
  for(const [command,version] of [[true,'1'],[false,'0'],[false,'2'],[true,'00'],
    [true,'-2'],[true,'9223372036854775806'],[false,'9223372036854775807']] as const)
    expect(()=>decodeInspection(rev(command,version))).toThrow('delegation_invalid');
  expect(()=>decodeInspection({...rev(true),grantRevision:2})).toThrow('delegation_invalid');
});

test('C06 catalog decoder rejects continuation on incomplete pages',()=>{
  const nextCursor='A'.repeat(134)+'==';
  const row={...selector,inspection:rev(true)};
  expect(()=>decodeDelegationPage({items:[],nextCursor})).toThrow('delegation_invalid');
  expect(()=>decodeDelegationPage({items:[row],nextCursor})).toThrow('delegation_invalid');
  const items=Array.from({length:8},(_,n)=>({...row,membershipId:'33333333-4444-4555-8666-'+String(n+1).padStart(12,'0')}));
  expect(decodeDelegationPage({items,nextCursor}).items).toHaveLength(8);
  expect(decodeDelegationPage({items:[row],nextCursor:null}).nextCursor).toBeNull();
});

async function setup(page:Page,denied=false,confirmDenied=false,reissue=false){
  let phase=0;const writes: Array<Record<string,string>>=[];
  await page.route('**/api/v1/**',route=>route.fulfill({status:404,body:''}));
  await page.route('**/api/v1/identity/browser/restore',route=>route.fulfill({json:{
    csrfToken:'a'.repeat(64),expiresAtUtc:new Date(Date.now()+30*60_000).toISOString(),idleMinutes:30
  }}));
  await page.route('**/api/v1/identity/sessions/keepalive',route=>route.fulfill({json:{accepted:true}}));
  await page.route('**/api/v1/identity/delegation/catalog',route=>{
    if(denied)return route.fulfill({status:401,body:''});
    const body=route.request().postDataJSON();
    if(body.cursor==='start')return route.fulfill({json:{items:phase===0?
      [{...selector,inspection:rev(true,reissue?'2':'0')},{...other,inspection:rev(false,reissue?'3':'1')}]:[{...other,inspection:rev(false)}],nextCursor:null}});
    return route.fulfill({status:400,body:''});
  });
  await page.route('**/api/v1/identity/delegation/inspect',route=>{
    const body=route.request().postDataJSON();
    const assigning=body.membershipId===selector.membershipId;
    return route.fulfill({json:rev(assigning,reissue?(assigning?'2':'3'):(assigning?'0':'1'))});
  });
  await page.route('**/api/v1/identity/delegation/prepare',route=>{
    const body=route.request().postDataJSON();writes.push(body);
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    expect(body.membershipRevision).toBe('9007199254740993');
    expect(body).not.toHaveProperty('tenantId');expect(body).not.toHaveProperty('code');
    return route.fulfill({json:{challenge:'b'.repeat(64),expiresAtUtc:new Date(Date.now()+240_000).toISOString()}});
  });
  await page.route('**/api/v1/identity/delegation/confirm',route=>{
    const body=route.request().postDataJSON();writes.push(body);
    expect(body.challenge).toBe('b'.repeat(64));expect(body.code).toBe('123456');
    if(confirmDenied)return route.fulfill({status:401,body:''});
    phase=1;return route.fulfill({json:{accepted:true}});
  });
  await page.goto('/cuenta?vista=administracion');
  await expect(page.getByRole('navigation',{name:'Mi cuenta'})).toBeVisible();
  return writes;
}
async function capture(page:Page,info:TestInfo,name:string){
  const overflow=await page.evaluate(()=>document.documentElement.scrollWidth-document.documentElement.clientWidth);
  expect(overflow).toBeLessThanOrEqual(2);
  const axe=await new AxeBuilder({page}).analyze();
  expect(axe.violations.filter(v=>v.impact==='critical'||v.impact==='serious')).toEqual([]);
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
for(const viewport of sizes)test('C06 editor visual and secure interaction '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const writes=await setup(page);
  const section=page.getByRole('region',{name:'Administración de permisos'});
  await expect(section).toBeVisible();await section.getByRole('button',{name:'Gestionar permisos'}).click();
  await expect(section.getByRole('list',{name:'Candidatos autorizados'}).getByRole('listitem')).toHaveCount(2);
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
  await capture(page,info,'catalog-'+viewport.width);
  await section.getByRole('button',{name:/Revisar concesión/}).click();
  const dialog=page.getByRole('dialog',{name:'Revisión de permiso'});
  await expect(dialog).toBeVisible();await expect(dialog.getByText(selector.membershipId,{exact:true})).toBeVisible();
  await capture(page,info,'review-'+viewport.width);
  await dialog.getByLabel('Motivo de la operación').fill('Finalidad sintética autorizada');
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await expect(dialog.getByLabel('Código de seis dígitos')).toBeVisible();
  await expectMfaInsideContent(page,'Revisión de permiso','Confirmar concesión');
  const scope=dialog.locator('.delegation-confirm-scope');
  await expect(scope).not.toHaveAttribute('open','');
  await expect(scope.getByText(selector.membershipId,{exact:true})).toBeHidden();
  await capture(page,info,'mfa-'+viewport.width);
  await scope.locator('summary').click();
  await expect(scope.getByText(selector.branchId,{exact:true})).toBeVisible();
  await expect(scope.getByText(selector.resourceId,{exact:true})).toBeVisible();
  await expect(scope.getByText(selector.membershipId,{exact:true})).toBeVisible();
  await scope.locator('summary').click();
  await expect(scope.getByText(selector.membershipId,{exact:true})).toBeHidden();
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Confirmar concesión'}).click();
  await expect(dialog).not.toBeVisible();
  await expect(section.getByRole('status').filter({hasText:'Permiso registrado por el servidor.'})).toBeVisible();
  expect(writes).toHaveLength(2);expect(writes[1]).toEqual({...writes[0],challenge:'b'.repeat(64),code:'123456'});
  expect(await page.evaluate(()=>JSON.stringify({...localStorage,...sessionStorage}))).not.toContain('b'.repeat(64));
  await capture(page,info,'success-'+viewport.width);
});
test('C06 denied feature exposes no catalog or actions',async({page})=>{
  await setup(page,true);
  await expect(page.getByRole('region',{name:'Administración de permisos'})).toHaveCount(0);
});
test('C06 failed MFA clears challenge and prior authorized candidates',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});await setup(page,false,true);
  const section=page.getByRole('region',{name:'Administración de permisos'});
  await section.getByRole('button',{name:'Gestionar permisos'}).click();
  await section.getByRole('button',{name:/Revisar revocación/}).click();
  const dialog=page.getByRole('dialog',{name:'Revisión de permiso'});
  await dialog.getByLabel('Motivo de la operación').fill('Revocación sintética autorizada');
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Confirmar revocación'}).click();
  await expect(dialog.getByText('No se pudo confirmar el resultado.',{exact:false})).toHaveCount(1);
  await expect(dialog.getByText('No se pudo confirmar el resultado.',{exact:false})).toBeVisible();
  await expect(dialog.getByLabel('Código de seis dígitos')).toHaveCount(0);
  await capture(page,info,'denial-390');
  await dialog.getByRole('button',{name:'Cerrar ventana'}).click();
  await expect(section.getByRole('list',{name:'Candidatos autorizados'})).toHaveCount(0);
  await expect(section.getByText('Catálogo no disponible')).toBeVisible();
});

test('C06 new grant after revocation keeps exact terminal revision and distinct user explanation',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});const writes=await setup(page,false,false,true);
  const section=page.getByRole('region',{name:'Administración de permisos'});
  await section.getByRole('button',{name:'Gestionar permisos'}).click();
  await expect(section.getByText('Nuevo otorgamiento disponible')).toBeVisible();
  await section.getByRole('button',{name:/Revisar concesión/}).click();
  const dialog=page.getByRole('dialog',{name:'Revisión de permiso'});
  await expect(dialog.getByText('Se registrará un permiso nuevo.',{exact:false})).toBeVisible();
  await capture(page,info,'reissue-review-390');
  await dialog.getByLabel('Motivo de la operación').fill('Nuevo otorgamiento sintético');
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Confirmar concesión'}).click();
  await expect(dialog).not.toBeVisible();
  expect(writes).toHaveLength(2);
  expect(writes[0].grantRevision).toBe('2');expect(writes[0].command).toBe('assign');
  expect(writes[1]).toEqual({...writes[0],challenge:'b'.repeat(64),code:'123456'});
});
test('C06 later revocation preserves revision three in both requests',async({page})=>{
  const writes=await setup(page,false,false,true);
  const section=page.getByRole('region',{name:'Administración de permisos'});
  await section.getByRole('button',{name:'Gestionar permisos'}).click();
  await section.getByRole('button',{name:/Revisar revocación/}).click();
  const dialog=page.getByRole('dialog',{name:'Revisión de permiso'});
  await dialog.getByLabel('Motivo de la operación').fill('Revocación de la nueva generación');
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Confirmar revocación'}).click();
  await expect(dialog).not.toBeVisible();
  expect(writes).toHaveLength(2);expect(writes[0].grantRevision).toBe('3');
  expect(writes[0].command).toBe('revoke');expect(writes[1].grantRevision).toBe('3');
});


// Separate owner role workflow. Mocked transport proves presentation only;
// E2 exercises the real authenticated MySQL and MFA implementation.
const ownerChoice:OwnerRoleChoice={
  authorityId:'91000000-1111-4111-8111-111111111111',
  approvalReference:'96000000-1111-4111-8111-111111111111',
  authorityRevision:'1',entitlementRevision:'9007199254740993',
  roleId:'66000000-1111-4111-8111-111111111111',
  roleCode:'tenant-viewer',command:'create',expectedRevision:'0'
};
const ownerRetire:OwnerRoleChoice={...ownerChoice,roleId:'61000000-1111-4111-8111-111111111111',
  roleCode:'tenant-staff',command:'retire',expectedRevision:'1'};
test('C06 owner role decoder accepts exact intents and rejects malformed catalog or receipt',()=>{
  expect(decodeOwnerRoleCatalog({items:[ownerChoice,ownerRetire]})).toHaveLength(2);
  expect(decodeOwnerRoleCatalog({items:[]})).toHaveLength(0);
  for(const items of [[ownerChoice,ownerChoice],[ownerChoice,{...ownerRetire,roleId:ownerChoice.roleId.toUpperCase()}],
    [{...ownerChoice,roleCode:'tenant-owner'}],[{...ownerChoice,expectedRevision:'1'}],
    [{...ownerChoice,entitlementRevision:'01'}],[{...ownerChoice,entitlementRevision:'9223372036854775808'}],
    [{...ownerChoice,authorityId:ownerChoice.approvalReference}],[{...ownerChoice,tenantId:selector.branchId}],
    [{...ownerChoice,roleId:'00000000-0000-0000-0000-000000000000'}]])
    expect(()=>decodeOwnerRoleCatalog({items})).toThrow('delegation_invalid');
  expect(()=>decodeOwnerRoleReceipt({roleId:ownerChoice.roleId,revision:'1',status:'created'},ownerChoice)).not.toThrow();
  for(const value of [{roleId:ownerRetire.roleId,revision:'1',status:'created'},
    {roleId:ownerChoice.roleId,revision:'2',status:'retired'},
    {roleId:ownerChoice.roleId,revision:'1',status:'created',secret:'unexpected'}])
    expect(()=>decodeOwnerRoleReceipt(value,ownerChoice)).toThrow('delegation_invalid');
});

async function setupOwner(page:Page,mode:'ok'|'denied'|'malformed'|'confirm-denied'='ok'){
  let choices:readonly OwnerRoleChoice[]=[ownerChoice,ownerRetire];
  const writes:Array<Record<string,string>>=[];
  await page.route('**/api/v1/**',route=>route.fulfill({status:404,body:''}));
  await page.route('**/api/v1/identity/browser/restore',route=>route.fulfill({json:{
    csrfToken:'a'.repeat(64),expiresAtUtc:new Date(Date.now()+30*60_000).toISOString(),idleMinutes:30
  }}));
  await page.route('**/api/v1/identity/sessions/keepalive',route=>route.fulfill({json:{accepted:true}}));
  await page.route('**/api/v1/identity/owner/roles/catalog',route=>{
    expect(route.request().postDataJSON()).toEqual({});
    if(mode==='denied')return route.fulfill({status:401,body:''});
    return route.fulfill({json:{items:mode==='malformed'?[{...ownerChoice,roleCode:'tenant-owner'}]:choices}});
  });
  await page.route('**/api/v1/identity/owner/roles/prepare',route=>{
    const body=route.request().postDataJSON();writes.push(body);
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    expect(choices).toContainEqual(body);
    return route.fulfill({json:{challenge:'c'.repeat(64),expiresAtUtc:new Date(Date.now()+240_000).toISOString()}});
  });
  await page.route('**/api/v1/identity/owner/roles/confirm',route=>{
    const body=route.request().postDataJSON();writes.push(body);
    expect(body).toEqual({...writes[writes.length-2],challenge:'c'.repeat(64),code:'123456'});
    if(mode==='confirm-denied')return route.fulfill({status:401,body:''});
    choices=choices.flatMap(c=>c.roleId!==body.roleId?[c]:c.command==='create'?[{...c,command:'retire' as const,expectedRevision:'1' as const}]:[]);
    return route.fulfill({json:{roleId:body.roleId,revision:body.command==='create'?'1':'2',
      status:body.command==='create'?'created':'retired'}});
  });
  await page.goto('/cuenta?vista=administracion');
  await expect(page.getByRole('navigation',{name:'Mi cuenta'})).toBeVisible();
  return writes;
}
for(const viewport of sizes)test('C06 owner roles accessible secure workflow '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const writes=await setupOwner(page);
  const section=page.getByRole('region',{name:'Administración de roles'});
  await expect(section).toBeVisible();
  await section.getByRole('button',{name:'Gestionar roles'}).click();
  await expect(section.getByRole('list',{name:'Roles autorizados'}).getByRole('listitem')).toHaveCount(2);
  const ratio=await section.evaluate(el=>{
    const grid=el.closest('.identity-workspace');if(!grid)return 0;
    const style=getComputedStyle(grid);
    const available=grid.clientWidth-parseFloat(style.paddingLeft)-parseFloat(style.paddingRight);
    return available>0?el.getBoundingClientRect().width/available:0;
  });
  expect(ratio).toBeGreaterThanOrEqual(.95);
  await expect(section).not.toContainText(ownerChoice.authorityId);
  await expect(section).not.toContainText(ownerChoice.approvalReference);
  await expect(section).not.toContainText(ownerChoice.roleId);
  await capture(page,info,'owner-role-catalog-'+viewport.width);
  await section.getByRole('button',{name:'Revisar registro de Consulta'}).click();
  const dialog=page.getByRole('dialog',{name:'Revisión de rol'});
  await expect(dialog).toBeVisible();
  await expect(dialog.getByText('El registro no asigna permisos', {exact:false})).toBeVisible();
  await capture(page,info,'owner-role-review-'+viewport.width);
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await expect(dialog.getByLabel('Código de seis dígitos')).toBeVisible();
  await expectMfaInsideContent(page,'Revisión de rol','Confirmar registro');
  await capture(page,info,'owner-role-mfa-'+viewport.width);
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Confirmar registro'}).click();
  await expect(dialog).not.toBeVisible();
  await expect(section.getByText('Rol registrado por el servidor.',{exact:true})).toBeVisible();
  await expect(section.getByRole('button',{name:'Revisar retiro de Consulta'})).toBeVisible();
  await expect(section.getByText('Acciones disponibles',{exact:true})).toBeFocused();
  expect(writes).toEqual([ownerChoice,{...ownerChoice,challenge:'c'.repeat(64),code:'123456'}]);
  const stored=await page.evaluate(()=>JSON.stringify({...localStorage,...sessionStorage}));
  expect(stored).not.toContain(ownerChoice.approvalReference);expect(stored).not.toContain('c'.repeat(64));
  await capture(page,info,'owner-role-success-'+viewport.width);
});
test('C06 owner retirement warns about terminal change and clears failed MFA',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});const writes=await setupOwner(page,'confirm-denied');
  const section=page.getByRole('region',{name:'Administración de roles'});
  await section.getByRole('button',{name:'Gestionar roles'}).click();
  await section.getByRole('button',{name:'Revisar retiro de Colaborador'}).click();
  const dialog=page.getByRole('dialog',{name:'Revisión de rol'});
  await expect(dialog.getByText('El retiro es definitivo.',{exact:false})).toBeVisible();
  await capture(page,info,'owner-role-retire-review-390');
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await expectMfaInsideContent(page,'Revisión de rol','Confirmar retiro');
  await capture(page,info,'owner-role-retire-mfa-390');
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Confirmar retiro'}).click();
  await expect(dialog.getByText('No se pudo confirmar el resultado.',{exact:false})).toBeVisible();
  await expect(dialog.getByLabel('Código de seis dígitos')).toHaveCount(0);
  await capture(page,info,'owner-role-denial-390');
  await dialog.getByRole('button',{name:'Cerrar ventana'}).click();
  await expect(section.getByRole('list',{name:'Roles autorizados'})).toHaveCount(0);
  await expect(section.getByText('Roles no disponibles',{exact:true})).toBeVisible();
  await expect(section.getByText('Acciones disponibles',{exact:true})).toBeFocused();
  expect(writes).toEqual([ownerRetire,{...ownerRetire,challenge:'c'.repeat(64),code:'123456'}]);
});
for(const mode of ['denied','malformed'] as const)test('C06 owner role feature is hidden when '+mode,async({page})=>{
  const received=page.waitForResponse(r=>r.url().endsWith('/owner/roles/catalog'));
  await setupOwner(page,mode);await received;
  await expect(page.getByRole('region',{name:'Administración de roles'})).toHaveCount(0);
});
test('C06 canceling role confirmation never repeats MFA or retains the challenge',async({page})=>{
  const writes=await setupOwner(page);
  const section=page.getByRole('region',{name:'Administración de roles'});
  await section.getByRole('button',{name:'Gestionar roles'}).click();
  await section.getByRole('button',{name:'Revisar registro de Consulta'}).click();
  const dialog=page.getByRole('dialog',{name:'Revisión de rol'});
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await expect(dialog.getByLabel('Código de seis dígitos')).toBeVisible();
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Cerrar ventana'}).click();
  await section.getByRole('button',{name:'Revisar retiro de Colaborador'}).click();
  await expect(dialog.getByLabel('Código de seis dígitos')).toHaveCount(0);
  expect(writes).toEqual([ownerChoice]);
});

test('C06 successful terminal role retirement restores focus and never offers the retired role',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});const writes=await setupOwner(page);
  const section=page.getByRole('region',{name:'Administración de roles'});
  await section.getByRole('button',{name:'Gestionar roles'}).click();
  await section.getByRole('button',{name:'Revisar retiro de Colaborador'}).click();
  const dialog=page.getByRole('dialog',{name:'Revisión de rol'});
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Confirmar retiro'}).click();
  await expect(dialog).not.toBeVisible();
  await expect(section.getByText('Retiro registrado por el servidor.',{exact:true})).toBeVisible();
  await expect(section.getByRole('list',{name:'Roles autorizados'}).getByRole('listitem')).toHaveCount(1);
  await expect(section.getByRole('button',{name:'Revisar retiro de Colaborador'})).toHaveCount(0);
  await expect(section.getByText('Acciones disponibles',{exact:true})).toBeFocused();
  expect(writes).toEqual([ownerRetire,{...ownerRetire,challenge:'c'.repeat(64),code:'123456'}]);
  await capture(page,info,'owner-role-retire-success-390');
});
