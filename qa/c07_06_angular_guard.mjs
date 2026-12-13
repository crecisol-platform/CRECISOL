// Angular-dialect security analysis. This is separate from Semgrep, never a
// declaration that an incomplete Semgrep result passed. No component is run.
import { createHash } from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { readFileSync, realpathSync, lstatSync } from 'node:fs';
import { createRequire } from 'node:module';
import { join, dirname, posix, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import { reconcileProvenance } from './c07_06_angular_provenance.mjs';

const MAX = 2 * 1024 * 1024;
const ANGULAR = '22.2.4';
const TYPESCRIPT = '6.0.3';
const STATIC_HTML = new Set(['frontend/src/index.html','frontend/src/index.production.html',
 'frontend/tests/institutional-harness/index.html','frontend/tests/pattern-harness/index.html']);
const blockedTags = new Set(['script','iframe','frame','frameset','object','embed','base','link','meta','style','foreignobject']);
const blockedNames = new Set(['innerhtml','outerhtml','srcdoc','ngnonbindable','is']);
const urlNames = new Set(['src','href','srcset','action','formaction','poster','background','ping','cite','data','longdesc','manifest','profile','usemap','codebase','archive','classid']);
const forbiddenMembers = new Set(['bypassSecurityTrustHtml','bypassSecurityTrustScript','bypassSecurityTrustStyle','bypassSecurityTrustUrl','bypassSecurityTrustResourceUrl','eval','Function','document','window','globalThis','innerHTML','outerHTML','srcdoc','constructor','__proto__','prototype','insertAdjacentHTML']);
function need(ok, why) { if (!ok) throw Error('C07-06 Angular security NO-GO: '+why); }
const hash = x => createHash('sha256').update(x).digest('hex');
function validPath(p) {
 return typeof p==='string'&&p.startsWith('frontend/')&&/^[A-Za-z0-9_. /-]+$/.test(p)&&!p.split('/').some(s=>!s||s==='.'||s==='..');
}
function git(root,args) {
 const r=spawnSync('git',args,{cwd:root,encoding:'utf8',timeout:30000,maxBuffer:32*1024*1024});
 need(!r.error&&r.status===0,'Git source inventory failed');return r.stdout;
}
function blobHash(buf) {return createHash('sha1').update('blob '+buf.length+'\0').update(buf).digest('hex');}
function textOf(buf) {need(buf.length<=MAX,'source size limit');return new TextDecoder('utf-8',{fatal:true}).decode(buf);}
function sourceTree(root) {
 const rows=new Map();
 for(const row of git(root,['ls-tree','-r','-z','HEAD','--','frontend']).split('\0').filter(Boolean)) {
  const m=row.match(/^(100644|100755) blob ([0-9a-f]{40})\t(.+)$/);
  // Every selected source must be a tracked ordinary file, never a symlink.
  const p=row.slice(row.indexOf('\t')+1);
  if(!/\.(?:html|ts|tsx)$/i.test(p)&&!['frontend/package.json','frontend/package-lock.json'].includes(p))continue;
  need(m&&validPath(p)&&!rows.has(p),'unsafe Angular source tree');rows.set(p,m[2]);
 }
 return rows;
}
function readExact(root,rows,p) {
 need(validPath(p)&&rows.has(p),'untracked Angular source');const f=join(root,p),st=lstatSync(f);
 need(st.isFile()&&!st.isSymbolicLink()&&realpathSync(f)===f&&st.size<=8*MAX,'unsafe Angular source file');
 const buf=readFileSync(f);need(blobHash(buf)===rows.get(p),'Angular source blob mismatch');return buf;
}
function memberName(ts,n) {
 if(ts.isIdentifier(n)||ts.isStringLiteral(n))return n.text;
 return null;
}

// Inventory actual decorators, including aliases/namespaces and several
// classes per file. A dynamic template or metadata spread is not silently lost.
export function inventory(ts, paths, read) {
 const all=new Set(paths);need(all.size===paths.length,'duplicate template manifest');
 const external=new Map(),inline=[];let components=0,files=0;
 for(const path of paths.filter(p=>/\.tsx?$/i.test(p))) {
  need(validPath(path),'invalid TypeScript path');const source=read(path);
  need(typeof source==='string'&&source.length<=MAX,'invalid TypeScript source');
  const sf=ts.createSourceFile(path,source,ts.ScriptTarget.Latest,true,path.endsWith('.tsx')?ts.ScriptKind.TSX:ts.ScriptKind.TS);
  need(sf.parseDiagnostics.length===0,'TypeScript metadata parse failure: '+path);files++;
  const names=new Set(),ns=new Set();
  for(const node of sf.statements)if(ts.isImportDeclaration(node)&&ts.isStringLiteral(node.moduleSpecifier)&&node.moduleSpecifier.text==='@angular/core') {
   const bindings=node.importClause?.namedBindings;
   if(bindings&&ts.isNamespaceImport(bindings))ns.add(bindings.name.text);
   if(bindings&&ts.isNamedImports(bindings))for(const e of bindings.elements)if((e.propertyName??e.name).text==='Component')names.add(e.name.text);
  }
  function visit(node) {
   if(ts.isClassDeclaration(node))for(const deco of ts.getDecorators(node)??[]) {
    const call=deco.expression;if(!ts.isCallExpression(call))continue;const expr=call.expression;
    const known=ts.isIdentifier(expr)&&names.has(expr.text)||ts.isPropertyAccessExpression(expr)&&ts.isIdentifier(expr.expression)&&ns.has(expr.expression.text)&&expr.name.text==='Component';
    const componentLike=ts.isIdentifier(expr)&&expr.text==='Component'||ts.isPropertyAccessExpression(expr)&&expr.name.text==='Component';
    need(known||!componentLike,'unresolved Component authority: '+path);if(!known)continue;
    need(node.name&&call.arguments.length===1&&ts.isObjectLiteralExpression(call.arguments[0]),'nonliteral Component metadata: '+path);
    const properties=new Map();
    for(const p of call.arguments[0].properties) {
     need(ts.isPropertyAssignment(p)&&memberName(ts,p.name)!==null,'dynamic Component metadata: '+path);
     const k=memberName(ts,p.name);need(!properties.has(k),'duplicate Component metadata');properties.set(k,p.initializer);
    }
    const literal=properties.get('template'),url=properties.get('templateUrl');need(Boolean(literal)!==Boolean(url),'template authority absent or ambiguous: '+path);
    const value=literal??url;need(ts.isStringLiteral(value)||ts.isNoSubstitutionTemplateLiteral(value),'nonliteral Angular template: '+path);
    const id=path+'#'+node.name.text;components++;
    if(url) {
     need(/^\.\/[A-Za-z0-9_. /-]+\.html$/i.test(url.text)&&!url.text.slice(2).split('/').some(s=>!s||s==='.'||s==='..'),'unsafe templateUrl: '+path);
     const target=posix.join(posix.dirname(path),url.text);
     need(validPath(target)&&all.has(target)&&!STATIC_HTML.has(target),'untracked templateUrl: '+path);
     if(!external.has(target))external.set(target,[]);external.get(target).push(id);
    }else inline.push({id,path,text:literal.text});
   }
   ts.forEachChild(node,visit);
  }
  visit(sf);
 }
 const html=paths.filter(p=>p.endsWith('.html')&&!STATIC_HTML.has(p));
 need(html.length===external.size&&html.every(p=>external.has(p)),'orphan or missing external Angular template');
 need(new Set(inline.map(x=>x.id)).size===inline.length,'duplicate inline component identity');
 need(components>0,'no Angular components discovered');
 return {components,files,external:[...external.keys()].sort(),inline};
}
function rawName(name) {
 // Angular namespace form :svg:foo and XML xlink:href both normalize to foo/href.
 const n=name.toLowerCase();return n.includes(':')?n.split(':').at(-1):n;
}
function attributeName(raw) {
 let n=raw.toLowerCase().trim();const bound=n.startsWith('[')||n.startsWith('bind-')||n.startsWith('bindon-');
 if(n.startsWith('[(')&&n.endsWith(')]'))n=n.slice(2,-2);
 else if(n.startsWith('[')&&n.endsWith(']'))n=n.slice(1,-1);
 else if(n.startsWith('bindon-'))n=n.slice(7);
 else if(n.startsWith('bind-'))n=n.slice(5);
 if(n.startsWith('attr.'))n=n.slice(5);
 return {name:rawName(n),bound};
}
function location(node,length) {
 const a=node.sourceSpan?.start,b=node.sourceSpan?.end;
 need(Number.isSafeInteger(a?.offset)&&Number.isSafeInteger(b?.offset)&&a.offset>=0&&b.offset>=a.offset&&b.offset<=length&&Number.isSafeInteger(a.line)&&a.line>=0,'invalid native AST source span');
 return {offset:a.offset,end:b.offset,line:a.line+1};
}
function safeStaticUrl(value) {
 const n=value.replace(/[\u0000-\u0020\u007f-\u009f]/g,'').toLowerCase();
 if(!n||n.startsWith('#'))return true;
 if(n.startsWith('//')||n.includes('\\'))return false;
 if(/^[a-z][a-z0-9+.-]*:/.test(n))return false;
 return true;
}
function dangerousUrl(value) {
 const n=value.replace(/[\u0000-\u0020\u007f-\u009f]/g,'').toLowerCase();
 return /^(?:javascript|vbscript|file):/.test(n)||n.startsWith('data:')&&!/^data:image\/(?:png|jpeg|webp);base64,/.test(n);
}

// Raw Angular markup AST includes tags/attributes that parseTemplate may drop
// (e.g. script/style). Binding AST supplies the independent expression walk.
// URL and style bindings are inventoried for exact provenance review, not waived.
export function scanParsed(rawNodes, templateNodes, text, id) {
 const blocked=[],review=[];let elements=0,attributes=0,expressions=0;
 const issue=(list,rule,node,extra={})=>list.push({id,rule,...location(node,text.length),...extra});
 const visited=new WeakSet();let count=0;
 function rawWalk(nodes,depth=0) {
  need(Array.isArray(nodes)&&depth<=128,'invalid raw Angular AST');
  for(const n of nodes) {
   need(n&&typeof n==='object'&&!visited.has(n)&&++count<=200000,'invalid or oversized raw Angular AST');visited.add(n);location(n,text.length);
   need(Array.isArray(n.attrs)||Array.isArray(n.children)||Array.isArray(n.cases)||Array.isArray(n.expression)||typeof n.value==='string','unrecognized raw Angular AST node');
   if(Array.isArray(n.attrs)) {
    need(typeof n.name==='string'&&Array.isArray(n.children),'invalid markup element');elements++;
    const tag=rawName(n.name);
    if(blockedTags.has(tag))issue(blocked,'active-tag',n,{tag});
    const seen=new Set();
    for(const a of n.attrs) {
     need(typeof a.name==='string'&&typeof a.value==='string','invalid markup attribute');attributes++;
     const {name,bound}=attributeName(a.name);const canonical=a.name.toLowerCase();
     need(!seen.has(canonical),'duplicate markup attribute');seen.add(canonical);
     if(blockedNames.has(name)||(/^on[a-z-]/.test(name)&&(bound||!name.startsWith('on-'))))issue(blocked,'active-attribute',a,{tag,name});
     const dynamic=bound||a.value.includes('{{');
     if(urlNames.has(name)) {
      if(!dynamic&&dangerousUrl(a.value))issue(blocked,'active-url',a,{tag,name});
      else if(!dynamic&&/^http:\/\//i.test(a.value.replace(/[\u0000-\u0020\u007f-\u009f]/g,'')))issue(blocked,'plaintext-url',a,{tag,name});
      else if(dynamic||name==='srcset'||name==='ping'||!safeStaticUrl(a.value))issue(review,'url-provenance',a,{tag,name,valueSha256:hash(a.value)});
     }
     if(name==='style'||name.startsWith('style.'))issue(review,'style-provenance',a,{tag,name,valueSha256:hash(a.value)});
    }
   }
   for(const key of ['children','cases','expression'])if(Array.isArray(n[key]))rawWalk(n[key],depth+1);
  }
 }
 rawWalk(rawNodes);
 const astSeen=new WeakSet();let astCount=0;
 const ignored=new Set(['sourceSpan','startSourceSpan','endSourceSpan','keySpan','valueSpan','nameSpan','handlerSpan','i18n','span','absoluteSpan','source','location','errors']);
 function expressionWalk(n,depth=0) {
  if(!n||typeof n!=='object'||astSeen.has(n))return;
  need(depth<=160&&++astCount<=400000,'oversized Angular binding AST');astSeen.add(n);
  if(typeof n.name==='string'&&('receiver' in n||'exp' in n&&'args' in n)) {
   expressions++;
   if(forbiddenMembers.has(n.name))blocked.push({id,rule:'unsafe-expression-member',member:n.name});
  }
  if('receiver' in n&&typeof n.key?.value==='string'&&forbiddenMembers.has(n.key.value)) {
   expressions++;blocked.push({id,rule:'unsafe-keyed-expression-member',member:n.key.value});
  }
  if(Array.isArray(n)){for(const x of n)expressionWalk(x,depth+1);return;}
  for(const [k,v] of Object.entries(n))if(!ignored.has(k))expressionWalk(v,depth+1);
 }
 need(Array.isArray(templateNodes),'invalid binding AST');expressionWalk(templateNodes);
 return {id,elements,attributes,expressions,blocked,review};
}
export function scanTemplate(compiler,text,id) {
 need(typeof text==='string'&&text.length<=MAX&&typeof id==='string','invalid template input');
 const raw=new compiler.HtmlParser().parse(text,id,{tokenizeBlocks:true,tokenizeLet:true,tokenizeExpansionForms:true});
 need(Array.isArray(raw.errors)&&raw.errors.length===0,'raw Angular parser error: '+id);
 const parsed=compiler.parseTemplate(text,id,{preserveWhitespaces:true});
 need(parsed.errors==null||Array.isArray(parsed.errors)&&parsed.errors.length===0,'Angular binding parser error: '+id);
 return scanParsed(raw.rootNodes,parsed.nodes,text,id);
}
export function realCanaries(compiler) {
 const positive=['@if (ready && allowed) { <button (click)="go()">{{ label }}</button> } @else { <p>none</p> }',
  '@for (item of items; track item.id) { <p>{{ item.name }}</p> }','<svg><path d="M0 0" /></svg>',
  '<img [src]="image()"><div [style.--brand-primary]="color"></div>'];
 let count=0;
 for(const [i,s] of positive.entries()) {const result=scanTemplate(compiler,s,'positive-'+i);need(result.blocked.length===0,'safe template canary rejected');if(i===3)need(result.review.length===2,'dynamic provenance not inventoried');count++;}
 // Rejection may occur in either real parser or in the security policy.
 for(const s of ['<script>alert(1)</script>','<iframe srcdoc="synthetic"></iframe>','<img src="x" onerror="bad()">',
  '<a href="java&#x73;cript:bad()">x</a>','<div [innerHTML]="raw"></div>',
  '<div [attr.srcdoc]="raw"></div>','<p>{{ bypassSecurityTrustHtml(raw) }}</p>','<p>{{ value + }}</p>',
  '<a href="http://example.test/">x</a>','<meta https-equiv="refresh" content="0">',
  '<script>document.body.innerHTML = value;</script>','<script>eval(value);</script>','<link href="https://example.test/a.css" rel="stylesheet">']) {
  let rejected=false;try{rejected=scanTemplate(compiler,s,'negative-canary').blocked.length>0;}catch(e){
   rejected=e instanceof Error&&/^C07-06 Angular security NO-GO: (?:raw Angular parser error|Angular binding parser error): negative-canary$/.test(e.message);
  }
  need(rejected,'unsafe template canary accepted');count++;
 }
 return count;
}
export async function runAngularAudit(root) {
 root=realpathSync(root);const rows=sourceTree(root);
 const pkg=JSON.parse(readExact(root,rows,'frontend/package.json'));
 const lock=JSON.parse(readExact(root,rows,'frontend/package-lock.json'));
 need(pkg.dependencies?.['@angular/compiler']===ANGULAR&&pkg.devDependencies?.typescript===TYPESCRIPT&&lock.packages?.['node_modules/@angular/compiler']?.version===ANGULAR&&lock.packages?.['node_modules/typescript']?.version===TYPESCRIPT,'locked parser version mismatch');
 const req=createRequire(join(root,'frontend/package.json'));
 const installed=realpathSync(join(root,'frontend/node_modules'));
 need(installed===join(root,'frontend/node_modules'),'parser install must be local');
 const resolved=name=>{const p=realpathSync(req.resolve(name));need(p.startsWith(installed+'/'),'parser resolved outside locked node_modules');return p;};
 const ts=req(resolved('typescript')),compiler=await import(pathToFileURL(resolved('@angular/compiler')).href);
 need(ts.version===TYPESCRIPT&&compiler.VERSION?.full===ANGULAR,'actual parser version mismatch');
 const nativeCanaries=realCanaries(compiler);
 console.log('PASS C07-06 Angular real parser canaries: '+nativeCanaries);
 const inv=inventory(ts,[...rows.keys()],p=>textOf(readExact(root,rows,p)));
 const results=[...inv.external.map(p=>scanTemplate(compiler,textOf(readExact(root,rows,p)),p)),...inv.inline.map(x=>scanTemplate(compiler,x.text,x.id))];
 const blockers=results.flatMap(x=>x.blocked),reviews=results.flatMap(x=>x.review);
 console.log('C07-06 Angular security inventory: '+JSON.stringify({compiler:ANGULAR,typescript:TYPESCRIPT,tsFiles:inv.files,components:inv.components,external:inv.external.length,inline:inv.inline.length,staticHtml:STATIC_HTML.size,blocked:blockers.length,review:reviews.length,manifestSha256:hash(results.map(x=>x.id+'\0'+rows.get(x.id.split('#')[0])).join('\n'))}));
 for(const row of results)console.log('C07-06 Angular AST coverage '+JSON.stringify({id:row.id,blob:rows.get(row.id.split('#')[0]),elements:row.elements,attributes:row.attributes,expressions:row.expressions}));
 for(const row of blockers)console.log('C07-06 Angular blocked '+JSON.stringify(row));
 for(const row of reviews)console.log('C07-06 Angular provenance review '+JSON.stringify(row));
 need(blockers.length===0,'unsafe Angular AST construct');
 const ledgerPath='docs/c07/C07_06_I02_ANGULAR_PROVENANCE.json';
 const ledgerFile=join(root,ledgerPath), ledgerStat=lstatSync(ledgerFile);
 need(ledgerStat.isFile()&&!ledgerStat.isSymbolicLink()&&realpathSync(ledgerFile)===ledgerFile&&ledgerStat.size<=MAX,'unsafe provenance ledger');
 const ledgerBytes=readFileSync(ledgerFile);
 need(blobHash(ledgerBytes)===git(root,['rev-parse','HEAD:'+ledgerPath]).trim(),'uncommitted provenance ledger');
 const proof=reconcileProvenance(reviews,JSON.parse(textOf(ledgerBytes)),rows,p=>readExact(root,rows,p));
 console.log('PASS C07-06 Angular exact provenance: '+JSON.stringify(proof));
 console.log('PASS C07-06 Angular native security checks and reviewed bindings; Semgrep reconciliation remains separate');
 return {commit:git(root,['rev-parse','HEAD']).trim(),compiler:ANGULAR,typescript:TYPESCRIPT,nativeCanaries,blocked:blockers.length,reviewed:proof.reviewed,
  htmlSemantics:['https-equiv','eval-detected','insecure-document-method','plaintext-http-link'],
  external:inv.external.map(path=>({path,sha:rows.get(path)}))};
}
if(process.argv[1]&&import.meta.url===pathToFileURL(resolve(process.argv[1])).href){
 try{need(process.argv.length===4&&process.argv[2]==='--run','invalid mode');await runAngularAudit(process.argv[3]);}
 catch(e){console.error(e instanceof Error&&/^C07-06 Angular (?:security|provenance) NO-GO:/.test(e.message)?e.message:'C07-06 Angular security NO-GO: parser, source or runtime failure');process.exitCode=1;}
}
