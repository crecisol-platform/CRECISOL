#!/usr/bin/env python3
"""Reconcile manually reviewed inert lexical candidates; no runtime exemptions."""
import re
import sys
from copy import deepcopy

POLICIES = ('qa/c07_06_image_config.py', 'qa/c07_06_image_inventory.py')
RULES = frozenset(('privileged', 'host-network', 'host-namespace', 'docker-socket',
                   'powerful-capability', 'unconfined', 'publish-all',
                   'non-loopback-publish', 'empty-root-password', 'device-access'))


def need(ok, why):
    if not ok:
        raise ValueError('I03 review: ' + why)


def blob(value):
    return isinstance(value, str) and re.fullmatch(r'[0-9a-f]{40}', value) is not None


def key(row):
    need(isinstance(row, dict) and isinstance(row.get('path'), str), 'invalid review identity')
    need(re.fullmatch(r'[A-Za-z0-9_./-]+', row['path']) is not None and
         not row['path'].startswith('/') and all(p not in ('', '.', '..') for p in row['path'].split('/')),
         'unsafe review path')
    need(type(row.get('line')) is int and row['line'] > 0, 'invalid review line')
    category, rule = row.get('category'), row.get('rule')
    need((category == 'launch' and rule == 'launch') or
         (category == 'config' and isinstance(rule, str) and rule in RULES), 'invalid review category or rule')
    return (row['path'], category, row['line'], rule)


def reconcile_inventory(inv, ledger):
    need(inv.get('schema') == 1 and isinstance(inv.get('files'), list), 'invalid inventory')
    need(ledger.get('schema') == 1 and isinstance(ledger.get('entries'), list) and
         isinstance(ledger.get('policyBlobs'), dict) and set(ledger['policyBlobs']) == set(POLICIES),
         'invalid ledger')
    files, candidates = {}, {}
    for row in inv['files']:
        path = row['path']
        need(isinstance(path, str) and path not in files and blob(row['blob']), 'invalid or duplicate source')
        files[path] = row['blob']
        for category, field in (('launch', 'launch_sites'), ('config', 'config_candidates')):
            need(isinstance(row[field], list), 'invalid candidate list')
            for item in row[field]:
                need(item.get('state') == 'review-required', 'unexpected candidate state')
                candidate = {'path':path, 'category':category, 'line':item['line'],
                             'rule': 'launch' if category == 'launch' else item['rule'], 'blob':row['blob']}
                k = key(candidate)
                need(k not in candidates, 'duplicate candidate')
                candidates[k] = candidate
    for path in POLICIES:
        need(blob(ledger['policyBlobs'][path]) and files.get(path) == ledger['policyBlobs'][path], 'detector blob drift')
    decisions = {}
    for row in ledger['entries']:
        k = key(row)
        need(k not in decisions and blob(row.get('blob')) and
             re.fullmatch(r'qa/[A-Za-z0-9_]+\.py', row['path']) is not None and
             row.get('disposition') == 'inert-source-text' and isinstance(row.get('reason'), str) and
             len(row['reason'].strip()) >= 40, 'invalid or duplicate inert review')
        decisions[k] = row
    reviewed, remaining = [], []
    for k, candidate in candidates.items():
        decision = decisions.get(k)
        if decision is not None and decision['blob'] == candidate['blob']:
            reviewed.append(candidate)
        else:
            remaining.append(candidate)
    return {'reviewed':reviewed, 'remaining':remaining,
            'notReproduced':len(set(decisions)-set(candidates))}


def self_test():
    def source(path, sha, launches=(), configs=()):
        return {'path':path, 'blob':sha, 'launch_sites':list(launches), 'config_candidates':list(configs)}
    launch = {'line':4,'state':'review-required'}
    config = {'line':4,'rule':'privileged','state':'review-required'}
    inv = {'schema':1,'files':[source(POLICIES[0],'a'*40),source(POLICIES[1],'b'*40),
           source('qa/fixture.py','c'*40,[launch],[config]),source('database/tests/actual.sh','d'*40,[launch],[config])]}
    row = {'path':'qa/fixture.py','category':'config','line':4,'rule':'privileged','blob':'c'*40,
           'disposition':'inert-source-text','reason':'Literal fixture passed only to the static discovery function.'}
    ledger = {'schema':1,'policyBlobs':{POLICIES[0]:'a'*40,POLICIES[1]:'b'*40},'entries':[row]}
    def run(i=inv,l=ledger): return reconcile_inventory(i,l)
    n = 0
    def check(fn):
        nonlocal n
        fn(); n+=1
    def rejected(i,l):
        try: run(i,l)
        except ValueError: return
        raise AssertionError('invalid review accepted')
    def expect(ok): assert ok
    check(lambda: expect(len(run()['reviewed'])==1 and len(run()['remaining'])==3))
    check(lambda: expect(all(x['path']=='database/tests/actual.sh' or x['category']=='launch' for x in run()['remaining'])))
    check(lambda: expect(len(run(l={**ledger,'entries':[]})['remaining'])==4))
    check(lambda: expect(len(run(l={**ledger,'entries':[{**row,'line':5}]})['reviewed'])==0))
    check(lambda: expect(run(l={**ledger,'entries':[{**row,'blob':'e'*40}]})['reviewed']==[]))
    check(lambda: rejected(inv,{**ledger,'entries':[row,row]}))
    check(lambda: rejected(inv,{**ledger,'entries':[{**row,'path':'database/tests/actual.sh','blob':'d'*40}]}))
    check(lambda: rejected(inv,{**ledger,'entries':[{**row,'disposition':'approved-runtime'}]}))
    check(lambda: rejected(inv,{**ledger,'entries':[{**row,'reason':'short'}]}))
    check(lambda: rejected(inv,{**ledger,'entries':[{**row,'rule':'unknown'}]}))
    check(lambda: rejected(inv,{**ledger,'entries':[{**row,'line':True}]}))
    check(lambda: rejected(inv,{**ledger,'entries':[{**row,'path':'qa/../fixture.py'}]}))
    check(lambda: rejected(inv,{**ledger,'policyBlobs':{POLICIES[0]:'f'*40,POLICIES[1]:'b'*40}}))
    other=deepcopy(inv);other['files'][2]['config_candidates'].append(config)
    check(lambda: rejected(other,ledger))
    other=deepcopy(inv);other['files'].append(other['files'][0])
    check(lambda: rejected(other,ledger))
    launch_review={**row,'category':'launch','rule':'launch'}
    check(lambda: expect(len(run(l={**ledger,'entries':[row,launch_review]})['reviewed'])==2))
    print(f'PASS C07-06 I03 inert lexical review: {n} controls; runtime candidates remain blocking')


if __name__ == '__main__':
    if sys.argv[1:] != ['--self-test']:
        sys.exit(2)
    self_test()
