#!/usr/bin/env python3
"""C07-04: measure the actual local quota-maintenance SQL, never a live DB."""
import argparse
import json
import math
import os
from pathlib import Path
import re
import secrets
import subprocess
import time

IMAGE = 'mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902'
DOCKER = ['docker', '--host', 'unix:///var/run/docker.sock']
DDL = {
    'c04_tenant_catalog': ('database/migrations/001_c05_identity_operational.sql', 'b551e8896f61c38af4896b6b4adf05027ddb05cb'),
    'c05_identity_attempt_quota': ('database/migrations/006_c05_operational_identity_flow.sql', '8693bd5ecc648c029cf3b6de4adfd68716edfa10'),
    'c05_platform_attempt_quota': ('database/migrations/011_c05_platform_recovery.sql', '91ab028d1425905e0cc7f7aad05167c57f3bed31'),
    'c05_identity_abuse_signal': ('database/migrations/013_c05_abuse_signals.sql', 'f39f023725a2d98cfee46cc94500f03cefaecd50'),
}
OPERATION = ('database/operations/c07_quota_maintenance_local.sql', '294debaba35217aa5c8f2cdc0b68b0cb9d6f27e4')
A, B = ('00000000000000000000000000000001', '00000000000000000000000000000002')
SAMPLES, WARMUP, LIMIT_US = 40, 5, 300_000


def need(ok, message):
    if not ok:
        raise RuntimeError(message)


def extract_ddl(source, table):
    need(table in DDL, 'unknown DDL table')
    matches = re.findall(r'(?m)^CREATE TABLE ' + re.escape(table) + r'\s*\([\s\S]*?\) ENGINE=InnoDB;', source)
    need(len(matches) == 1, 'missing or ambiguous exact table DDL')
    return matches[0]


def exact_delete(source, realm, cutoff, tenant=None):
    need(type(cutoff) is int and cutoff > 0, 'invalid fixture cutoff')
    need(realm in ('tenant', 'platform'), 'unknown realm')
    table = 'c05_identity_attempt_quota' if realm == 'tenant' else 'c05_platform_attempt_quota'
    matches = re.findall(r'(?m)^ DELETE FROM ' + table + r'\n[\s\S]*?LIMIT 500;', source)
    need(len(matches) == 1, 'missing or ambiguous actual delete')
    statement = matches[0].strip()
    need(statement.count('p_before') == 1, 'unexpected cutoff parameter')
    statement = statement.replace('p_before', str(cutoff))
    if realm == 'tenant':
        need(tenant in (A, B) and statement.count('p_tenant') == 1, 'unexpected tenant parameter')
        statement = statement.replace('p_tenant', "UNHEX('" + tenant + "')")
    else:
        need(tenant is None and 'p_tenant' not in statement, 'platform statement includes tenant')
    return 'EXPLAIN FORMAT=JSON ' + statement


def plan_summary(plan, realm, dense_platform=False, require_expiry=False):
    table = 'c05_identity_attempt_quota' if realm == 'tenant' else 'c05_platform_attempt_quota'
    expiry = 'ix_c07_tenant_quota_expiry' if realm == 'tenant' else 'ix_c07_platform_quota_expiry'
    nodes = []
    def visit(item):
        if isinstance(item, dict):
            if item.get('table_name') == table:
                nodes.append(item)
            for value in item.values():
                visit(value)
        elif isinstance(item, list):
            for value in item:
                visit(value)
    visit(plan)
    need(len(nodes) == 1, 'main table plan missing or ambiguous')
    node = nodes[0]
    key, access = node.get('key'), node.get('access_type')
    indexed = key in (expiry, 'PRIMARY') and access in ('range', 'ref', 'eq_ref', 'index', 'const')
    # The optimizer may prefer a scan when 80% of a small, dedicated fixture
    # table is eligible. Never call that indexed; tenant and selective cases
    # remain strict, and dense acceptance also requires measured latency.
    dense_scan = realm == 'platform' and dense_platform is True and not require_expiry and access == 'ALL' and key in (None, '')
    need(indexed or dense_scan, f'unacceptable maintenance plan: realm={realm} key={key} access={access}')
    if require_expiry:
        parts = node.get('used_key_parts') or []
        scoped_primary = realm == 'tenant' and key == 'PRIMARY' and parts[:1] == ['tenant_id']
        need((key == expiry or scoped_primary) and access in ('range', 'ref', 'eq_ref', 'const'), f'unacceptable selective range: {realm} {key} {access} parts={parts}')
    possible = node.get('possible_keys') or []
    # Record actual selected key, not merely available index. The final size
    # and latency are independent gates; a chosen PRIMARY is not reported as expiry.
    return key or 'NONE', access, expiry in possible or key == expiry


