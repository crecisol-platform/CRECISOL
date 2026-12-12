// Local ephemeral C05 preview: never a product endpoint.
import { createHash } from 'node:crypto';
import { createMailboxAccess, escapeMailboxText } from './c07_06_mailbox_guard.mjs';
const script = "document.getElementById('stop').onclick=async()=>{const response=await fetch('/stop',{method:'POST',headers:{'Content-Type':'application/json'},body:'{}'});if(response.ok)document.body.textContent='Entorno detenido';};";
const style = 'body{font:16px system-ui;max-width:1000px;margin:2rem auto;padding:1rem}table{border-collapse:collapse}td,th{padding:.6rem;border:1px solid #aaa}code{overflow-wrap:anywhere}button,a{padding:.7rem}';
const hash = value => createHash('sha256').update(value,'utf8').digest('base64');
const csp = `default-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'; script-src 'sha256-${hash(script)}'; style-src 'sha256-${hash(style)}'; connect-src 'self'`;
export function createPreviewMailboxHandler({password, mailboxPort, uiPort, receipts, memberships, stop}) {
  if (!Number.isInteger(uiPort) || uiPort < 1 || uiPort > 65535 || [receipts,memberships,stop].some(fn=>typeof fn!=='function'))
    throw new TypeError('Invalid local preview configuration');
  const access = createMailboxAccess(password,mailboxPort);
  const origin = `http://127.0.0.1:${mailboxPort}`;
  let stopping = false;
  return (req,res) => {
    res.setHeader('Content-Security-Policy',csp);
    if (!access(req,res)) return;
    const deny = status => {res.writeHead(status);res.end();};
    if (req.method === 'POST' && req.url === '/stop') {
      // A browser must explicitly prove same origin. No simple cross-site form or GET.
      if (req.headers.origin !== origin || req.headersDistinct.origin?.length !== 1 ||
          (req.headers['sec-fetch-site'] !== undefined && req.headers['sec-fetch-site'] !== 'same-origin')) return deny(403);
      if (req.headers['content-type'] !== 'application/json' || req.headersDistinct['content-type']?.length !== 1 ||
          req.headers['content-length'] !== '2' || req.headersDistinct['content-length']?.length !== 1 ||
          req.headers['transfer-encoding'] !== undefined) return deny(400);
      if (stopping) return deny(409);
      let body = Buffer.alloc(0);
      req.setTimeout(3000,()=>req.destroy());
      req.on('data',chunk=>{
        if (body.length + chunk.length > 2) {req.destroy();return;}
        body = Buffer.concat([body,chunk]);
      });
      req.once('error',()=>res.destroy());
      req.once('end',()=>{
        if (!body.equals(Buffer.from('{}')) || !req.complete) return deny(400);
        if (stopping) return deny(409);
        stopping=true;
        res.writeHead(200,{'Content-Type':'text/plain; charset=utf-8','Connection':'close'});
        res.end('Entorno local detenido.',stop);
      });
      return;
    }
    if (req.method !== 'GET' || req.url !== '/') return deny(404);
    try {
      const rows=receipts().map(item=>[item.mailbox,item.purpose || 'REGISTRO',item.purpose?'—':item.reference,item.token].map(escapeMailboxText));
      const html=rows.map(([mailbox,purpose,reference,token])=>`<tr><td>${mailbox}</td><td>${purpose}</td><td>${reference}</td><td><code>${token}</code></td></tr>`).join('');
      const memberText=escapeMailboxText(memberships());
      res.writeHead(200,{'Content-Type':'text/html; charset=utf-8'});
      res.end(`<!doctype html><html lang="es"><meta charset="utf-8"><title>CRECISOL — buzón local de prueba</title><style>${style}</style><h1>Buzón local protegido</h1><p>Solo datos ficticios. Este panel pertenece al arnés local, no al producto.</p><a href="/">Actualizar</a><a href="http://127.0.0.1:${uiPort}/cuenta">Abrir cuenta</a><h2>Mensajes SMTP recibidos</h2><table><tr><th>Destinatario</th><th>Propósito</th><th>ID de confirmación de registro</th><th>Token / código</th></tr>${html}</table><h2>Membresías de prueba</h2><p>Estado 0: pendiente; 1: activa. Usa el ID en el formulario de aprobación del portal.</p><pre>${memberText}</pre><button id="stop">Detener entorno local</button><script>${script}</script></html>`);
    } catch {
      if (!res.headersSent) return deny(500);
      res.destroy();
    }
  };
}
