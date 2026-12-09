import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { readFile, readdir } from 'node:fs/promises';
import { dirname, join, resolve, sep, extname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium, expect } from '@playwright/test';
import QRCode from 'qrcode';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '../dist/crecisol-web/browser');
const html = await readFile(join(root, 'index.html'), 'utf8');
const policy = "default-src 'none'; script-src 'self'; script-src-attr 'none'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'self'; object-src 'none'; frame-src 'none'; worker-src 'none'; base-uri 'self'; form-action 'self'; media-src 'self'; manifest-src 'self'";
const brand = {
  revision: 2, name: 'CRECISOL', slogan: 'Tu negocio, a tu manera.',
  descriptor: 'Comercio y servicios de prueba', primaryColor: '#062E65', accentColor: '#078FE8',
  logoUrl: '/assets/crecisol-oficial.png', websiteUrl: null,
  publishedAt: '2026-11-08T12:00:00+00:00',
  presentation: { faviconUrl: '/assets/crecisol-emblem.png', typographyToken: 'system',
    iconSetToken: 'outline', seoTitle: 'CRECISOL · Identidad de prueba',
    seoDescription: 'Marca sintética para verificación local.', copyrightNotice: null }
};
const cspMeta = '<meta http-equiv="Content-Security-Policy" content="' + policy + '">';
assert.ok(html.includes(cspMeta), 'CSP must be part of the built document itself');
assert.ok(html.indexOf(cspMeta) < html.indexOf('<base'), 'CSP must precede base and assets');
assert.equal((html.match(/http-equiv=["']Content-Security-Policy["']/gi) || []).length, 1);
assert.ok(!/<script\b(?![^>]*\bsrc=)[^>]*>/i.test(html), 'no inline executable script in production HTML');
assert.ok(!/\bonload\s*=/i.test(html), 'no optimizer inline load event');
const types = { '.html': 'text/html; charset=utf-8', '.js': 'application/javascript',
  '.css': 'text/css', '.png': 'image/png', '.webp': 'image/webp', '.svg': 'image/svg+xml',
  '.woff2': 'font/woff2', '.ico': 'image/x-icon', '.json': 'application/json' };
const appPaths = new Set(['/', '/cuenta', '/experiencias', '/demostraciones', '/alta-empresas',
  '/negocio/equipo']);
let foreignHits = 0, apiHits = 0, probeHits = 0;
const foreign = createServer((req, res) => {
  foreignHits++;
  res.writeHead(200, {'Content-Type': 'application/javascript', 'Access-Control-Allow-Origin': '*'});
  res.end('window.c07ForeignExecuted=true;');
});
const app = createServer(async (req, res) => {
  try {
    const url = new URL(req.url, 'http://127.0.0.1');
    if (url.pathname === '/api/v1/public/branding/platform' && req.method === 'GET') {
      apiHits++;
      res.writeHead(200, {'Content-Type': 'application/json', 'Cache-Control': 'no-store'});
      res.end(JSON.stringify(brand));
      return;
    }
    if (url.pathname.startsWith('/api/')) {
      // No identity or private data are granted by this fixture.
      res.writeHead(401, {'Content-Type': 'application/json', 'Cache-Control': 'no-store, private'});
      res.end('{}');
      return;
    }
    if (url.pathname === '/__c07_local_probe.js' && req.method === 'GET') {
      probeHits++;
      res.writeHead(200, {'Content-Type': 'application/javascript', 'Cache-Control': 'no-store'});
      res.end("window.c07LocalExecuted=true;try{(0,eval)('window.c07EvalExecuted=true')}catch(e){window.c07EvalDenied=e instanceof EvalError}");
      return;
    }
    if (req.method !== 'GET' || !/^\/[a-zA-Z0-9._/-]*$/.test(url.pathname)) {
      res.writeHead(404); res.end(); return;
    }
    const path = appPaths.has(url.pathname) ? join(root, 'index.html') : resolve(root, '.' + url.pathname);
    if (!path.startsWith(root + sep) || !types[extname(path)]) {
      res.writeHead(404); res.end(); return;
    }
    const data = await readFile(path);
    // Do not inject CSP at the test server: the built HTML is the sole policy under test.
    res.writeHead(200, {'Content-Type': types[extname(path)], 'Cache-Control': 'no-store',
      'X-Content-Type-Options': 'nosniff'});
    res.end(data);
  } catch {
    res.writeHead(404); res.end();
  }
});
const listen = server => new Promise((ok, reject) => {
  server.once('error', reject);
  server.listen(0, '127.0.0.1', () => ok('http://127.0.0.1:' + server.address().port));
});
const close = server => new Promise(ok => { if (!server.listening) return ok(); server.close(ok); });
let browser, positives = 0, negatives = 0;
try {
  const origin = await listen(app), other = await listen(foreign);
  browser = await chromium.launch({headless: true});
  for (const width of [390, 1280]) {
    const context = await browser.newContext({viewport: {width, height: 900}, serviceWorkers: 'block'});
    const unexpected = [], errors = [];
    await context.route('**/*', async route => {
      const url = new URL(route.request().url());
      if (url.origin === origin || url.origin === other) return route.continue();
      unexpected.push(url.protocol);
      await route.abort();
    });
    const page = await context.newPage();
    page.on('pageerror', error => errors.push(error.name));
    await page.addInitScript(() => {
      window.c07Violations = [];
      document.addEventListener('securitypolicyviolation', event => {
        window.c07Violations.push({directive: event.effectiveDirective, blocked: event.blockedURI});
      });
    });
    await page.goto(origin + '/');
    await expect(page.getByRole('heading', {level: 1})).toHaveText(brand.slogan);
    await expect(page.locator('.wordmark')).toContainText(brand.name);
    await expect(page.locator('.identity-page')).toBeVisible();
    assert.equal(await page.locator('.identity-page').evaluate(el =>
      getComputedStyle(el).getPropertyValue('--brand-primary').trim()), brand.primaryColor);
    await expect.poll(() => page.locator('.brand-art-logo').evaluate(el => el.complete && el.naturalWidth > 0)).toBe(true);
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1));
    assert.deepEqual(await page.evaluate(() => window.c07Violations), [], 'legitimate landing CSP violations');
    positives += 7;
    await page.goto(origin + '/cuenta?vista=ingresar');
    await expect(page.locator('cs-identity-portal')).toBeVisible();
    await expect(page.locator('cs-identity-guest form').first()).toBeVisible();
    await expect(page.locator('cs-identity-guest input[type=password]').first()).toBeVisible();
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1));
    assert.deepEqual(await page.evaluate(() => window.c07Violations), [], 'legitimate account CSP violations');
    positives += 5;
    await page.goto(origin + '/cuenta?vista=operadores');
    await expect(page.locator('#platform-mailbox')).toBeVisible();
    await expect(page.locator('#platform-password')).toBeVisible();
    assert.deepEqual(await page.evaluate(() => window.c07Violations), [], 'legitimate operator CSP violations');
    positives += 3;
    await page.goto(origin + '/negocio/equipo');
    await expect(page.getByRole('heading', {name: 'Página no disponible', level: 1})).toBeVisible();
    await expect(page.locator('form')).toHaveCount(0);
    assert.deepEqual(await page.evaluate(() => window.c07Violations), []);
    positives += 3;
    // Synthetic probes only, inserted after the real Angular application has rendered.
    await page.goto(origin + '/');
    await expect(page.getByRole('heading', {level: 1})).toHaveText(brand.slogan);
    const qr = await QRCode.toDataURL('C07-I12-SYNTHETIC-NO-CREDENTIAL');
    assert.ok(qr.startsWith('data:image/png;base64,'));
    await page.evaluate(({other, qr}) => {
      const local = document.createElement('script');
      local.src = '/__c07_local_probe.js'; document.head.append(local);
      const inline = document.createElement('script');
      inline.textContent = 'window.c07InlineExecuted=true'; document.head.append(inline);
      const remote = document.createElement('script');
      remote.src = other + '/foreign.js'; document.head.append(remote);
      const button = document.createElement('button');
      button.id = 'c07-event-probe'; button.textContent = 'Synthetic CSP probe';
      button.setAttribute('onclick', 'window.c07EventExecuted=true'); document.body.append(button);
      button.click();
      const image = document.createElement('img');
      image.id = 'c07-qr-probe'; image.alt = 'QR sintético'; image.src = qr; document.body.append(image);
      const foreignImage = document.createElement('img');
      foreignImage.src = other + '/image'; document.body.append(foreignImage);
      const frame = document.createElement('iframe');
      frame.src = other + '/frame'; document.body.append(frame);
      void fetch(other + '/connect').then(() => { window.c07ForeignFetchSucceeded = true; },
        () => { window.c07ForeignFetchDenied = true; });
    }, {other, qr});
    await expect.poll(() => page.evaluate(() => window.c07LocalExecuted)).toBe(true);
    await expect.poll(() => page.locator('#c07-qr-probe').evaluate(el => el.complete && el.naturalWidth > 0)).toBe(true);
    positives += 2;
    await expect.poll(() => page.evaluate(() => window.c07EvalDenied)).toBe(true);
    await expect.poll(() => page.evaluate(() => window.c07ForeignFetchDenied)).toBe(true);
    await expect.poll(() => page.evaluate(() => window.c07Violations.map(v => v.directive))).toEqual(
      expect.arrayContaining(['script-src-elem', 'script-src-attr', 'script-src', 'img-src', 'frame-src', 'connect-src']));
    const state = await page.evaluate(() => ({
      inline: window.c07InlineExecuted === true, event: window.c07EventExecuted === true,
      eval: window.c07EvalExecuted === true, foreign: window.c07ForeignExecuted === true,
      fetch: window.c07ForeignFetchSucceeded === true, violations: window.c07Violations
    }));
    for (const key of ['inline', 'event', 'eval', 'foreign', 'fetch']) assert.equal(state[key], false, key);
    for (const directive of ['script-src-elem', 'img-src', 'frame-src', 'connect-src']) {
      assert.ok(state.violations.some(v => v.directive === directive && v.blocked.startsWith(other)), directive);
    }
    assert.ok(state.violations.some(v => v.directive === 'script-src-elem' && v.blocked === 'inline'));
    assert.equal(foreignHits, 0, 'CSP-blocked foreign origin received a request');
    assert.deepEqual(unexpected, [], 'unexpected external destination');
    assert.deepEqual(errors, [], 'uncaught application errors');
    negatives += 12;
    await context.close();
  }
  assert.ok(apiHits >= 2 && probeHits === 2, 'positive real server traffic missing');
  const bundles = (await readdir(root)).filter(f => f.endsWith('.js'));
  assert.ok(bundles.length > 1, 'production lazy chunks missing');
  console.log('PASS C07 I12: ' + positives + ' positive checks, ' + negatives +
    ' negative checks; 390/1280 Chromium production; zero foreign hits; actual document CSP; synthetic API only.');
} finally {
  if (browser) await browser.close();
  await Promise.all([close(app), close(foreign)]);
}
