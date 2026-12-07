/** C06-11 browser presentation tests; synthetic wire, not live authorization.
 * Real MySQL/MFA HTTP is independently exercised by the .NET E2 suite.
 */
import { type Locator, test, expect, type Page, type TestInfo } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import { decodeDelegationPage, decodeInspection, decodeDelegationChallenge, decodeOwnerRoleCatalog, decodeOwnerRoleReceipt, type OwnerRoleChoice, decodeOwnerCeilingPage, decodeOwnerCeilingReceipt, narrowOwnerCeiling, delegationExpiry, type OwnerCeilingChoice } from '../src/app/identity/delegation-client.model';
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
  const reviewContent=dialog.getByRole('region',{name:'Contenido de la operación'});
  const reason=dialog.getByLabel('Motivo de la operación');
  const prepare=dialog.getByRole('button',{name:'Preparar confirmación',exact:true});
  const withinReview=async(field:Locator)=>{
    const frame=await reviewContent.boundingBox();
    const box=await field.boundingBox();
    return !!frame&&!!box&&box.x>=frame.x-1&&box.y>=frame.y-1&&
      box.x+box.width<=frame.x+frame.width+1&&box.y+box.height<=frame.y+frame.height+1;
  };
  // Desktop: inspect the initial viewport, before a click can auto-scroll.
  if(viewport.width>=1024){
    await reviewContent.evaluate(element=>{element.scrollTop=0;});
    const delegationReviewFields=[
      ...[selector.branchId,selector.resourceId,selector.membershipId].map(id=>dialog.getByText(id,{exact:true})),
      dialog.getByLabel('Vigencia solicitada'),reason,prepare
    ];
    await expect.poll(async()=>{
      for(const field of delegationReviewFields)if(!await withinReview(field))return false;
      return (await reviewContent.evaluate(element=>element.scrollTop))===0;
    }).toBe(true);
  }
  await capture(page,info,'review-'+viewport.width);
  await reason.fill('Finalidad sintética autorizada');
  await reason.focus();
  await page.keyboard.press('Tab');
  await expect(prepare).toBeFocused();
  await expect.poll(async()=>{
    const button=await prepare.boundingBox();
    return !!button&&button.height>=43&&await withinReview(prepare);
  }).toBe(true);
  expect(writes).toHaveLength(0);
  await page.keyboard.press('Enter');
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
  const customChoice:OwnerRoleChoice={...ownerChoice,roleId:'69000000-1111-4111-8111-111111111111',roleCode:'tenant-custom-operaciones'};
  let choices:readonly OwnerRoleChoice[]=[ownerChoice,ownerRetire,customChoice];
  const writes:Array<Record<string,string>>=[];
  await page.route('**/api/v1/**',route=>route.fulfill({status:404,body:''}));
  await page.route('**/api/v1/identity/browser/restore',route=>route.fulfill({json:{
    csrfToken:'a'.repeat(64),expiresAtUtc:new Date(Date.now()+30*60_000).toISOString(),idleMinutes:30
  }}));
  await page.route('**/api/v1/identity/sessions/keepalive',route=>route.fulfill({json:{accepted:true}}));
  await page.route('**/api/v1/identity/owner/roles/catalog',route=>{
    const body=route.request().postDataJSON();
    const custom=Object.hasOwn(body,'roleCode');
    expect(body).toEqual(custom?{roleCode:'tenant-custom-operaciones'}:{});
    if(mode==='denied')return route.fulfill({status:401,body:''});
    const visible=custom?choices.filter(c=>c.roleCode===body.roleCode):choices.filter(c=>!c.roleCode.startsWith('tenant-custom-'));
    return route.fulfill({json:{items:mode==='malformed'?[{...ownerChoice,roleCode:'tenant-owner'}]:visible}});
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


// Ceiling catalog projection and editor. Synthetic browser transport only;
// the separate E2 fixture exercises actual MySQL authorization and MFA.
function ceilingOffer():OwnerCeilingChoice{
  return {authorityId:ownerChoice.authorityId,approvalReference:ownerChoice.approvalReference,
    authorityRevision:'1',entitlementRevision:ownerChoice.entitlementRevision,
    command:'issue',expectedRevision:'0',branchId:selector.branchId,resourceId:selector.resourceId,
    membershipId:selector.membershipId,membershipRevision:'1',accountRevision:'1',mayAssign:'true',mayRevoke:'true',
    expiresAtUtc:delegationExpiry(Date.now()+25*60_000),rootApprovalReference:'9a000000-1111-4111-8111-111111111111',
    sourceGrantId:'9c000000-1111-4111-8111-111111111111',sourceRevision:'1',priorIssueEventId:'none'};
}
function ceilingWithdrawal(offer:OwnerCeilingChoice):OwnerCeilingChoice{
  return {...offer,authorityId:ownerRetire.roleId,approvalReference:ownerRetire.approvalReference,
    command:'revoke',expectedRevision:'1',mayAssign:'false',mayRevoke:'false',expiresAtUtc:'none',
    rootApprovalReference:'none',sourceGrantId:'none',sourceRevision:'0',priorIssueEventId:ownerChoice.roleId};
}
test('C06 owner ceiling strict page, revision, capability, expiry and receipt decoding',()=>{
  const offer=ceilingOffer(),withdrawal=ceilingWithdrawal(offer);
  expect(decodeOwnerCeilingPage({items:[offer],nextCursor:null}).items[0]).toEqual(offer);
  expect(decodeOwnerCeilingPage({items:[withdrawal],nextCursor:null}).items[0]).toEqual(withdrawal);
  expect(decodeOwnerCeilingPage({items:[],nextCursor:null}).items).toHaveLength(0);
  for(const items of [[offer,withdrawal],[offer,{...offer,membershipId:offer.membershipId.toUpperCase()}],
    [{...offer,authorityId:offer.approvalReference}],[{...offer,branchId:'bad'}],[{...offer,accountRevision:'0'}],
    [{...offer,membershipRevision:'01'}],[{...offer,entitlementRevision:'9223372036854775808'}],
    [{...offer,mayAssign:'false',mayRevoke:'false'}],[{...offer,mayRevoke:true}],
    [{...offer,expiresAtUtc:delegationExpiry(Date.now()-60_000)}],[{...offer,expiresAtUtc:new Date().toISOString()}],
    [{...offer,sourceGrantId:'none'}],[{...offer,sourceRevision:'0'}],[{...offer,priorIssueEventId:offer.branchId}],
    [{...offer,expectedRevision:'1'}],[{...withdrawal,rootApprovalReference:offer.rootApprovalReference}],
    [{...withdrawal,mayAssign:'true'}],[{...withdrawal,priorIssueEventId:'none'}],[{...offer,secret:'not-public'}]])
    expect(()=>decodeOwnerCeilingPage({items,nextCursor:null})).toThrow('delegation_invalid');
  expect(()=>decodeOwnerCeilingPage({items:[offer],nextCursor:'A'.repeat(112)})).toThrow('delegation_invalid');
  const pageItems=Array.from({length:8},(_,n)=>({...offer,membershipId:'33333333-4444-4555-8666-'+String(n+1).padStart(12,'0')}));
  expect(decodeOwnerCeilingPage({items:pageItems,nextCursor:'A'.repeat(112)}).items).toHaveLength(8);
  expect(()=>decodeOwnerCeilingPage({items:pageItems,nextCursor:'!'.repeat(112)})).toThrow('delegation_invalid');
  expect(()=>decodeOwnerCeilingPage({items:[...pageItems,offer],nextCursor:null})).toThrow('delegation_invalid');
  const restricted=narrowOwnerCeiling(offer,true,false,60);
  expect(restricted.mayRevoke).toBe('false');
  expect(Date.parse(restricted.expiresAtUtc)).toBeLessThanOrEqual(Date.parse(offer.expiresAtUtc));
  expect(()=>narrowOwnerCeiling({...offer,mayRevoke:'false'},true,true,5)).toThrow('delegation_invalid');
  expect(()=>narrowOwnerCeiling(offer,false,false,5)).toThrow('delegation_invalid');
  expect(()=>narrowOwnerCeiling(offer,true,true,120)).toThrow('delegation_invalid');
  expect(narrowOwnerCeiling(withdrawal,true,true,60)).toEqual(withdrawal);
  expect(decodeOwnerCeilingReceipt({eventId:ownerChoice.roleId,revision:'1',status:'issued'},offer)).toBeUndefined();
  expect(decodeOwnerCeilingReceipt({eventId:ownerChoice.roleId,revision:'2',status:'revoked'},withdrawal)).toBeUndefined();
  for(const receipt of [{eventId:'bad',revision:'1',status:'issued'},{eventId:ownerChoice.roleId,revision:'2',status:'issued'},
    {eventId:ownerChoice.roleId,revision:'1',status:'revoked'},{eventId:ownerChoice.roleId,revision:'1',status:'issued',data:'not-public'}])
    expect(()=>decodeOwnerCeilingReceipt(receipt,offer)).toThrow('delegation_invalid');
});
test('C06 delegation rejects non-string roles and calendar normalization across all expiry projections',()=>{
  const originalNow=Date.now;
  Date.now=()=>Date.parse('2028-02-29T23:58:00Z');
  try{
    const inspection=rev(true),offer=ceilingOffer(),challenge='a'.repeat(64);
    expect(()=>decodeInspection({...inspection,roleCode:['tenant-staff']})).toThrow('delegation_invalid');
    for(const expiresAtUtc of ['2028-02-30T00:01:00Z','2028-02-29T24:00:00Z']){
      expect(()=>decodeInspection({...inspection,maxExpiresAtUtc:expiresAtUtc})).toThrow('delegation_invalid');
      expect(()=>decodeDelegationChallenge({challenge,expiresAtUtc})).toThrow('delegation_invalid');
      const precise=expiresAtUtc.replace(/Z$/,'.0000000+00:00');
      expect(()=>decodeOwnerCeilingPage({items:[{...offer,expiresAtUtc:precise}],nextCursor:null})).toThrow('delegation_invalid');
    }
    expect(decodeInspection(inspection)).toEqual(inspection);
    expect(decodeDelegationChallenge({challenge,expiresAtUtc:'2028-03-01T00:01:00Z'}).challenge).toBe(challenge);
    expect(decodeOwnerCeilingPage({items:[offer],nextCursor:null}).items[0]).toEqual(offer);
  }finally{Date.now=originalNow;}
});
async function setupCeiling(page:Page,mode:'ok'|'denied'|'malformed'|'confirm-denied'|'revoke'|'paginated'|'assign-only'='ok'){
  const offer=ceilingOffer();
  let choices:OwnerCeilingChoice[]=mode==='revoke'?[ceilingWithdrawal(offer)]:mode==='assign-only'?[{...offer,mayRevoke:'false'}]:[offer];
  if(mode==='paginated')choices=Array.from({length:9},(_,n)=>({...offer,membershipId:'33333333-4444-4555-8666-'+String(n+1).padStart(12,'0')}));
  const writes:Array<Record<string,string>>=[],reads:string[]=[];
  const continuation='A'.repeat(112);
  await page.route('**/api/v1/**',route=>route.fulfill({status:404,body:''}));
  await page.route('**/api/v1/identity/browser/restore',route=>route.fulfill({json:{
    csrfToken:'a'.repeat(64),expiresAtUtc:new Date(Date.now()+30*60_000).toISOString(),idleMinutes:30
  }}));
  await page.route('**/api/v1/identity/sessions/keepalive',route=>route.fulfill({json:{accepted:true}}));
  await page.route('**/api/v1/identity/owner/ceilings/catalog',route=>{
    const cursor=route.request().postDataJSON().cursor;
    expect(route.request().postDataJSON()).toEqual({cursor});
    reads.push(cursor);
    if(mode==='denied')return route.fulfill({status:401,body:''});
    expect(['start',continuation]).toContain(cursor);
    return route.fulfill({json:{
      items:mode==='malformed'?[{...offer,mayAssign:'false',mayRevoke:'false'}]:
        cursor==='start'?choices.slice(0,8):choices.slice(8),
      nextCursor:cursor==='start'&&choices.length>8?continuation:null
    }});
  });
  await page.route('**/api/v1/identity/owner/ceilings/prepare',route=>{
    const body=route.request().postDataJSON();writes.push(body);
    expect(route.request().headers()['x-crecisol-csrf']).toBe('a'.repeat(64));
    const choice=choices.find(c=>c.membershipId===body.membershipId);
    expect(choice).toBeDefined();
    expect(Object.keys(body).sort()).toEqual(Object.keys(choice!).sort());
    if(choice!.command==='issue'){
      expect({...body,mayAssign:choice!.mayAssign,mayRevoke:choice!.mayRevoke,expiresAtUtc:choice!.expiresAtUtc}).toEqual(choice);
      expect(body.mayAssign==='true'||body.mayRevoke==='true').toBeTruthy();
      expect(body.mayAssign!=='true'||choice!.mayAssign==='true').toBeTruthy();
      expect(body.mayRevoke!=='true'||choice!.mayRevoke==='true').toBeTruthy();
      expect(Date.parse(body.expiresAtUtc)).toBeLessThanOrEqual(Date.parse(choice!.expiresAtUtc));
      expect(Date.parse(body.expiresAtUtc)).toBeGreaterThan(Date.now());
    }else expect(body).toEqual(choice);
    return route.fulfill({json:{challenge:'d'.repeat(64),expiresAtUtc:new Date(Date.now()+240_000).toISOString()}});
  });
  await page.route('**/api/v1/identity/owner/ceilings/confirm',route=>{
    const body=route.request().postDataJSON();writes.push(body);
    expect(body).toEqual({...writes[writes.length-2],challenge:'d'.repeat(64),code:'123456'});
    if(mode==='confirm-denied')return route.fulfill({status:401,body:''});
    choices=choices.flatMap(c=>c.membershipId!==body.membershipId?[c]:c.command==='issue'?[ceilingWithdrawal(c)]:[]);
    return route.fulfill({json:{eventId:ownerChoice.roleId,revision:body.command==='issue'?'1':'2',
      status:body.command==='issue'?'issued':'revoked'}});
  });
  await page.goto('/cuenta?vista=administracion');
  await expect(page.getByRole('navigation',{name:'Mi cuenta'})).toBeVisible();
  return {writes,reads,offer};
}
for(const viewport of sizes)test('C06 owner ceiling bounded issue and responsive MFA '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const {writes,offer}=await setupCeiling(page);
  const section=page.getByRole('region',{name:'Límites de delegación'});
  await expect(section).toBeVisible();
  await section.getByRole('button',{name:'Gestionar límites'}).click();
  await expect(section.getByRole('list',{name:'Límites autorizados'}).getByRole('listitem')).toHaveCount(1);
  await expect(section).not.toContainText(offer.authorityId);
  await expect(section).not.toContainText(offer.approvalReference);
  await expect(section).not.toContainText(offer.rootApprovalReference);
  await expect(section).not.toContainText(offer.sourceGrantId);
  await capture(page,info,'owner-ceiling-catalog-'+viewport.width);
  await section.getByRole('button',{name:/Revisar límite/}).click();
  const dialog=page.getByRole('dialog',{name:'Revisión del límite'});
  await expect(dialog).toBeVisible();
  await expect(dialog.getByText(offer.membershipId,{exact:true})).toBeVisible();
  await expect(dialog.getByRole('checkbox',{name:'Conceder permisos de consulta'})).not.toBeChecked();
  await expect(dialog.getByRole('checkbox',{name:'Revocar permisos de consulta'})).not.toBeChecked();
  await dialog.getByRole('checkbox',{name:'Conceder permisos de consulta'}).check();
  await dialog.getByLabel('Vigencia solicitada').selectOption('60');
  // Keep both the actual selection layout and the keyboard-reachable action.
  // All three exact identifiers remain in the document; no clipped fake
  // footer or hidden authorization precondition is used to improve the image.
  for(const id of [offer.branchId,offer.resourceId,offer.membershipId])
    await expect(dialog.getByText(id,{exact:true})).toBeVisible();
  const prepareAction=dialog.getByRole('button',{name:'Preparar confirmación',exact:true});
  const actionFullyVisible=async()=>{
    const frame=await dialog.getByRole('region',{name:'Contenido de la operación'}).boundingBox();
    const button=await prepareAction.boundingBox();
    return !!frame&&!!button&&button.height>=43&&button.x>=frame.x-1&&button.y>=frame.y-1&&
      button.x+button.width<=frame.x+frame.width+1&&button.y+button.height<=frame.y+frame.height+1;
  };
  // On tablet/desktop the initial review must fit without relying on Tab to scroll.
  if(viewport.width>=768){
    await dialog.getByRole('region',{name:'Contenido de la operación'}).evaluate(element=>{element.scrollTop=0;});
    await expect.poll(actionFullyVisible).toBe(true);
    // Before Tab or scrolling, the scope, faculties, duration and warning must fit.
    const content=dialog.getByRole('region',{name:'Contenido de la operación'});
    const reviewed=[
      ...[offer.branchId,offer.resourceId,offer.membershipId].map(id=>dialog.getByText(id,{exact:true})),
      dialog.getByRole('checkbox',{name:'Conceder permisos de consulta'}),
      dialog.getByRole('checkbox',{name:'Revocar permisos de consulta'}),
      dialog.getByLabel('Vigencia solicitada'),
      dialog.getByText('Conceder estas facultades no otorga acceso directo',{exact:false})
    ];
    await expect.poll(async()=>{
      const frame=await content.boundingBox();
      if(!frame)return false;
      for(const field of reviewed){
        const box=await field.boundingBox();
        if(!box||box.x<frame.x-1||box.y<frame.y-1||
          box.x+box.width>frame.x+frame.width+1||box.y+box.height>frame.y+frame.height+1)return false;
      }
      return (await content.evaluate(element=>element.scrollTop))===0;
    }).toBe(true);
    await expect.poll(async()=>{
      const close=await dialog.getByRole('button',{name:'Cerrar ventana'}).boundingBox();
      return !!close&&close.width>=43&&close.height>=43;
    }).toBe(true);
  }
  await capture(page,info,'owner-ceiling-selection-'+viewport.width);
  await dialog.getByLabel('Vigencia solicitada').focus();
  await page.keyboard.press('Tab');
  await expect(prepareAction).toBeFocused();
  await expect.poll(actionFullyVisible).toBe(true);
  expect(writes).toHaveLength(0);
  await capture(page,info,'owner-ceiling-review-'+viewport.width);
  await page.keyboard.press('Enter');
  await expect(dialog.getByText('Solo conceder',{exact:true})).toBeVisible();
  await expect(dialog.locator('.delegation-review__summary')).toHaveCount(1);
  await expectMfaInsideContent(page,'Revisión del límite','Confirmar límite');
  await capture(page,info,'owner-ceiling-mfa-'+viewport.width);
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Confirmar límite'}).click();
  await expect(dialog).not.toBeVisible();
  await expect(section.getByText('Límite registrado por el servidor.',{exact:true})).toBeVisible();
  await expect(section.getByRole('button',{name:/Revisar retiro/})).toBeVisible();
  await expect(section.getByText('Alcances disponibles',{exact:true})).toBeFocused();
  expect(writes).toHaveLength(2);expect(writes[0].mayAssign).toBe('true');expect(writes[0].mayRevoke).toBe('false');
  expect(Date.parse(writes[0].expiresAtUtc)).toBeLessThanOrEqual(Date.parse(offer.expiresAtUtc));
  expect(writes[1]).toEqual({...writes[0],challenge:'d'.repeat(64),code:'123456'});
  const stored=await page.evaluate(()=>JSON.stringify({...localStorage,...sessionStorage}));
  expect(stored).not.toContain(offer.approvalReference);expect(stored).not.toContain('d'.repeat(64));
  await capture(page,info,'owner-ceiling-success-'+viewport.width);
});
test('C06 owner ceiling terminal withdrawal and focus recovery',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});const {writes}=await setupCeiling(page,'revoke');
  const section=page.getByRole('region',{name:'Límites de delegación'});
  await section.getByRole('button',{name:'Gestionar límites'}).click();
  await section.getByRole('button',{name:/Revisar retiro/}).click();
  const dialog=page.getByRole('dialog',{name:'Revisión del límite'});
  await expect(dialog.getByText('El retiro es definitivo.',{exact:false})).toBeVisible();
  await expect(dialog.getByRole('checkbox')).toHaveCount(0);
  await capture(page,info,'owner-ceiling-withdraw-review-390');
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await expectMfaInsideContent(page,'Revisión del límite','Confirmar retiro');
  await capture(page,info,'owner-ceiling-withdraw-mfa-390');
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Confirmar retiro'}).click();
  await expect(dialog).not.toBeVisible();
  await expect(section.getByText('Límite retirado por el servidor.',{exact:true})).toBeVisible();
  await expect(section.getByText('Sin acciones autorizadas',{exact:true})).toBeVisible();
  await expect(section.getByText('Alcances disponibles',{exact:true})).toBeFocused();
  expect(writes).toHaveLength(2);expect(writes[0].command).toBe('revoke');
  await capture(page,info,'owner-ceiling-withdraw-success-390');
});
async function expectCeilingSelectionActionInsideContent(page:Page){
  const modal=page.getByRole('dialog',{name:'Revisión del límite'});
  const content=modal.getByRole('region',{name:'Contenido de la operación'});
  const alert=modal.locator('#owner-ceiling-selection-error');
  const submit=modal.getByRole('button',{name:'Preparar confirmación',exact:true});
  await expect.poll(async()=>{
    const frame=await content.boundingBox(),message=await alert.boundingBox(),button=await submit.boundingBox();
    if(!frame||!message||!button)return false;
    const inside=(box:typeof message)=>box.x>=frame.x-1&&box.y>=frame.y-1&&
      box.x+box.width<=frame.x+frame.width+1&&box.y+box.height<=frame.y+frame.height+1;
    return inside(message)&&inside(button)&&button.height>=43;
  }).toBe(true);
}
test('C06 owner ceiling invalid empty flags, cancellation and denial never retry',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});const {writes}=await setupCeiling(page,'confirm-denied');
  const section=page.getByRole('region',{name:'Límites de delegación'});
  await section.getByRole('button',{name:'Gestionar límites'}).click();
  await section.getByRole('button',{name:/Revisar límite/}).click();
  const dialog=page.getByRole('dialog',{name:'Revisión del límite'});
  await dialog.getByRole('checkbox',{name:'Conceder permisos de consulta'}).uncheck();
  await dialog.getByRole('checkbox',{name:'Revocar permisos de consulta'}).uncheck();
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await expect(dialog.getByText('Selecciona al menos una facultad',{exact:false})).toBeVisible();
  await expect(dialog.locator('#owner-ceiling-selection-error')).toBeFocused();
  expect(writes).toHaveLength(0);
  await expectCeilingSelectionActionInsideContent(page);
  await capture(page,info,'owner-ceiling-selection-required-390');
  await dialog.getByRole('checkbox',{name:'Conceder permisos de consulta'}).check();
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Cerrar ventana'}).click();
  await section.getByRole('button',{name:/Revisar límite/}).click();
  await expect(dialog.getByLabel('Código de seis dígitos')).toHaveCount(0);
  await expect(dialog.getByRole('checkbox',{name:'Conceder permisos de consulta'})).not.toBeChecked();
  await dialog.getByRole('checkbox',{name:'Conceder permisos de consulta'}).check();
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Confirmar límite'}).click();
  await expect(dialog.getByText('No se pudo confirmar el resultado.',{exact:false})).toBeVisible();
  await expect(dialog.getByLabel('Código de seis dígitos')).toHaveCount(0);
  await capture(page,info,'owner-ceiling-denial-390');
  await dialog.getByRole('button',{name:'Cerrar ventana'}).click();
  await expect(section.getByText('Límites no disponibles',{exact:true})).toBeVisible();
  await expect(section.getByRole('list',{name:'Límites autorizados'})).toHaveCount(0);
  await expect(section.getByText('Alcances disponibles',{exact:true})).toBeFocused();
  expect(writes.map(x=>x.code??'prepare')).toEqual(['prepare','prepare','123456']);
});
test('C06 owner ceiling next page uses only server cursor and can restart',async({page})=>{
  const {writes,reads}=await setupCeiling(page,'paginated');
  const section=page.getByRole('region',{name:'Límites de delegación'});
  await section.getByRole('button',{name:'Gestionar límites'}).click();
  const items=section.getByRole('list',{name:'Límites autorizados'}).getByRole('listitem');
  await expect(items).toHaveCount(8);
  await section.getByRole('button',{name:'Siguientes límites'}).click();
  await expect(items).toHaveCount(1);
  await expect(section.getByRole('button',{name:'Siguientes límites'})).toHaveCount(0);
  await expect(section.getByText('Alcances disponibles',{exact:true})).toBeFocused();
  await section.getByRole('button',{name:'Actualizar límites'}).click();
  await expect(items).toHaveCount(8);
  expect(reads).toEqual(['start','start','A'.repeat(112),'start']);
  expect(writes).toHaveLength(0);
});
for(const mode of ['denied','malformed'] as const)test('C06 owner ceiling editor hidden when '+mode,async({page})=>{
  const received=page.waitForResponse(r=>r.url().endsWith('/owner/ceilings/catalog'));
  await setupCeiling(page,mode);await received;
  await expect(page.getByRole('region',{name:'Límites de delegación'})).toHaveCount(0);
});

