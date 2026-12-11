#!/usr/bin/env node
// C07-05 reproducible source/graph guard. Read-only, no network or product authority.
import { execFileSync } from 'node:child_process';
function verifyMap(m,inv,des,req,model,prior,actualPins){
 const need=(v,msg)=>{if(!v)throw Error("C07-05 map NO-GO: "+msg)};
 const eq=(a,b)=>JSON.stringify(a)===JSON.stringify(b);
 const key=r=>r.method+" "+r.path;
 const all=[...m.route_rows,...m.additional_product_routes];
 need(m.chapter==="C07"&&m.microphase==="C07-05"&&m.scope==="AUDIT_TRACE_ONLY_NOT_AUTHORIZATION_OR_CERTIFICATION","scope");
 need(m.route_rows.length===127&&m.additional_product_routes.length===4&&all.length===131&&new Set(all.map(key)).size===131,"exact route set size");
 need(m.route_rows.every((r,i)=>Object.keys(inv.rows[i]).every(k=>eq(r[k],inv.rows[i][k]))&&r.method==="POST"),"exact inventory attributes");
 const extra=inv.other_program_routes.filter(r=>r.gate!=="disposable_harness_only_not_in_Program_cs");
 need(m.additional_product_routes.every((r,i)=>Object.keys(extra[i]).every(k=>eq(r[k],extra[i][k]))),"exact extra route attributes");
 need(new Set(m.route_rows.flatMap(r=>r.flags)).size===25&&m.composition.product_possible===131&&m.composition.max_simultaneous===130&&m.composition.identity_routes===127,"composition boundaries");
 need(m.harness_only.length===1&&m.harness_only[0].method==="GET"&&m.harness_only[0].path==="/api/v1/private/cases/{resourceId}"&&m.harness_only[0].gate==="disposable_harness_only_not_in_Program_cs"&&m.harness_only[0].evidence_class==="HARNESS_ONLY_NOT_PRODUCT"&&!all.some(r=>r.path===m.harness_only[0].path),"harness never product");
 need(m.controls.length===13&&m.controls.every((r,i)=>r.id===des.controls[i].id&&eq(r.requirement_ids,des.controls[i].requirements)&&eq(r.dependencies,des.controls[i].dependencies)&&r.scope===des.controls[i].scope&&r.components.length>0),"canonical SEC mapping");
 need(new Set(m.controls.flatMap(c=>c.requirement_ids)).size===25&&req.requirements.every(r=>m.controls.some(c=>c.requirement_ids.includes(r.id))),"all canonical requirements linked");
 const risks=new Set(model.risks.map(r=>r.id));need(risks.size===18&&m.route_rows.every(r=>r.risk_ids.every(id=>risks.has(id))),"canonical risks");
 const refs=Object.keys(m.source_pins);need(refs.length===72&&Object.keys(actualPins).length===72&&new Set(refs.map(k=>m.source_pins[k].path)).size===72,"unique pins");
 need(refs.every(k=>/^(backend|frontend|database|docs|qa|\.github)\/[A-Za-z0-9_./-]+$/.test(m.source_pins[k].path)&&!m.source_pins[k].path.split("/").includes("..")&&/^[0-9a-f]{40}$/.test(m.source_pins[k].blob)&&actualPins[k]===m.source_pins[k].blob),"actual Git blob matches");
 const component=k=>Object.hasOwn(m.source_pins,k);const control=k=>m.controls.some(c=>c.id===k);
 need(m.controls.every(c=>c.components.every(component))&&[...all,...m.harness_only].every(r=>r.component_refs.length>0&&r.component_refs.every(component)&&r.review_controls.length>0&&r.review_controls.every(control)),"known component/control links");
 need(all.every(r=>r.evidence_class==="REGISTRATION_ONLY_NOT_AUTHORIZATION"),"registration cannot grant authority");
 need(m.controls.filter(c=>["SEC-10","SEC-12"].includes(c.id)).every(c=>c.evidence_class==="FIXTURE_ONLY")&&m.source_pins.placement.kind==="CONTRACT_ONLY"&&m.source_pins.privateStore.kind==="HARNESS_ONLY","no fixture promotion");
 need(m.transversal.length===28&&m.transversal.every((r,i)=>r.id===req.transversal_acceptance[i].id&&r.criterion===req.transversal_acceptance[i].criterion&&eq(r.source_indices,req.transversal_acceptance[i].source_indices)&&eq(r.controls,des.transversal_acceptance.find(x=>x.id===r.id).controls)&&!!r.limit),"exact transversal");
 need(m.transversal.filter(r=>r.id.startsWith("COM-T")).length===18&&m.transversal.filter(r=>r.id.startsWith("COM-T")).every(r=>r.decision==="DEPENDENT_PENDING"),"18 commerce gates pending");
 need(m.dependent_uc.length===17&&m.dependent_uc.every((r,i)=>r.id===prior.use_cases[i].id&&r.status==="DEPENDENT_PENDING"),"17 UC gates pending");
 need(m.transversal.find(r=>r.id==="TEN-021").decision==="NO_APLICA_CURRENT_SURFACE_FUTURE_OBLIGATION"&&m.transversal.find(r=>r.id==="TEN-032").decision==="CONTRACT_ONLY_NO_ACTIVE_CONNECTION","surface scope");
 need(m.transversal.find(r=>r.id==="TEN-002").decision==="ACTIVE_POST_VERIFIED_PATCH_DELETE_NOT_REGISTERED"&&!all.some(r=>["PATCH","DELETE"].includes(r.method)),"exact active mutation method boundary");
 return true;
}

