import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { dirname, extname, join, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

// Real compiled Angular, synthetic receipts only; no debug-state injection.
const guest = [['ingresar','Iniciar sesión'],['registro','Solicitar una cuenta'],['confirmar','Confirmar correo'],['recuperar','Recuperar contraseña'],['invitacion','Aceptar una invitación'],['acceso-existente','Solicitar acceso con mi cuenta']];
const tenant = [['resumen','Tu sesión actual'],['perfil','Datos verificados'],['llaves','Tus dispositivos de acceso'],['seguridad','Cambios protegidos'],['historial','Cronología de seguridad'],['administracion','Solicitudes por revisar']];
const operator = [['Casos','Casos de recuperación y revisión'],['Sesiones','Sesiones de plataforma'],['Perfil','Mi perfil de operador'],['Seguridad','Seguridad de plataforma'],['Monitor','Monitor de identidad']];
const cases = [...guest.map(([view,heading])=>({mode:'guest',view,heading})),...tenant.map(([view,heading])=>({mode:'tenant',view,heading})),{mode:'operator-guest',view:'operadores',heading:'Identidad de plataforma'},...operator.map(([section,heading])=>({mode:'operator',view:'operadores',section,heading})),{mode:'tenant-challenge',view:'ingresar',heading:'Introduce tu código'},{mode:'operator-challenge',view:'operadores',heading:'Identidad de plataforma'}];
const csrf = {tenant:'a'.repeat(64),operator:'b'.repeat(64)};
const password = 'Only-synthetic-C07-04-password';
const mailbox = 'visual-fixture@example.test';
const brand = {revision:2,name:'CRECISOL',slogan:'Tu negocio, a tu manera.',descriptor:'Comercio y servicios de prueba',primaryColor:'#062E65',accentColor:'#078FE8',logoUrl:'/assets/crecisol-oficial.png',websiteUrl:null,publishedAt:'2026-11-08T12:00:00+00:00',presentation:{faviconUrl:'/assets/crecisol-emblem.png',typographyToken:'system',iconSetToken:'outline',seoTitle:'CRECISOL · Identidad de prueba',seoDescription:'Marca sintética para verificación local.',copyrightNotice:null}};
const json = (status,value) => ({status,json:value,headers:{'cache-control':'no-store, private'}});
const denied = () => json(401,{});
const empty = body => body !== null && typeof body === 'object' && !Array.isArray(body) && Object.keys(body).length===0;
// These POSTs only read capability catalogs. Keep them denied: the fixture
// grants neither administrative capabilities nor private request access.
const adminProbes=['owner/roles/catalog','owner/ceilings/catalog','delegation/catalog','privacy/review/catalog','privacy/notice/catalog','privacy/profile-access/catalog','privacy/profile-rectification/catalog','privacy/profile-photo-minimization/catalog','privacy/profile-photo-restriction/catalog','privacy/identity-membership-access/catalog'];
const profileProbe='privacy/requests/list';
function expectedProbes(c) {
  return c.mode==='tenant'?(c.view==='perfil'?[profileProbe]:c.view==='administracion'?adminProbes:[]):[];
}
function isProbe(c,method,path,headers,body) {
  const prefix='/api/v1/identity/';
  if(method!=='POST'||!path.startsWith(prefix)||headers['x-crecisol-browser']!=='1'||headers['x-crecisol-csrf']!==csrf.tenant)return false;
  const op=path.slice(prefix.length);
  if(!expectedProbes(c).includes(op))return false;
  return op==='owner/roles/catalog'?empty(body):body!==null&&typeof body==='object'&&!Array.isArray(body)&&Object.keys(body).length===1&&body.cursor==='start';
}
function reply(mode,method,path,headers,body,now=Date.now()) {
  if(method==='GET' && path==='/api/v1/public/branding/platform' && !headers.authorization && !headers['x-tenant-id']) return json(200,brand);
  const match=/^\/api\/v1\/(identity|platform-identity)\/(.+)$/.exec(path);
  if(method!=='POST'||!match||headers['x-crecisol-browser']!=='1') return denied();
  const realm=match[1]==='identity'?'tenant':'operator', op=match[2];
  const expiry=new Date(now+1800_000).toISOString(), at=new Date(now-60_000).toISOString();
  if(op===(realm==='tenant'?'browser/restore':'restore')) return mode===realm&&empty(body)&&!headers['x-crecisol-csrf']?json(200,{csrfToken:csrf[realm],expiresAtUtc:expiry,idleMinutes:30}):denied();
  if(op==='login'&&mode===realm+'-challenge'&&body?.mailbox===mailbox&&body?.password===password&&!headers['x-crecisol-csrf']) return json(200,{challenge:'d'.repeat(64),stepUpRequired:true});
  if(mode!==realm||headers['x-crecisol-csrf']!==csrf[realm]||!empty(body)) return denied();
  if(op==='profile/read') return json(200,{displayName:realm==='tenant'?'Perfil sintético cuenta':'Perfil sintético operador',language:'es',timeZone:'America/Tegucigalpa',hasPhoto:false});
  if(op==='sessions') return json(200,{sessions:[{id:'00000000-0000-0000-0000-000000000001',device:'Chromium',factor:'totp',lastSeenAtUtc:at,expiresAtUtc:expiry}]});
  if(op==='sessions/keepalive') return json(200,{accepted:true});
  if(realm==='operator'&&op==='session-policy') return json(200,{idleMinutes:30,revision:1,canManage:false});
  if(realm==='operator'&&op==='abuse-summary') return json(200,{signals:[]});
  if(realm==='tenant'&&op==='passkeys') return json(200,{passkeys:[]});
  if(realm==='tenant'&&op==='security/events') return json(200,{events:[]});
  if(realm==='tenant'&&op==='memberships/pending') return json(200,{requests:[],nextCursor:null});
  return denied();
}
function gate(metrics,violations,secretsPresent) {
  assert.ok(metrics.heading===1&&metrics.width>=0&&metrics.width<=2&&metrics.focus===true,'heading, reflow or keyboard focus');
  assert.equal(secretsPresent,false,'synthetic credential exposed in DOM/storage');
  assert.deepEqual(violations.filter(v=>['critical','serious'].includes(v.impact)).map(v=>v.id),[],'axe serious/critical');
}
function selfTest() {
  assert.equal(cases.length,20);assert.equal(new Set(cases.map(c=>[c.mode,c.view,c.section].join('/'))).size,20);
  const h={'x-crecisol-browser':'1'}, t={...h,'x-crecisol-csrf':csrf.tenant}, o={...h,'x-crecisol-csrf':csrf.operator};
  const p='/api/v1/identity/', q='/api/v1/platform-identity/';
  assert.equal(reply('tenant','POST',p+'browser/restore',h,{}).status,200);
  assert.equal(reply('operator','POST',q+'restore',h,{}).status,200);
  assert.equal(reply('tenant-challenge','POST',p+'login',h,{mailbox,password}).status,200);
  assert.equal(reply('tenant','POST',p+'profile/read',t,{}).status,200);
  assert.equal(reply('operator','POST',q+'session-policy',o,{}).json.canManage,false);
  for(const [mode,method,path,headers,body] of [
    ['tenant','POST',q+'restore',h,{}],['operator','POST',p+'browser/restore',h,{}],['guest','POST',p+'browser/restore',h,{}],['tenant','POST',p+'profile/read',o,{}],['tenant','POST',p+'profile/read',t,{tenantId:'synthetic'}],['tenant','POST',p+'password/change',t,{}],['operator','POST',q+'session-policy/update',o,{}],['tenant','GET',p+'sessions',t,{}],['guest','POST',p+'login',h,{mailbox,password}]
  ]) assert.equal(reply(mode,method,path,headers,body).status,401);
  for(const c of [{mode:'tenant',view:'perfil'},{mode:'tenant',view:'administracion'}]) for(const op of expectedProbes(c)) {
    const body=op==='owner/roles/catalog'?{}:{cursor:'start'};
    assert.equal(isProbe(c,'POST',p+op,t,body),true);
    assert.equal(reply('tenant','POST',p+op,t,body).status,401);
    assert.equal(isProbe(c,'POST',p+op,o,body),false);
    assert.equal(isProbe(c,'POST',p+op,t,{...body,tenantId:'synthetic'}),false);
    assert.equal(isProbe(c,'POST',p+op.replace(/(catalog|list)$/,'confirm'),t,body),false);
    assert.equal(isProbe({...c,view:'resumen'},'POST',p+op,t,body),false);
  }
  assert.equal(isProbe({mode:'guest',view:'perfil'},'POST',p+profileProbe,t,{cursor:'start'}),false);
  const m={heading:1,width:0,focus:true}; gate(m,[],false);
  for(const bad of [{...m,heading:0},{...m,width:3},{...m,focus:false}]) assert.throws(()=>gate(bad,[],false));
  assert.throws(()=>gate(m,[{id:'synthetic-axe',impact:'serious'}],false));assert.throws(()=>gate(m,[],true));
  console.log('PASS C07-04 UX preflight: 20 unique screens; 9 denied fixture requests; 11 read probes denied; 45 invalid probe classifications rejected; 5 hostile measurement mutations rejected; no Chromium');
}
async function run() {
  const {chromium,expect}=await import('@playwright/test');
  const axeModule=await import('@axe-core/playwright');
  const AxeBuilder=axeModule.AxeBuilder??axeModule.default?.default??axeModule.default;
  const root=resolve(dirname(fileURLToPath(import.meta.url)),'../dist/crecisol-web/browser');
  const html=await readFile(join(root,'index.html'),'utf8');
  assert.ok(html.includes('Content-Security-Policy'),'compiled production CSP required');
  const types={'.html':'text/html; charset=utf-8','.js':'application/javascript','.css':'text/css','.png':'image/png','.webp':'image/webp','.svg':'image/svg+xml','.woff2':'font/woff2','.ico':'image/x-icon','.json':'application/json'};
  const server=createServer(async(req,res)=>{
    try {
      const path=new URL(req.url,'http://127.0.0.1').pathname;
      if(req.method!=='GET'||!/^\/[a-zA-Z0-9._/-]*$/.test(path)||path.startsWith('/api/')) throw Error('denied');
      const file=path==='/cuenta'||path==='/'?join(root,'index.html'):resolve(root,'.'+path);
      if(!file.startsWith(root+sep)||!types[extname(file)]) throw Error('outside root');
      const data=await readFile(file);
      res.writeHead(200,{'content-type':types[extname(file)],'cache-control':'no-store','x-content-type-options':'nosniff'});res.end(data);
    } catch { if(!res.headersSent)res.writeHead(404);res.end(); }
  });
  await new Promise((ok,fail)=>{server.once('error',fail);server.listen(0,'127.0.0.1',ok);});
  const origin='http://127.0.0.1:'+server.address().port;
  let browser, passed=0;const failures=[];
  try {
    browser=await chromium.launch({headless:true});
    for(const width of [390,1280]) for(const c of cases) {
      const label=[width,c.mode,c.view,c.section].filter(Boolean).join('/');
      const context=await browser.newContext({viewport:{width,height:900},serviceWorkers:'block',reducedMotion:'reduce'});
      const errors=[],external=[],mutations=[],probes=[];
      try {
        await context.route('**/*',async route=>{
          const req=route.request(),url=new URL(req.url());
          if(url.origin!==origin){external.push(url.protocol);return route.abort();}
          if(!url.pathname.startsWith('/api/'))return route.continue();
          const path=url.pathname,op=path.replace(/^\/api\/v1\/(identity|platform-identity)\//,'');
          let body=null;try{body=req.postDataJSON();}catch{}
          if(!url.search&&isProbe(c,req.method(),path,req.headers(),body)) {
            probes.push(op);return route.fulfill(denied());
          }
          if(url.search||req.method()==='POST'&&!['browser/restore','restore','login','profile/read','sessions','sessions/keepalive','session-policy','abuse-summary','passkeys','security/events','memberships/pending'].includes(op)) mutations.push(op);
          return route.fulfill(reply(c.mode,req.method(),path,req.headers(),body));
        });
        const page=await context.newPage();page.on('pageerror',e=>errors.push(e.name));
        await page.addInitScript(()=>{window.c07UxCsp=[];document.addEventListener('securitypolicyviolation',e=>window.c07UxCsp.push(e.effectiveDirective));});
        const realm=c.mode.startsWith('operator')?'operator':'tenant';
        const restore=realm==='operator'?'/api/v1/platform-identity/restore':'/api/v1/identity/browser/restore';
        const response=page.waitForResponse(r=>new URL(r.url()).pathname===restore);
        await page.goto(origin+'/cuenta?vista='+c.view);await response;
        await expect(page.getByText(realm==='operator'?'Verificando tu sesión de operador con el servidor…':'Comprobando si tu sesión sigue disponible…',{exact:true})).toHaveCount(0);
        await expect(page.locator('.brand-mark')).toBeVisible();
        await expect.poll(()=>page.locator('.brand-mark').evaluate(el=>el.complete&&el.naturalWidth>0)).toBe(true);
        if(c.mode.endsWith('-challenge')) {
          const prefix=realm==='operator'?'platform':'login';
          await page.locator('#'+prefix+'-mailbox').fill(mailbox);await page.locator('#'+prefix+'-password').fill(password);
          const button=page.getByRole('button',{name:realm==='operator'?'Acceder a identidad de plataforma':'Continuar',exact:true});
          await button.click();await expect(page.locator(realm==='operator'?'#platform-mfa':'#mfa-code')).toBeVisible();
        }
        if(c.section) {
          const nav=page.getByRole('navigation',{name:'Áreas de la consola de identidad',exact:true});
          const button=nav.getByRole('button',{name:c.section,exact:true});await button.click();await expect(button).toHaveAttribute('aria-current','page');
          await expect(button).toBeEnabled();
        }
        await expect(page.getByRole('heading',{name:c.heading,exact:true})).toBeVisible();
        if(c.mode==='tenant')await expect(page.getByRole('navigation',{name:'Mi cuenta',exact:true}).locator('[aria-current=page]')).toHaveCount(1);
        else await expect(page.getByRole('navigation',{name:'Mi cuenta',exact:true})).toHaveCount(0);
        await expect(page.locator('cs-platform-identity-panel')).toHaveCount(realm==='operator'?1:0);
        await expect(page.locator('cs-identity-workspace')).toHaveCount(c.mode==='tenant'?1:0);
        if(c.mode==='tenant'&&c.view==='perfil') {
          await page.getByRole('button',{name:'Actualizar datos',exact:true}).click();await expect(page.getByLabel('Nombre de mi perfil')).toHaveText('Perfil sintético cuenta');
        }
        if(c.mode==='tenant'&&c.view==='resumen') {
          await page.getByRole('button',{name:'Actualizar dispositivos',exact:true}).click();await expect(page.locator('.identity-device-card .identity-device-title strong')).toHaveText('Chromium');await expect(page.locator('.identity-device-card .identity-device-title strong')).toBeVisible();
        }
        if(c.mode==='operator'&&c.section==='Perfil') {
          await page.getByRole('button',{name:'Consultar perfil de operador',exact:true}).click();await expect(page.getByText('Perfil sintético operador',{exact:true}).first()).toBeVisible();
        }
        if(c.mode==='operator'&&c.section==='Sesiones') {
          await page.getByRole('button',{name:'Consultar sesiones de operador',exact:true}).click();await expect(page.locator('cs-platform-operator-sessions').getByText(/Chromium/).first()).toBeVisible();
        }
        await expect.poll(()=>[...new Set(probes)].sort()).toEqual([...expectedProbes(c)].sort());
        if(c.mode==='tenant'&&['perfil','administracion'].includes(c.view)) {
          await expect(page.locator('.privacy-shell,.review-shell,.delegation-shell')).toHaveCount(0);
        }
        await page.evaluate(()=>document.fonts.ready);
        const url=page.url(), skip=page.getByRole('link',{name:'Ir al contenido principal',exact:true});
        await skip.focus();await skip.press('Enter');await expect(page.locator('#account-content')).toBeFocused();assert.equal(page.url(),url);
        const metrics=await page.evaluate(()=>({heading:document.querySelectorAll('main h1').length,width:Math.max(0,document.documentElement.scrollWidth-document.documentElement.clientWidth),focus:document.activeElement?.id==='account-content'}));
        const exposed=await page.evaluate(values=>values.some(v=>document.body.innerText.includes(v)||document.body.innerHTML.includes(v)||[...document.querySelectorAll('input,textarea')].some(el=>el.value.includes(v))||JSON.stringify({...localStorage}).includes(v)||JSON.stringify({...sessionStorage}).includes(v)),[csrf.tenant,csrf.operator,password,'d'.repeat(64)]);
        const axe=await new AxeBuilder({page}).withTags(['wcag2a','wcag2aa','wcag21a','wcag21aa']).analyze();
        const serious=axe.violations.filter(v=>['critical','serious'].includes(v.impact));
        if(serious.length)console.log('UX AXE '+label+' '+JSON.stringify(serious.map(v=>({id:v.id,targets:v.nodes.map(n=>n.target)}))));
        gate(metrics,axe.violations,exposed);
        assert.deepEqual(await page.evaluate(()=>window.c07UxCsp),[],'legitimate CSP violations');
        assert.deepEqual(external,[],'unexpected external request');assert.deepEqual(errors,[],'page errors');assert.deepEqual(mutations,[],'unexpected mutation request');
        passed++;console.log('PASS C07-04 UX '+label+' axe serious/critical=0 reflow='+metrics.width+' keyboard/realm/privacy/CSP');
      } catch(error) {failures.push(label);console.error('FAIL C07-04 UX '+label+' '+String(error.message).split('\n').slice(0,5).join(' '));}
      finally{await context.close();}
    }
    assert.deepEqual(failures,[],'failed screen profiles');assert.equal(passed,40);
    console.log('PASS C07-04 SEC-08: 40 compiled Angular screen profiles; Chromium 390/1280; axe, reflow, keyboard, realm, privacy and CSP; synthetic HTTP only');
  } finally{if(browser)await browser.close();await new Promise(ok=>server.close(ok));}
}
assert.ok(process.argv.length===3&&['--self-test','--run'].includes(process.argv[2]));selfTest();if(process.argv[2]==='--run')await run();
