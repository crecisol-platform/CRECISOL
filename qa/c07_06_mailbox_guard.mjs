// C07-06: local C05 persistent mailbox, never a product endpoint.
import { createHash, timingSafeEqual } from 'node:crypto';
const digest = value => createHash('sha256').update(value, 'utf8').digest();
const entities = Object.freeze({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' });
export function escapeMailboxText(value) {
  return String(value ?? '').replace(/[&<>"']/g, ch => entities[ch]);
}
function validPort(port) { return Number.isInteger(port) && port > 0 && port <= 65535; }
export function createMailboxAccess(password, mailboxPort) {
  if (typeof password !== 'string' || password.length === 0 || !validPort(mailboxPort))
    throw new TypeError('Invalid local mailbox access configuration');
  const host = `127.0.0.1:${mailboxPort}`;
  const origin = `http://${host}`;
  const expected = digest('Basic ' + Buffer.from('preview:' + password, 'utf8').toString('base64'));
  return (req, res) => {
    res.setHeader('Cache-Control', 'no-store');
    res.setHeader('Referrer-Policy', 'no-referrer');
    res.setHeader('X-Content-Type-Options', 'nosniff');
    res.setHeader('X-Frame-Options', 'DENY');
    const deny = (status) => { res.writeHead(status); res.end(); return false; };
    // Reject foreign Host/Origin before issuing a Basic challenge or reading data.
    if (req.headers.host !== host || req.headersDistinct.host?.length !== 1 ||
        (req.headers.origin !== undefined && (req.headers.origin !== origin || req.headersDistinct.origin?.length !== 1)) ||
        req.headers['sec-fetch-site'] === 'cross-site') return deny(403);
    const auth = req.headers.authorization;
    if (typeof auth !== 'string' || req.headersDistinct.authorization?.length !== 1 || !timingSafeEqual(digest(auth), expected)) {
      res.setHeader('WWW-Authenticate', 'Basic realm="CRECISOL local mailbox"');
      return deny(401);
    }
    return true;
  };
}
export function createLocalMailboxHandler({password, mailboxPort, uiPort, receipts}) {
  if (!validPort(uiPort) || typeof receipts !== 'function')
    throw new TypeError('Invalid local mailbox configuration');
  const access = createMailboxAccess(password, mailboxPort);
  return (req, res) => {
    res.setHeader('Content-Security-Policy', "default-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'");
    if (!access(req, res)) return;
    const deny = (status) => { res.writeHead(status); res.end(); };
    if (req.method !== 'GET' || req.url !== '/') return deny(404);
    try {
      const rows = receipts().map(item => ['kind', 'mailbox', 'token', 'purpose'].map(key => escapeMailboxText(item[key])));
      // All variable cells are escaped in text context, including SMTP fields.
      const html = rows.map(([kind, mailbox, token, purpose]) => `<tr><td>${kind}</td><td>${mailbox}</td><td><code>${token}</code></td><td>${purpose}</td></tr>`).join('');
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
      res.end(`<!doctype html><html lang="es"><meta charset="utf-8"><title>CRECISOL buzón local</title><h1>Buzón SMTP local</h1><p>Solo datos sintéticos; los mensajes viven en memoria.</p><p><a href="http://127.0.0.1:${uiPort}/cuenta">Abrir C05</a></p><table border="1" cellpadding="6"><tr><th>Tipo</th><th>Destinatario</th><th>Código/token</th><th>Propósito</th></tr>${html}</table></html>`);
    } catch {
      // Never return exception messages or receipt contents in an error response.
      if (!res.headersSent) return deny(500);
      res.destroy();
    }
  };
}