def dense_platform_fixture(raw, cutoff, size):
    need(size in (1000,10000), 'unexpected dense fixture size')
    platform = [line.split('\t') for line in raw.splitlines() if line.startswith('P\t')]
    need(len(platform)==size and all(len(row)==4 for row in platform), 'unexpected platform snapshot size')
    return sum(int(row[2])<cutoff for row in platform)*5==size*4


def optimizer_self_test():
    scan={'table_name':'c05_platform_attempt_quota','access_type':'ALL'}
    tenant_scan={'table_name':'c05_identity_attempt_quota','access_type':'ALL'}
    need(plan_summary(scan,'platform',dense_platform=True)==('NONE','ALL',False),'dense scan mislabeled')
    sparse={'table_name':'c05_platform_attempt_quota','key':'ix_c07_platform_quota_expiry','access_type':'range'}
    need(plan_summary(sparse,'platform',require_expiry=True)==('ix_c07_platform_quota_expiry','range',True),'sparse plan rejected')
    sample='\n'.join(f'P\t{i:064X}\t{1 if i<800 else 9}\t1' for i in range(1000))
    need(dense_platform_fixture(sample,5,1000) and not dense_platform_fixture(sample,1,1000),'density oracle')
    invalid=[lambda:plan_summary(scan,'platform'),lambda:plan_summary(tenant_scan,'tenant',dense_platform=True),
             lambda:plan_summary(scan,'platform',dense_platform=True,require_expiry=True),
             lambda:plan_summary({'table_name':'c05_platform_attempt_quota','key':'PRIMARY','access_type':'index'},'platform',require_expiry=True),
             lambda:plan_summary({'table_name':'c05_platform_attempt_quota','key':'unreviewed','access_type':'range'},'platform',dense_platform=True),
             lambda:dense_platform_fixture(sample,5,10000)]
    for reject in invalid:
        try:
            reject()
        except RuntimeError:
            continue
        raise RuntimeError('optimizer negative accepted')
    print('PASS C07-04 I06 optimizer: 6 invalid plans or densities rejected; dense scan explicitly distinguished; selective expiry or verified tenant prefix required')


def metrics(raw, expected_count=500):
    need(type(expected_count) is int and 0<expected_count<=500, 'invalid expected batch count')
    lines = raw.splitlines()
    need(len(lines) == 2 * (WARMUP + SAMPLES), 'missing or extra measurements')
    values = []
    for count, elapsed in zip(lines[::2], lines[1::2]):
        need(count == str(expected_count), 'maintenance did not delete the exact bounded batch')
        need(elapsed.isascii() and elapsed.isdecimal() and int(elapsed) > 0, 'invalid duration')
        values.append(int(elapsed))
    ordered = sorted(values[WARMUP:])
    def percentile(fraction):
        return ordered[math.ceil(fraction * len(ordered)) - 1]
    p50, p95 = percentile(.50), percentile(.95)
    need(p95 <= LIMIT_US, 'p95 exceeds 300 ms local target')
    return p50, p95, ordered[-1]


def batch_sql(realm, cutoff, tenant=None):
    need(type(cutoff) is int and cutoff > 0, 'invalid cutoff')
    if realm == 'tenant':
        need(tenant in (A, B), 'invalid tenant fixture')
        command = f"CALL c07_prune_tenant_quota(UNHEX('{tenant}'),{cutoff});"
    else:
        need(realm == 'platform' and tenant is None, 'invalid realm fixture')
        command = f'CALL c07_prune_platform_quota({cutoff});'
    return "SET time_zone='+00:00';\n" + ('START TRANSACTION; SET @t0=SYSDATE(6); ' + command +
        '\nSELECT TIMESTAMPDIFF(MICROSECOND,@t0,SYSDATE(6)); ROLLBACK;\n') * (WARMUP + SAMPLES)


