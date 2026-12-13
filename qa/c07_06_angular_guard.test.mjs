import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { inventory, scanParsed, scanTemplate, realCanaries } from './c07_06_angular_guard.mjs';
const req=createRequire(import.meta.url);
// Local fixture mode may use a different TypeScript compiler. The actual gate
// checks the exact locked runtime before accepting any real-source evidence.
const ts=req(process.argv[2]??'typescript');
let n=0;
function check(fn){fn();n++;}
const p='frontend/src/app/example.component.ts',h='frontend/src/app/example.component.html';
const external="import {Component as C} from '@angular/core'; @C({selector:'x-a', templateUrl:'./example.component.html'}) export class A {}";
const inline="import * as ng from '@angular/core'; @ng.Component({template:`<p>{{ value }}</p>`}) export class B {}";
function inv(s=external,extra=inline,html=true){const files=new Map([[p,s],['frontend/src/app/other.ts',extra]]);if(html)files.set(h,'<p>ok</p>');return inventory(ts,[...files.keys()],x=>files.get(x));}
check(()=>{const x=inv();assert.equal(x.components,2);assert.equal(x.files,2);assert.deepEqual(x.external,[h]);assert.equal(x.inline[0].text,'<p>{{ value }}</p>');});
check(()=>assert.equal(inv(external.replace('templateUrl','template').replace('./example.component.html','<p>ok</p>'),inline,false).inline.length,2));
for(const s of [external.replace("'./example.component.html'","'https://example.test/file.html'"),external.replace("'./example.component.html'","'../example.component.html'"),external.replace("'./example.component.html'","templatePath"),external.replace("selector:'x-a',","...other,"),external.replace("selector:'x-a',","template:'x',"),external.replace("selector:'x-a',","['selector']:'x-a',"),external.replace("selector:'x-a',","templateUrl:'./example.component.html',"),external.replace("import {Component as C} from '@angular/core';","import {Component as C} from 'untrusted';"),external.replace("export class A {}","export class A { invalid( }"),external.replace("'./example.component.html'","'./missing.html'")])check(()=>assert.throws(()=>inv(s)));
check(()=>assert.throws(()=>inv(external,inline,false)));
check(()=>assert.throws(()=>inv(external,inline.replace('`<p>{{ value }}</p>`','`<p>${value}</p>`'))));
check(()=>assert.throws(()=>inventory(ts,[p,p],()=>external)));
check(()=>assert.throws(()=>inventory(ts,['frontend/src/../bad.ts'],()=>external)));
const text='x'.repeat(500);
const span=(offset=1,end=4)=>({start:{offset,line:0},end:{offset:end,line:0}});
const attr=(name,value)=>({name,value,sourceSpan:span()});
const el=(name,attrs=[],children=[])=>({name,attrs,children,sourceSpan:span(0,100)});
const expr=(name)=>({name,receiver:{},sourceSpan:span()});
const scan=(raw,ast=[])=>scanParsed(raw,ast,text,'synthetic');
check(()=>assert.equal(scan([el('button',[attr('(click)','go()')])]).blocked.length,0));
check(()=>assert.equal(scan([el('img',[attr('[src]','qr()')]),el('div',[attr('[style.--brand-primary]','color')])]).review.length,2));
check(()=>assert.equal(scan([el('a',[attr('href','#main')]),el('a',[attr('href','/account')])]).review.length,0));
check(()=>assert.equal(scan([el('a',[attr('href','http://example.test')])]).blocked[0].rule,'plaintext-url'));
check(()=>assert.equal(scan([el('img',[attr('src','HtTp://example.test/a.png')])]).blocked[0].rule,'plaintext-url'));
check(()=>assert.equal(scan([el('a',[attr('href','https://example.test')]),el('a',[attr('href','//example.test')]),el('img',[attr('srcset','a 1x, b 2x')])]).review.length,3));
for(const tag of ['script','IFRAME','object','embed','base','style','link','meta',':svg:foreignObject'])check(()=>assert.equal(scan([el(tag)]).blocked[0].rule,'active-tag'));
for(const name of ['onerror','ONCLICK','[innerHTML]','[attr.outerHTML]','bind-srcdoc','[(srcdoc)]','[attr.onclick]','ngNonBindable','is','[on-click]'])check(()=>assert.equal(scan([el('div',[attr(name,'x')])]).blocked[0].rule,'active-attribute'));
for(const url of ['javascript:fixture','JaVa\nScRiPt:fixture','vbscript:fixture','file:///fixture','data:text/html,fixture','data:image/svg+xml;base64,fixture'])check(()=>assert.equal(scan([el('a',[attr('href',url)])]).blocked[0].rule,'active-url'));
for(const name of ['bypassSecurityTrustHtml','bypassSecurityTrustUrl','eval','window','innerHTML'])check(()=>assert.equal(scan([], [{ast:expr(name)}]).blocked[0].rule,'unsafe-expression-member'));
check(()=>assert.equal(scan([],[{receiver:{},key:{value:'constructor'}}]).blocked[0].rule,'unsafe-keyed-expression-member'));
check(()=>assert.throws(()=>scan([{unknown:true,sourceSpan:span()}])));
check(()=>assert.equal(scan([{name:'if',children:[el('div',[attr('[attr.xlink:href]','value')])],sourceSpan:span()}]).review.length,1));
check(()=>assert.equal(scan([{cases:[{expression:[el('iframe')],sourceSpan:span()}],sourceSpan:span()}]).blocked.length,1));
check(()=>assert.throws(()=>scan([el('a',[attr('href','x'),attr('HREF','y')])])));
check(()=>assert.throws(()=>scan([{...el('p'),sourceSpan:span(0,501)}])));
check(()=>{const x=el('p');x.children.push(x);assert.throws(()=>scan([x]));});
check(()=>{let x=el('p');for(let i=0;i<130;i++)x=el('p',[],[x]);assert.throws(()=>scan([x]));});
// Mock parser adapters test orchestration only, not Angular parser semantics.
const fake={HtmlParser:class{parse(){return {rootNodes:[el('img',[attr('[src]','x')])],errors:[]};}},parseTemplate(){return {nodes:[{ast:expr('safe')}],errors:null};}};
check(()=>assert.equal(scanTemplate(fake,text,'mock').review.length,1));
check(()=>assert.throws(()=>scanTemplate({...fake,HtmlParser:class{parse(){return {errors:[{}]};}}},text,'mock')));
check(()=>assert.throws(()=>scanTemplate({...fake,parseTemplate(){return {errors:[{}]};}},text,'mock')));
console.log(`PASS C07-06 Angular inventory/security policy: ${n} controls; TypeScript ${ts.version} real parser on synthetic TS; synthetic Angular AST only`);