function hostileMutations(m,inv,des,req,model,prior,actualPins){
 const variants=[x=>x.route_rows.pop(),x=>x.route_rows[1]=x.route_rows[0],x=>x.route_rows[0].method="PATCH",x=>x.route_rows[0].flags.push("forged"),x=>x.route_rows[0].authority="admin",x=>x.route_rows[0].component_refs=["missing"],x=>x.route_rows[0].evidence_class="AUTHORIZATION_PASS",x=>x.additional_product_routes[0].path="/api/v1/private/cases/{resourceId}",x=>x.harness_only[0].evidence_class="PRODUCT",x=>x.controls.pop(),x=>x.controls[0].requirement_ids=[],x=>x.source_pins.root.blob="0".repeat(40),x=>x.transversal.pop(),x=>x.transversal.find(r=>r.id==="COM-T01").decision="PASS",x=>x.dependent_uc[0].status="PASS",x=>x.transversal.find(r=>r.id==="TEN-021").decision="PASS",x=>x.transversal.find(r=>r.id==="TEN-032").decision="PASS",x=>x.composition.max_simultaneous=131,x=>x.controls.find(c=>c.id==="SEC-10").evidence_class="PRODUCT",x=>x.source_pins.privateStore.kind="PRODUCT",x=>x.transversal.find(r=>r.id==="TEN-002").decision="ALL_METHODS_TESTED"];
 let count=0;for(const mutate of variants){let v=JSON.parse(JSON.stringify(m));mutate(v);try{verifyMap(v,inv,des,req,model,prior,actualPins)}catch{count++}}
 if(count!==variants.length)throw Error("C07-05 map hostile mutation accepted");
 return count;
}

const ref=process.argv[2] ?? 'HEAD';
const git=(...args)=>execFileSync('git',args,{encoding:'utf8',maxBuffer:16*1024*1024});
const commit=git('rev-parse','--verify','--end-of-options',ref+'^{commit}').trim();
if(!/^[0-9a-f]{40}$/.test(commit))throw Error('Invalid commit');
const load=path=>JSON.parse(git('show',commit+':'+path));
const m=load('docs/c07/C07_05_MAPA_COMPONENTES.json');
const approved='0c5e22c2733c0823645702ecc7888bfa65977f36';
if(m.I02_candidate!==approved)throw Error('Unexpected audited source baseline');
const actualPins={};
for(const [id,pin] of Object.entries(m.source_pins)){
 if(!/^(backend|frontend|database|docs|qa|\.github)\/[A-Za-z0-9_./-]+$/.test(pin.path)||pin.path.split('/').includes('..'))throw Error('Invalid pin path');
 const baseline=git('rev-parse',approved+':'+pin.path).trim();
 actualPins[id]=git('rev-parse',commit+':'+pin.path).trim();
 if(baseline!==pin.blob||actualPins[id]!==baseline)throw Error('Audited blob drift: '+pin.path);
}
const args=[m,load('docs/c07/C07_03_I08_INVENTARIO_IDENTIDAD.json'),load('docs/c07/C07_02_DISENO_CONTROLES.json'),load('docs/c07/C07_01_MATRIZ_REQUISITOS.json'),load('docs/c07/C07_02_MODELO_AMENAZAS_INCIDENTES.json'),load('docs/c07/C07_04_I01_MATRIZ_PRUEBAS.json'),actualPins];
verifyMap(...args);
const rejected=hostileMutations(...args);
console.log('PASS C07-05 map: 131 possible product routes, 1 isolated GET, 13 SEC, 25 requirements, 28 criteria, 17 future UC, 72 exact blobs; '+rejected+' hostile mutations rejected; no authorization claim');
