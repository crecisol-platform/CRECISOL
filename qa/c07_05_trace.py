#!/usr/bin/env python3
"""C07-05 I01: independent canonical graph/receipt provenance guard.
No network, deployment, product write or certification decision.
"""
import argparse
import copy
import json
from pathlib import Path
import re
import subprocess

BASE = 'dfb8b22093346df49e63fc362b274c62c0caf7bf'
HISTORICAL_GET = 'f7144dcdff088cd8fbb3f0cd71d5abf57813ee73'
SOURCE = 'docs/c07/C07_01_FUENTE_CANONICA.json'
REQ = 'docs/c07/C07_01_MATRIZ_REQUISITOS.json'
DESIGN = 'docs/c07/C07_02_DISENO_CONTROLES.json'
THREAT = 'docs/c07/C07_02_MODELO_AMENAZAS_INCIDENTES.json'
PRIOR = 'docs/c07/C07_04_I01_MATRIZ_PRUEBAS.json'
DEBT = 'docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json'
INVENTORY = 'docs/c07/C07_03_I08_INVENTARIO_IDENTIDAD.json'
PROGRAM = 'backend/src/Crecisol.Api/Program.cs'
REPORT = 'docs/c07/C07_05_I01_AUDITORIA_TRAZABILIDAD.md'
PATHS = {REPORT, 'qa/c07_05_trace.py', '.github/workflows/c07-05-trace.yml',
         'qa/c07_05_get_neutral/Program.cs',
         'qa/c07_05_get_neutral/Crecisol.C07NeutralGet.Tests.csproj'}
PINS = {
    SOURCE:'7685fb587b257afc511c1efae59c7ff7a11a1c12',
    REQ:'1ca5bd5bd3c8372e0dfd1b7f34f84512e6f0f006',
    DESIGN:'cab760d38b3147fcc86e8cbd20f02176096ff151',
    THREAT:'d1370cb4b581869d2abe62d33fdf38e3d8d2215f',
    PRIOR:'c9c29133d0cb6fe06a8a643e68407ccb9919ea61',
    DEBT:'0477a74ad88280fc0e9b6b8d20ecd26347239f1f',
    INVENTORY:'dcae838833afead71f81bbb69a71fd2ffcde2a07',
    PROGRAM:'c4805ef4c641ec20b19800fb688d35518948dba4',
    'docs/ESTADO_VIGENTE_CAPITULOS.md':'fe2c4d08117d210a5ca61e76bf146ff34714c796',
    'docs/c07/C07_04_ACTA_PRUEBAS_LOCALES_2026_12_11.md':'a2a041056d9c0ad572536d9d8250c8470f157b07',
    'docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx':'fe7aaab60b603f1844e18666e2f99c0ea97e86e9',
    'docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf':'93c8412b2450e85a882b622e7a012477c61c2359',
}
GET_PINS = {
 'backend/tests/Crecisol.NeutralRegistration.IntegrationTests/LocalMfaPrivateHttpHarness.cs':'63385eafb65d142083353ae8676be53c48bd4206',
 'backend/tests/Crecisol.NeutralRegistration.IntegrationTests/LocalMfaPrivateResourceHarness.cs':'524cb4e4d269ca86914234858cee596a91f9bab8',
 'backend/src/Crecisol.Api/Contracts/PrivateResourceHttpRead.cs':'29c89dd7327c4097644d4a9710f1d114a75b3003',
 'backend/src/Crecisol.Api/Contracts/VerifiedPrivateResourceHostCatalog.cs':'bf9e5a2cc13f7658bf877bc19c8f8200fe2a02dc',
 'backend/src/Crecisol.Api/Modules/Identity/PrivateResourceReadModule.cs':'e2dd6ce7137598aeb062836aa5a08eb935544fd4',
 'backend/src/Crecisol.Application/Tenancy/ReadMfaAuthorizedPrivateResource.cs':'183a9f86d5abf8404af5b8a508f71092b62642b2',
 'backend/src/Crecisol.Infrastructure/Tenancy/MySqlDisposableMfaPrivateResourceStore.cs':'2daed854b0e11d3b28dfcbbebd557dd8a191a0d9',
 'database/tests/fixtures/c05_05_private_resource_authorization_fixture.sql':'a7870bc5ecc4194c7621c85edf28003e84cba636',
}
REQ_IDS = {f'C07-REQ-{i:03}' for i in range(1,11)} | {f'C07-P0-{i:03}' for i in range(1,9)} | {f'C07-X-{i:03}' for i in range(1,8)}
SEC_IDS = {f'SEC-{i:02}' for i in range(1,14)}
RISK_IDS = {f'R-P0-{i:02}' for i in range(1,9)} | {f'R-{i:02}' for i in range(9,19)}
UC_IDS = {f'UC-{i:03}' for i in range(19,36)}
TRANS_IDS = {f'TEN-{i:03}' for i in (1,2,8,9,10,21,32)} | {f'COM-T{i:02}' for i in range(1,19)} | {'D-00','D-01','D-02'}
DEBT_IDS = {'authorization.role.assign','authorization.role.delegate','authorization.role.revoke','privacy.subject.access','privacy.subject.rectify','privacy.subject.erase','privacy.subject.object'}
EVIDENCE_IDS = {'inventory','history','deps','tenant_read','tenant_negative','tenant_mutation','tenant_sessions','audit_read','audit_write','audit_export','audit_metadata','quota','custody','runbooks','restore','dependent','integrated','sha1','dedicated_denial','transport'}