test('C06 owner ceiling does not preselect power and disables unapproved faculty',async({page},info)=>{
  await page.setViewportSize({width:390,height:844});const {writes}=await setupCeiling(page,'assign-only');
  const section=page.getByRole('region',{name:'Límites de delegación'});
  await section.getByRole('button',{name:'Gestionar límites'}).click();
  await section.getByRole('button',{name:/Revisar límite/}).click();
  const dialog=page.getByRole('dialog',{name:'Revisión del límite'});
  await expect(dialog.getByRole('checkbox',{name:'Conceder permisos de consulta'})).not.toBeChecked();
  await expect(dialog.getByRole('checkbox',{name:'Revocar permisos de consulta'})).toBeDisabled();
  await expect(dialog.getByRole('checkbox',{name:'Revocar permisos de consulta'})).not.toBeChecked();
  await capture(page,info,'owner-ceiling-narrow-authority-390');
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await expect(dialog.getByText('Selecciona al menos una facultad',{exact:false})).toBeVisible();
  await expect(dialog.locator('#owner-ceiling-selection-error')).toBeFocused();
  expect(writes).toHaveLength(0);
  await expectCeilingSelectionActionInsideContent(page);
  await capture(page,info,'owner-ceiling-narrow-selection-required-390');
  await dialog.getByRole('checkbox',{name:'Conceder permisos de consulta'}).check();
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await expect(dialog.getByLabel('Código de seis dígitos')).toBeVisible();
  expect(writes).toHaveLength(1);expect(writes[0].mayAssign).toBe('true');expect(writes[0].mayRevoke).toBe('false');
});