def seed_sql(size, now):
    need(size in (1000, 10000) and type(now) is int and now > 3000, 'invalid fixture scale/clock')
    cutoff = now - 2880
    seq = f'WITH RECURSIVE seq(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM seq WHERE n<{size}) '
    window = f'CASE WHEN MOD(n,5)=0 THEN {now-10} ELSE {cutoff-100}+MOD(n,60) END'
    return f"""SET time_zone='+00:00'; SET SESSION cte_max_recursion_depth=10001;
DELETE FROM c05_identity_abuse_signal; DELETE FROM c05_identity_attempt_quota; DELETE FROM c05_platform_attempt_quota;
INSERT INTO c05_identity_attempt_quota(tenant_id,bucket_hmac,window_utc,attempts) {seq}
SELECT t.tenant_id,UNHEX(SHA2(CONCAT('I06-TEN-',n),256)),{window},1 FROM seq
CROSS JOIN (SELECT UNHEX('{A}') tenant_id UNION ALL SELECT UNHEX('{B}')) t;
INSERT INTO c05_platform_attempt_quota(bucket_hmac,window_utc,attempts) {seq}
SELECT UNHEX(SHA2(CONCAT('I06-PLAT-',n),256)),{window},1 FROM seq;
INSERT INTO c05_identity_abuse_signal
SELECT tenant_id,bucket_hmac,window_utc,'PEER',UTC_TIMESTAMP(6) FROM c05_identity_attempt_quota
WHERE tenant_id=UNHEX('{A}') AND window_utc<{cutoff} ORDER BY window_utc,bucket_hmac LIMIT 10;
INSERT INTO c05_identity_abuse_signal
SELECT tenant_id,bucket_hmac,window_utc,'PEER',UTC_TIMESTAMP(6) FROM c05_identity_attempt_quota
WHERE tenant_id=UNHEX('{B}') AND window_utc<{cutoff} ORDER BY window_utc,bucket_hmac LIMIT 10;
ANALYZE TABLE c05_identity_attempt_quota,c05_platform_attempt_quota,c05_identity_abuse_signal;
"""



SNAPSHOT = """SELECT 'T',HEX(tenant_id),HEX(bucket_hmac),window_utc,attempts FROM c05_identity_attempt_quota ORDER BY tenant_id,bucket_hmac,window_utc;
SELECT 'P',HEX(bucket_hmac),window_utc,attempts FROM c05_platform_attempt_quota ORDER BY bucket_hmac,window_utc;
SELECT 'S',HEX(tenant_id),HEX(bucket_hmac),window_utc,signal_kind,DATE_FORMAT(created_at_utc,'%Y-%m-%dT%H:%i:%s.%f') FROM c05_identity_abuse_signal ORDER BY tenant_id,bucket_hmac,window_utc;"""


def expected_remaining(raw, realm, cutoff, tenant=None, batch=500):
    need(realm in ('tenant','platform') and ((realm=='tenant' and tenant in (A,B)) or (realm=='platform' and tenant is None)), 'invalid deletion oracle scope')
    need(type(cutoff) is int and cutoff>0 and type(batch) is int and batch>0, 'invalid deletion oracle parameters')
    rows=raw.splitlines(); parts=[line.split('\t') for line in rows]
    need(len(rows)==len(set(rows)) and all(len(r)=={'T':5,'P':4,'S':6}.get(r[0],-1) for r in parts), 'invalid snapshot shape')
    holds={(r[1],r[2],r[3]) for r in parts if r[0]=='S'}
    if realm=='tenant':
        eligible=[r for r in parts if r[0]=='T' and r[1]==tenant and int(r[3])<cutoff and (r[1],r[2],r[3]) not in holds]
        eligible.sort(key=lambda r:(int(r[3]),r[2]))
    else:
        eligible=[r for r in parts if r[0]=='P' and int(r[2])<cutoff]
        eligible.sort(key=lambda r:(int(r[2]),r[1]))
    need(len(eligible)>=batch, 'insufficient eligible rows')
    deleted={'\t'.join(r) for r in eligible[:batch]}
    return '\n'.join(line for line in rows if line not in deleted)+'\n'