def need(ok, reason):
    if not ok:
        raise ValueError('C07-05 trace NO-GO: '+reason)


def exact(rows, expected, label):
    need(len(rows)==len(expected) and {r['id'] for r in rows}==expected, label+' exact IDs')
    return {r['id']:r for r in rows}


def debt_rows(value):
    if isinstance(value,dict):
        if value.get('action_id') in DEBT_IDS:
            yield value
        for child in value.values():
            yield from debt_rows(child)
    elif isinstance(value,list):
        for child in value:
            yield from debt_rows(child)


def validate(source, req, design, threat, prior, debt, inventory):
    requirements=exact(req['requirements'],REQ_IDS,'requirements')
    coverage=exact(design['requirement_coverage'],REQ_IDS,'coverage')
    controls=exact(design['controls'],SEC_IDS,'controls')
    risks=exact(threat['risks'],RISK_IDS,'risks')
    trans=exact(req['transversal_acceptance'],TRANS_IDS,'transversal requirements')
    designed=exact(design['transversal_acceptance'],TRANS_IDS,'transversal design')
    source_indices=[x['index'] for x in source['chapter_paragraphs']]
    need(source_indices==list(range(1972,2071)), 'exact 99 canonical paragraphs')
    assigned=[i for row in requirements.values() for i in row['source_indices']]
    need(len(assigned)==99 and set(assigned)==set(source_indices),'exact requirement partition, no omissions/duplicates')
    for rid,r in requirements.items():
        d=coverage[rid]
        need(d['source_indices']==r['source_indices'] and bool(r['acceptance_positive']) and bool(r['acceptance_negative']),rid+' exact source and criteria')
        need(bool(d['controls']) and len(d['controls'])==len(set(d['controls'])),rid+' control links')
        need(set(d['controls'])=={cid for cid,c in controls.items() if rid in c['requirements']},rid+' reciprocal links')
    for cid,c in controls.items():
        need(bool(c['requirements']) and set(c['requirements'])<=REQ_IDS,cid+' valid requirements')
    for tid,t in trans.items():
        d=designed[tid]
        need(t['source_indices']==d['source_indices'] and t['criterion']==d['criterion'],tid+' exact criterion')
        need(bool(d['controls']) and set(d['controls'])<=SEC_IDS,tid+' controls')
        if tid.startswith('COM-T'):
            need(t['status']==d['status']=='NOT_EXECUTED_C07' and d['phase']=='DEPENDENT_MODULE_ACCEPTANCE',tid+' future criterion not promoted')
    assets={r['id'] for r in threat['assets']}; boundaries={r['id'] for r in threat['boundaries']}; actors={r['id'] for r in threat['actors']}
    need(len(assets)==11 and len(boundaries)==10 and len(actors)==7,'exact asset/frontier/actor counts')
    for rid,r in risks.items():
        need(bool(r['assets']) and set(r['assets'])<=assets and bool(r['boundaries']) and set(r['boundaries'])<=boundaries and r['actor'] in actors,rid+' threat links')
        need(bool(r['controls']) and set(r['controls'])<=SEC_IDS and bool(r['owner']) and bool(r['negative']),rid+' owner/control/negative')
    exact(threat['runbooks'],{f'RB-{i:02}' for i in range(1,6)},'runbooks')
    ucs=threat['uc_scope']['ids']; need(len(ucs)==17 and set(ucs)==UC_IDS,'exact 17 dependent UC')
    exact(prior['use_cases'],UC_IDS,'prior UC')
    need(all(r['status']=='DEPENDENT_PENDING' for r in prior['use_cases']),'no operational UC activation')
    exact(prior['transversal'],TRANS_IDS,'prior transversal')
    need(all(r['status']=='DEPENDENT_PENDING' for r in prior['transversal'] if r['id'].startswith('COM-T')),'no commercial acceptance from fixtures')
    exact(prior['requirements'],REQ_IDS,'prior requirement')
    exact(prior['controls'],SEC_IDS,'prior control')
    need(prior['certified'] is False,'original I01 is historical, not a new certification')
    need(set(prior['evidence'])==EVIDENCE_IDS,'20 exact historical receipt references')
    for item in prior['evidence'].values():
        need(re.fullmatch('[0-9a-f]{40}',item['sha']) is not None and type(item['run']) is int and item['run']>0 and type(item['job']) is int and item['job']>0 and item['marker'].startswith('PASS '),'well-formed evidence locator')
    obligations=list(debt_rows(debt))
    need(len(obligations)==7 and {x['action_id'] for x in obligations}==DEBT_IDS and all(x['status']=='closed_not_activated' for x in obligations),'seven C06 obligations remain closed')
    rows=inventory['rows']; keys=[(r['method'],r['path']) for r in rows]
    need(len(keys)==127 and len(set(keys))==127,'exact unique identity routes')
    need(keys.count(('POST','/api/v1/identity/private/read'))==1,'active POST identity private read')
    get_key=('GET','/api/v1/private/cases/{resourceId}')
    extra=[r for r in inventory['other_program_routes'] if (r['method'],r['path'])==get_key]
    need(get_key not in keys and len(extra)==1 and extra[0]['gate']=='disposable_harness_only_not_in_Program_cs','GET private harness is not a product route')


