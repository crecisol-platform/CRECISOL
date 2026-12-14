import assert from 'node:assert/strict';
import { createServer, request } from 'node:http';
import { startPrivacyRelay } from './c06_07_privacy_relay.mjs';
import { createFactorReplacementCapture } from './c07_06_factor_replacement_capture.mjs';
const payload=JSON.stringify({challenge:'c'.repeat(64),enrollmentRequired:true,stepUpRequired:false});
const route='/api/v1/identity/factor/replace';
let calls=0, status=200, body=payload;
const upstream=createServer((req,res)=>{calls++;assert.equal(req.url,route);assert.equal(req.method,'POST');req.resume();req.on('end',()=>{res.writeHead(status,{'Cache-Control':'private, no-store','Content-Type':'application/json'});res.end(body);});});
await new Promise(resolve=>upstream.listen(0,'127.0.0.1',resolve));
const send=(port,host='tenant-a.example.test')=>new Promise((resolve,reject)=>{const req=request({host:'127.0.0.1',port,method:'POST',path:route,headers:{Host:host,'X-Crecisol-Browser':'1','Content-Length':0}},res=>{const chunks=[];res.on('data',c=>chunks.push(c));res.on('end',()=>resolve({status:res.statusCode,body:Buffer.concat(chunks).toString()}));});req.on('error',reject);req.end();});
let count=0;
try{
 let capture=createFactorReplacementCapture();capture.arm();let relay=await startPrivacyRelay(upstream.address().port,(...args)=>capture.observe(...args));
 let reply=await send(relay.port);await relay.drain();assert.deepEqual(reply,{status:200,body:payload});assert.deepEqual(capture.take(reply.status),{status:200,challenge:'c'.repeat(64)});assert.equal(calls,1);await relay.finish();count++;
 capture=createFactorReplacementCapture();capture.arm();status=401;body='';relay=await startPrivacyRelay(upstream.address().port,(...args)=>capture.observe(...args));reply=await send(relay.port);await relay.drain();assert.deepEqual(reply,{status:401,body:''});assert.equal(capture.take(reply.status).challenge,undefined);assert.equal(calls,2);await relay.finish();count++;
 capture=createFactorReplacementCapture();capture.arm();status=200;body=payload;relay=await startPrivacyRelay(upstream.address().port,(...args)=>capture.observe(...args));reply=await send(relay.port,'tenant-b.example.test');assert.equal(reply.body,payload);await assert.rejects(relay.drain(),/wrong browser wire boundary/);await relay.close();assert.equal(calls,3);count++;
 capture=createFactorReplacementCapture();capture.arm();relay=await startPrivacyRelay(upstream.address().port,(...args)=>capture.observe(...args));await send(relay.port);await send(relay.port);await assert.rejects(relay.drain(),/duplicate replacement response/);await relay.close();assert.equal(calls,5);count++;
 console.log('PASS '+count+' actual local HTTP relay cases; upstream synthetic, exact bytes forwarded, no retry');
}finally{await new Promise(resolve=>upstream.close(resolve));}