test('C06 custom role catalog rejects substitution and namespace confusion',()=>{
  const choice={...ownerChoice,roleCode:'tenant-custom-operaciones'};
  expect(decodeOwnerRoleCatalog({items:[choice]},choice.roleCode)).toHaveLength(1);
  expect(()=>decodeOwnerRoleCatalog({items:[choice]})).toThrow('delegation_invalid');
  expect(()=>decodeOwnerRoleCatalog({items:[choice]},'tenant-custom-otro')).toThrow('delegation_invalid');
  expect(()=>decodeOwnerRoleCatalog({items:[choice,choice]},choice.roleCode)).toThrow('delegation_invalid');
  for(const invalid of ['tenant-custom-a','tenant-custom-Admin','tenant-custom-9abc','tenant-custom-a_b','tenant-custom-ab\n','tenant-custom-'+ 'a'.repeat(25)])
    expect(()=>decodeInspection({...rev(true),roleCode:invalid})).toThrow('delegation_invalid');
});
for(const viewport of sizes)test('C06 custom role registration and retirement '+viewport.width,async({page},info)=>{
  await page.setViewportSize(viewport);const writes=await setupOwner(page);
  const section=page.getByRole('region',{name:'Administración de roles'});
  await section.getByRole('button',{name:'Gestionar roles'}).click();
  await section.getByLabel('Nombre corto del rol personalizado').fill('operaciones');
  await section.getByRole('button',{name:'Consultar rol personalizado'}).click();
  await expect(section.getByRole('button',{name:'Revisar registro de Personalizado · operaciones'})).toBeVisible();
  await capture(page,info,'owner-role-custom-catalog-'+viewport.width);
  await section.getByRole('button',{name:'Revisar registro de Personalizado · operaciones'}).click();
  const dialog=page.getByRole('dialog',{name:'Revisión de rol'});
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Confirmar registro'}).click();
  await expect(dialog).not.toBeVisible();
  await expect(section.getByRole('button',{name:'Revisar retiro de Personalizado · operaciones'})).toBeVisible();
  await section.getByRole('button',{name:'Revisar retiro de Personalizado · operaciones'}).click();
  await dialog.getByRole('button',{name:'Preparar confirmación'}).click();
  await dialog.getByLabel('Código de seis dígitos').fill('123456');
  await dialog.getByRole('button',{name:'Confirmar retiro'}).click();
  await expect(dialog).not.toBeVisible();
  await expect(section.getByText('Sin acciones autorizadas')).toBeVisible();
  expect(writes).toHaveLength(4);
  expect(writes.map(w=>w.roleCode)).toEqual(Array(4).fill('tenant-custom-operaciones'));
  await section.getByRole('button',{name:'Ver roles predefinidos'}).click();
  await expect(section.getByRole('button',{name:'Revisar registro de Consulta'})).toBeVisible();
  await expect(section.getByText('Personalizado · operaciones',{exact:true})).toHaveCount(0);
});