def fixture():
    # Synthetic graph: tests validator behavior, not project acceptance.
    ids=sorted(REQ_IDS); ctrls=sorted(SEC_IDS)
    groups={k:[] for k in ids}
    for i in range(1972,2071): groups[ids[(i-1972)%len(ids)]].append(i)
    rr=[{'id':k,'source_indices':groups[k],'acceptance_positive':'fixture','acceptance_negative':'fixture'} for k in ids]
    cc=[{'id':k,'source_indices':groups[k],'controls':[ctrls[i%len(ctrls)]]} for i,k in enumerate(ids)]
    cs=[{'id':k,'requirements':[r['id'] for r in cc if k in r['controls']]} for k in ctrls]
    tr=[{'id':k,'source_indices':[i],'criterion':'fixture','status':'NOT_EXECUTED_C07','phase':'DEPENDENT_MODULE_ACCEPTANCE' if k.startswith('COM-T') else 'LOCAL','controls':['SEC-01']} for i,k in enumerate(sorted(TRANS_IDS))]
    risks=[{'id':k,'assets':['AS-01'],'boundaries':['TB-01'],'actor':'ACT-01','controls':['SEC-01'],'owner':'fixture','negative':'fixture'} for k in sorted(RISK_IDS)]
    uc=[{'id':k,'status':'DEPENDENT_PENDING'} for k in sorted(UC_IDS)]
    prior={'certified':False,'use_cases':uc,'requirements':rr,'controls':cs,'transversal':[dict(r,status='DEPENDENT_PENDING' if r['id'].startswith('COM-T') else 'REUSED_LOCAL') for r in tr], 'evidence':{k:{'sha':'a'*40,'run':i+1,'job':i+1,'marker':'PASS fixture'} for i,k in enumerate(sorted(EVIDENCE_IDS))}}
    model={'risks':risks,'assets':[{'id':f'AS-{i:02}'} for i in range(1,12)],'boundaries':[{'id':f'TB-{i:02}'} for i in range(1,11)],'actors':[{'id':f'ACT-{i:02}'} for i in range(1,8)],'runbooks':[{'id':f'RB-{i:02}'} for i in range(1,6)],'uc_scope':{'ids':sorted(UC_IDS)}}
    debt={'rows':[{'action_id':k,'status':'closed_not_activated'} for k in sorted(DEBT_IDS)]}
    inv={'rows':[{'method':'POST','path':'/api/v1/identity/private/read'}]+[{'method':'POST','path':f'/fixture/{i}'} for i in range(126)],'other_program_routes':[{'method':'GET','path':'/api/v1/private/cases/{resourceId}','gate':'disposable_harness_only_not_in_Program_cs'}]}
    return ({'chapter_paragraphs':[{'index':i} for i in range(1972,2071)]},{'requirements':rr,'transversal_acceptance':tr},{'requirement_coverage':cc,'controls':cs,'transversal_acceptance':copy.deepcopy(tr)},model,prior,debt,inv)