def check_deletion(actual, expected, expected_count=500):
    need(type(expected_count) is int and 0<expected_count<=500, 'invalid exact deletion count')
    count, sep, rest=actual.partition('\n')
    need(sep and count==str(expected_count) and rest==expected, 'exact affected rows mismatch')


def sparse_self_test():
    p={'table_name':'c05_identity_attempt_quota','key':'PRIMARY','access_type':'range','used_key_parts':['tenant_id']}
    need(plan_summary(p,'tenant',require_expiry=True)==('PRIMARY','range',False),'tenant prefix falsely rejected')
    sample='\n'.join('157\n1000' for _ in range(WARMUP+SAMPLES))
    need(metrics(sample,157)==(1000,1000,1000),'selective measurement oracle')
    check_deletion('157\nremaining\n','remaining\n',157)
    invalid=[lambda:plan_summary({**p,'used_key_parts':['bucket_hmac']},'tenant',require_expiry=True),
             lambda:plan_summary({**p,'used_key_parts':[]},'tenant',require_expiry=True),
             lambda:metrics(sample,158),lambda:metrics(sample,0),
             lambda:check_deletion('158\nremaining\n','remaining\n',157)]
    for reject in invalid:
        try:
            reject()
        except RuntimeError:
            continue
        raise RuntimeError('selective negative accepted')
    print('PASS C07-04 I06 selective: 5 false prefix or measurement claims rejected; exact eligible-row count and p95 required')


def self_test():
    sample = '\n'.join(f'500\n{1000+i}' for i in range(WARMUP + SAMPLES))
    need(metrics(sample) == (1024, 1042, 1044), 'percentile oracle')
    tests = [lambda: metrics(sample.replace('500', '499', 1)),
             lambda: metrics(sample.rsplit('\n', 1)[0]), lambda: metrics(sample+'\n500\n1'),
             lambda: metrics(sample.replace('1000','-1',1)), lambda: metrics(('500\n300001\n'*(WARMUP+SAMPLES)).strip()),
             lambda: batch_sql('tenant', 1, 'other'), lambda: batch_sql('platform', 1, A),
             lambda: seed_sql(9999, 5000), lambda: exact_delete('', 'tenant', 1, A),
             lambda: extract_ddl('', 'c04_tenant_catalog')]
    valid = {'query_block': {'table': {'table_name':'c05_identity_attempt_quota','key':'ix_c07_tenant_quota_expiry','access_type':'range'}}}
    need(plan_summary(valid, 'tenant') == ('ix_c07_tenant_quota_expiry','range',True), 'valid plan rejected')
    platform_plan={'table_name':'c05_platform_attempt_quota','key':'PRIMARY','access_type':'index','possible_keys':None}
    need(plan_summary(platform_plan,'platform')==('PRIMARY','index',False),'platform plan misclassified')
    tests += [lambda: plan_summary({}, 'tenant'),lambda: plan_summary(platform_plan,'tenant'),lambda: plan_summary({'x':[valid,valid]},'tenant'),
              lambda: plan_summary({'table_name':'c05_identity_attempt_quota','key':'PRIMARY','access_type':'ALL'},'tenant')]
    raw='\n'.join([f'T\t{A}\ta\t1\t1',f'T\t{A}\tb\t2\t1',f'T\t{A}\tc\t9\t1',f'T\t{B}\tb\t2\t1','P\ta\t1\t1','P\tb\t2\t1',f'S\t{A}\ta\t1\tPEER\tfixture'])+'\n'
    tenant_expected=raw.replace(f'T\t{A}\tb\t2\t1\n','')
    platform_expected=raw.replace('P\ta\t1\t1\n','')
    need(expected_remaining(raw,'tenant',5,A,1)==tenant_expected,'tenant deletion oracle')
    need(expected_remaining(raw,'platform',5,None,1)==platform_expected,'platform deletion oracle')
    check_deletion('500\n'+tenant_expected,tenant_expected)
    tests += [lambda: check_deletion('500\n'+raw,tenant_expected),
              lambda: check_deletion('500\n'+tenant_expected.replace(f'T\t{B}\tb\t2\t1\n',''),tenant_expected),
              lambda: check_deletion('500\n'+tenant_expected.replace(f'T\t{A}\ta\t1\t1\n',''),tenant_expected),
              lambda: check_deletion('499\n'+tenant_expected,tenant_expected),
              lambda: expected_remaining(raw,'tenant',5,A,3)]
    for reject in tests:
        try:
            reject()
        except RuntimeError:
            continue
        raise RuntimeError('hostile measurement or scope accepted')
    need(batch_sql('tenant', 1, A).count('ROLLBACK;') == WARMUP+SAMPLES, 'transaction sample count')
    need(batch_sql('platform', 1).count('CALL c07_prune_platform_quota(1);') == WARMUP+SAMPLES, 'platform sample count')
    for size in (1000, 10000):
        need(seed_sql(size, 5000).count(f'n<{size}') == 2, 'wrong exact scale')
    print(f'PASS C07-04 I06 preflight: {len(tests)} hostile cases rejected; percentile, scale and transaction oracle; no MySQL')
    optimizer_self_test()
    sparse_self_test()


