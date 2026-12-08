/** C07-03 I03: actual Angular service in Chromium, synthetic HTTP only.
 * No proof of server revocation or real authority is claimed by this suite.
 */
import { test, expect, type Page } from '@playwright/test';

type Realm = 'tenant' | 'platform';
type Mode = 'same' | 'rotation' | 'new-login' | 'failure' | 'anonymous-login';
type Identity = {
  state(): string; restoring(): boolean; idleMinutes(): number;
  clear(): void; reportIncident(token: string): Promise<void>;
  rotateSession(): Promise<void>; beginLogin?(mailbox: string, password: string): Promise<void>;
  verifyMfa?(code: string): Promise<void>; login?(mailbox: string, password: string): Promise<void>;
  mfa?(code: string): Promise<void>;
};
const selector = (realm: Realm) => realm === 'tenant' ? 'cs-identity-portal' : 'cs-platform-identity-panel';

async function inspect(page: Page, realm: Realm) {
  return page.evaluate(({ realm, selector }) => {
    const debug = (window as unknown as { ng?: { getComponent(element: Element): Record<string, Identity> } }).ng;
    const el = document.querySelector(selector);
    if (!debug || !el) throw new Error('Angular development component unavailable');
    const identity = debug.getComponent(el)[realm === 'tenant' ? 'identity' : 'platform'];
    return { state: identity.state(), restoring: identity.restoring(), idle: identity.idleMinutes() };
  }, { realm, selector: selector(realm) });
}

for (const realm of ['tenant', 'platform'] as const) {
  for (const mode of ['same', 'rotation', 'new-login', 'failure', 'anonymous-login'] as const) {
    test('C07 incident context isolation '+realm+' '+mode, async ({ page }) => {
      const api = realm === 'tenant' ? '/api/v1/identity/' : '/api/v1/platform-identity/';
      const csrf = 'a'.repeat(64), rotated = 'b'.repeat(64), loggedIn = 'c'.repeat(64);
      const expiry = () => new Date(Date.now() + 1800_000).toISOString();
      let observedReport = false;
      let unblock!: () => void;
      const held = new Promise<void>(resolve => { unblock = resolve; });
      let received!: () => void;
      const seen = new Promise<void>(resolve => { received = resolve; });
      await page.route('**/api/v1/**', r => r.fulfill({ status:404, body:'' }));
      await page.route('**'+api+'**', async route => {
        const operation = new URL(route.request().url()).pathname.slice(api.length);
        if (operation === 'browser/restore' || operation === 'restore') {
          if (mode === 'anonymous-login') return route.fulfill({status:401,body:''});
          return route.fulfill({json:{csrfToken:csrf,expiresAtUtc:expiry(),idleMinutes:30}});
        }
        if (operation === 'incidents/report') {
          expect(route.request().postDataJSON()).toEqual({token:'d'.repeat(64)});
          observedReport=true; received(); await held;
          return route.fulfill(mode === 'failure' ? {status:503,body:''} :
            {status:202,json:{accepted:true},headers:{
              'X-Crecisol-Session-Expires-At':expiry(),'X-Crecisol-Idle-Minutes':'5'
            }});
        }
        if (operation === 'sessions/rotate')
          return route.fulfill({json:{csrfToken:rotated,expiresAtUtc:expiry(),idleMinutes:30}});
        if (operation === 'login')
          return route.fulfill({json:{challenge:'e'.repeat(64),stepUpRequired:true}});
        if (operation === 'mfa/verify' || operation === 'mfa')
          return route.fulfill({json:{csrfToken:loggedIn,expiresAtUtc:expiry(),idleMinutes:30}});
        if (operation === 'sessions') return route.fulfill({json:{sessions:[]}});
        if (operation === 'sessions/keepalive') return route.fulfill({json:{accepted:true}});
        return route.fulfill({status:404,body:''});
      });
      await page.goto(realm === 'tenant' ? '/cuenta?vista=resumen' : '/cuenta?vista=operadores');
      await expect.poll(async () => {
        try { return await inspect(page,realm); }
        catch { return null; }
      }).toEqual({state:mode === 'anonymous-login'?'anonymous':'authenticated',restoring:false,idle:30});
      const report = page.evaluate(async ({realm,selector}) => {
        const identity = (window as unknown as {ng:{getComponent(el:Element):Record<string,Identity>}})
          .ng.getComponent(document.querySelector(selector)!)[realm === 'tenant' ? 'identity' : 'platform'];
        try { await identity.reportIncident('d'.repeat(64)); return true; }
        catch { return false; }
      }, {realm,selector:selector(realm)});
      try {
        await Promise.race([seen,report.then(() => { if (!observedReport) throw new Error('report did not reach HTTP fixture'); })]);
        if (mode === 'rotation' || mode === 'new-login' || mode === 'anonymous-login') {
          await page.evaluate(async ({realm,selector,mode}) => {
            const identity = (window as unknown as {ng:{getComponent(el:Element):Record<string,Identity>}})
              .ng.getComponent(document.querySelector(selector)!)[realm === 'tenant' ? 'identity' : 'platform'];
            if (mode === 'rotation') await identity.rotateSession();
            else {
              if (mode === 'new-login') identity.clear();
              if (realm === 'tenant') {
                await identity.beginLogin!('synthetic@example.test','test-only');
                await identity.verifyMfa!('123456');
              } else {
                await identity.login!('synthetic@example.test','test-only');
                await identity.mfa!('123456');
              }
            }
          }, {realm,selector:selector(realm),mode});
          expect(await inspect(page,realm)).toEqual({state:'authenticated',restoring:false,idle:30});
        }
      } finally { unblock(); }
      expect(await report).toBe(mode !== 'failure');
      await expect.poll(() => inspect(page,realm)).toEqual({
        state:mode === 'same'?'anonymous':'authenticated',restoring:false,idle:30
      });
    });
  }
}