def self_test():
    validate(*fixture())
    mutants=[lambda x:x[0]['chapter_paragraphs'].pop(),lambda x:x[1]['requirements'].pop(),
             lambda x:x[1]['requirements'][0]['source_indices'].append(1972),
             lambda x:x[2]['requirement_coverage'][0].update(controls=['SEC-99']),
             lambda x:x[2]['controls'][0]['requirements'].clear(),
             lambda x:x[2]['transversal_acceptance'][0].update(criterion='changed'),
             lambda x:next(r for r in x[2]['transversal_acceptance'] if r['id']=='COM-T01').update(status='PASS'),
             lambda x:x[3]['risks'][0].update(assets=['AS-99']),
             lambda x:x[3]['runbooks'].pop(),lambda x:x[3]['uc_scope']['ids'].pop(),
             lambda x:x[4]['use_cases'][0].update(status='PASS'),
             lambda x:x[4]['evidence'].pop('tenant_read'),
             lambda x:x[4]['evidence']['tenant_read'].update(job=0),
             lambda x:x[5]['rows'][0].update(status='active'),
             lambda x:x[6]['other_program_routes'][0].update(gate='product'),
             lambda x:x[6]['rows'].append(copy.deepcopy(x[6]['rows'][0]))]
    for mutate in mutants:
        data=fixture(); mutate(data)
        try: validate(*data)
        except ValueError: continue
        raise RuntimeError('hostile trace mutation accepted')
    print(f'PASS C07-05 trace self-test: {len(mutants)} hostile graph mutations rejected; synthetic graph only')


def run():
    root=Path(__file__).resolve().parents[1]
    def git(*args):
        return subprocess.check_output(['git',*args],cwd=root).decode('utf-8')
    def blob(ref,path): return git('rev-parse',ref+':'+path).strip()
    def load(path): return json.loads(git('show','HEAD:'+path))
    need(git('merge-base',BASE,'HEAD').strip()==BASE,'authorized base ancestor')
    delta=git('diff','--name-status','--no-renames',BASE,'HEAD').splitlines()
    need(len(delta)==len(PATHS) and set(delta)=={'A\t'+p for p in PATHS},'exact additive QA/documentation delta')
    prior=load(PRIOR)
    for path,sha in {**PINS,**prior['source_pins'],**GET_PINS}.items():
        need(blob(BASE,path)==blob('HEAD',path)==sha,'pinned source drift: '+path)
    for path,sha in GET_PINS.items():
        need(blob(HISTORICAL_GET,path)==sha,'historical GET source drift: '+path)
    validate(load(SOURCE),load(REQ),load(DESIGN),load(THREAT),prior,load(DEBT),load(INVENTORY))
    need('MapMfaVerifiedPrivateResourceRead' not in git('show','HEAD:'+PROGRAM),'private GET not registered in product')
    report=git('show','HEAD:'+REPORT)
    for rid in REQ_IDS:
        need(report.count('| '+rid+' |')==1,'one direct audit row per requirement: '+rid)
    for marker in ('TEN-001','TEN-021','TEN-032','NO CERTIFICADA','20/20','6/6','43740669572','132892898484'):
        need(marker in report,'audit limitation/provenance missing: '+marker)
    print('PASS C07-05 trace actual: 99 paragraphs, 25 requirements, 13 SEC, 18 risks, 28 criteria, 17 UC, 5 runbooks; 20 prior receipt locators; 8 historical GET source pins; no certification')


if __name__=='__main__':
    parser=argparse.ArgumentParser(); mode=parser.add_mutually_exclusive_group(required=True)
    mode.add_argument('--self-test',action='store_true');mode.add_argument('--run',action='store_true')
    args=parser.parse_args();self_test()
    if args.run: run()