def run():
    need(os.environ.get('GITHUB_ACTIONS') == 'true' and os.environ.get('RUNNER_ENVIRONMENT') == 'github-hosted', 'disposable hosted runner required')
    root = Path(__file__).resolve().parents[1]
    def pinned(path, blob):
        actual = subprocess.check_output(['git','rev-parse','HEAD:'+path],cwd=root,text=True).strip()
        need(actual == blob, 'source blob changed: '+path)
        return subprocess.check_output(['git','show','HEAD:'+path],cwd=root).decode('utf-8')
    schema = '\n'.join(extract_ddl(pinned(path, blob), table) for table,(path,blob) in DDL.items())
    operation = pinned(*OPERATION)
    env = {k:v for k,v in os.environ.items() if not k.startswith('DOCKER_') and k != 'MYSQL_PWD'}
    password, maintenance = secrets.token_hex(24), secrets.token_hex(24)
    env['MYSQL_ROOT_PASSWORD'] = password
    name = 'crecisol-c07-04-i06-'+secrets.token_hex(12)
    def docker(*args, data=None, pwd=None, timeout=90):
        e = dict(env)
        if pwd is not None:
            e['MYSQL_PWD'] = pwd
        p = subprocess.run([*DOCKER,*args],input=data,text=True,capture_output=True,env=e,timeout=timeout)
        need(p.returncode == 0, 'failed Docker operation: '+args[0])
        return p.stdout+p.stderr if args[0]=='logs' else p.stdout
    container = None
    def sql(statement, user='root'):
        return docker('exec','-i','-e','MYSQL_PWD',container,'mysql','--protocol=SOCKET','--batch','--raw','--skip-column-names','-u'+user,'crecisol_c05',data=statement,pwd=password if user=='root' else maintenance)
    try:
        cid = docker('run','--pull=missing','--rm','-d','--name',name,'--network','none','-e','MYSQL_ROOT_PASSWORD','-e','MYSQL_DATABASE=crecisol_c05',IMAGE,'--skip-networking',timeout=180).strip()
        need(re.fullmatch('[0-9a-f]{64}',cid) is not None,'invalid disposable container ID')
        container = cid
        infos = json.loads(docker('inspect',container))
        need(len(infos)==1, 'ambiguous container identity')
        info = infos[0]; host=info['HostConfig']
        need(info['Id']==container and info['Name']=='/'+name and info['Config']['Image']==IMAGE, 'container identity mismatch')
        need(host['NetworkMode']=='none' and not host['PortBindings'] and not host['PublishAllPorts'] and host['AutoRemove'] and not host['Privileged'] and not host['Binds'] and not host.get('CapAdd') and not host.get('Devices'), 'container isolation mismatch')
        need(all(m['Type']=='volume' for m in info.get('Mounts',[])) and not any((info['NetworkSettings']['Ports'] or {}).values()), 'unexpected host mount or published port')
        deadline = time.monotonic()+120
        while time.monotonic() < deadline:
            try:
                if 'MySQL init process done. Ready for start up.' in docker('logs',container) and sql("SELECT VERSION() LIKE '8.4.%';").strip()=='1':
                    break
            except RuntimeError:
                pass
            time.sleep(1)
        else:
            raise RuntimeError('MySQL readiness failed')
        sql(schema+'\n'+operation)
        sql(f"""INSERT INTO c04_tenant_catalog VALUES(UNHEX('{A}'),'a','A',3,2,1,UTC_TIMESTAMP(6)),(UNHEX('{B}'),'b','B',3,2,1,UTC_TIMESTAMP(6));
CREATE USER 'c07_i06_maintenance'@'localhost' IDENTIFIED BY '{maintenance}';
GRANT 'c07_quota_local_maintenance' TO 'c07_i06_maintenance'@'localhost';
SET DEFAULT ROLE 'c07_quota_local_maintenance' TO 'c07_i06_maintenance'@'localhost';""")
        need(sql("SELECT @@skip_networking;").strip()=='1','MySQL network listener unexpectedly active')
        need(sql("SELECT account_locked FROM mysql.user WHERE User='c07_quota_maintenance_definer' AND Host='localhost';").strip()=='Y','definer not locked')
        index_rows=sql("""SELECT INDEX_NAME,SEQ_IN_INDEX,COLUMN_NAME FROM information_schema.statistics
WHERE TABLE_SCHEMA='crecisol_c05' AND ((TABLE_NAME='c05_identity_attempt_quota' AND INDEX_NAME='ix_c07_tenant_quota_expiry') OR (TABLE_NAME='c05_platform_attempt_quota' AND INDEX_NAME='ix_c07_platform_quota_expiry')) ORDER BY INDEX_NAME,SEQ_IN_INDEX;""").splitlines()
        need(index_rows==['ix_c07_platform_quota_expiry\t1\twindow_utc','ix_c07_platform_quota_expiry\t2\tbucket_hmac','ix_c07_tenant_quota_expiry\t1\ttenant_id','ix_c07_tenant_quota_expiry\t2\twindow_utc','ix_c07_tenant_quota_expiry\t3\tbucket_hmac'],'actual expiry index columns differ')
        print('PASS C07-04 I06 actual expiry index structures')
        def snapshot():
            return sql(SNAPSHOT)
        completed = 0
        sparse_completed = 0
        for size in (1000,10000):
            now = int(sql("SELECT TIMESTAMPDIFF(SECOND,'1970-01-01 00:00:00',UTC_TIMESTAMP(6)) DIV 60;").strip())
            cutoff = now-2880
            sql(seed_sql(size,now))
            counts = sql(f"SELECT (SELECT COUNT(*) FROM c05_identity_attempt_quota WHERE tenant_id=UNHEX('{A}')),(SELECT COUNT(*) FROM c05_identity_attempt_quota WHERE tenant_id=UNHEX('{B}')),(SELECT COUNT(*) FROM c05_platform_attempt_quota),(SELECT COUNT(*) FROM c05_identity_abuse_signal);").strip()
            need(counts == f'{size}\t{size}\t{size}\t20', 'wrong dataset cardinality')
            before = snapshot()
            for realm,tenant,label in [('tenant',A,'tenant-A'),('tenant',B,'tenant-B'),('platform',None,'platform')]:
                expected=expected_remaining(before,realm,cutoff,tenant)
                call=batch_sql(realm,cutoff,tenant).split('START TRANSACTION; SET @t0=SYSDATE(6); ',1)[1].split('\n',1)[0]
                observed=sql("SET time_zone='+00:00'; START TRANSACTION; "+call+'\n'+SNAPSHOT+'\nROLLBACK;')
                check_deletion(observed,expected)
                need(snapshot()==before,'oracle rollback failed')
                plan = json.loads(sql(exact_delete(operation,realm,cutoff,tenant)))
                dense = realm=='platform' and dense_platform_fixture(before,cutoff,size)
                key,access,expiry = plan_summary(plan,realm,dense_platform=dense)
                if size==10000:
                    sparse_cutoff=cutoff-98
                    records=[line.split('\t') for line in before.splitlines()]
                    candidates=sum((r[0]=='P' and int(r[2])<sparse_cutoff) if realm=='platform' else (r[0]=='T' and r[1]==tenant and int(r[3])<sparse_cutoff) for r in records)
                    need(0<candidates<=size//10,'selective probe is not sparse')
                    sparse_plan=json.loads(sql(exact_delete(operation,realm,sparse_cutoff,tenant)))
                    sk,sa,_=plan_summary(sparse_plan,realm,require_expiry=True)
                    print(f'PASS C07-04 I06 sparse EXPLAIN scope={label} candidates={candidates} key={sk} access={sa}')
                    holds={(r[1],r[2],r[3]) for r in records if r[0]=='S'}
                    protected=sum(r[0]=='T' and r[1]==tenant and int(r[3])<sparse_cutoff and (r[1],r[2],r[3]) in holds for r in records) if realm=='tenant' else 0
                    actual_count=candidates-protected
                    need(0<actual_count<500,'selective batch not bounded below limit')
                    sparse_expected=expected_remaining(before,realm,sparse_cutoff,tenant,actual_count)
                    sparse_batch=batch_sql(realm,sparse_cutoff,tenant)
                    sparse_call=sparse_batch.split('START TRANSACTION; SET @t0=SYSDATE(6); ',1)[1].split('\n',1)[0]
                    sparse_actual=sql("SET time_zone='+00:00'; START TRANSACTION; "+sparse_call+'\n'+SNAPSHOT+'\nROLLBACK;')
                    check_deletion(sparse_actual,sparse_expected,actual_count)
                    need(snapshot()==before,'selective oracle rollback failed')
                    sp50,sp95,smax=metrics(sql(sparse_batch,'c07_i06_maintenance'),actual_count)
                    need(snapshot()==before,'selective measured rollback failed')
                    sparse_completed+=1
                    print(f'PASS C07-04 I06 sparse measured scope={label} rows={actual_count} samples={SAMPLES} p50_ms={sp50/1000:.3f} p95_ms={sp95/1000:.3f} max_ms={smax/1000:.3f}; exact affected rows and rollback')
                p50,p95,max_us = metrics(sql(batch_sql(realm,cutoff,tenant),'c07_i06_maintenance'))
                need(snapshot()==before,'rollback failed or another scope changed')
                print(f'PASS C07-04 I06 quota size={size} scope={label} samples={SAMPLES} p50_ms={p50/1000:.3f} p95_ms={p95/1000:.3f} max_ms={max_us/1000:.3f} key={key} access={access} expiry_candidate={expiry}; exact affected rows and rollback')
                completed+=1
        need(completed==6 and sparse_completed==3,'incomplete dense or selective measurements')
    finally:
        if container is not None:
            docker('rm','-f','-v',container)
            need(not docker('container','ls','-a','--filter','id='+container,'--format','{{.ID}}').strip(),'fixture not removed')
        env.pop('MYSQL_ROOT_PASSWORD',None)
    print('PASS C07-04 I06 selective runtime: 3 real SQL profiles, 120 measured calls, 15 warmups, 3 exact deletion oracles, p95 <=300ms; exact rollbacks')
    print('PASS C07-04 I06 quota: 6 real SQL profiles, 240 measured calls, 30 warmups, 6 exact deletion oracles, p95 <=300ms, exact rollbacks; disposable schema only')


if __name__ == '__main__':
    parser=argparse.ArgumentParser()
    modes=parser.add_mutually_exclusive_group(required=True)
    modes.add_argument('--self-test',action='store_true');modes.add_argument('--run',action='store_true')
    args=parser.parse_args();self_test()
    if args.run:
        run()
