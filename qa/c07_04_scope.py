#!/usr/bin/env python3
"""C07-04 I01: exact additive QA scope, traceability and fail-closed labels."""
import copy
import json
import os
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
BASE = '049c68cadfb7f51daede96dc6ea4f0bc2d167224'
MATRIX = 'docs/c07/C07_01_MATRIZ_REQUISITOS.json'
DESIGN = 'docs/c07/C07_02_DISENO_CONTROLES.json'
MODEL = 'docs/c07/C07_02_MODELO_AMENAZAS_INCIDENTES.json'
MANIFEST = 'docs/c07/C07_04_I01_MATRIZ_PRUEBAS.json'
PATHS = {
    MANIFEST, 'docs/c07/C07_04_I01_PRUEBAS_LOCALES.md',
    'qa/c07_04_scope.py', 'qa/c07_04_transport_corpus.py',
    'qa/c07_04_transport/Program.cs', 'qa/c07_04_transport/Crecisol.C07Acceptance.Tests.csproj',
    '.github/workflows/c07-04-local-acceptance.yml',
}
STATUSES = {'REUSED_LOCAL', 'REUSED_FIXTURE', 'PARTIAL_LOCAL', 'PENDING_LOCAL', 'DEPENDENT_PENDING'}


def need(ok, why):
    if not ok:
        raise AssertionError('C07-04 NO-GO: ' + why)


def coverage(rows, canonical, label):
    need(len(rows) == len(canonical) and len({r['id'] for r in rows}) == len(rows) and {r['id'] for r in rows} == set(canonical), label + ' exact IDs')
    for row in rows:
        need(row['status'] in STATUSES and isinstance(row['limit'], str) and bool(row['limit'].strip()), label + ' honest status/limit')


def validate(data, matrix, design, model):
    need(data['base'] == BASE and data['phase'] == 'C07-04' and data['certified'] is False, 'phase, baseline and noncertification')
    req = matrix['requirements']
    trans = matrix['transversal_acceptance']
    controls = design['controls']
    uc = model['uc_scope']['ids']
    need((len(req),len(trans),len(controls),len(uc)) == (25,28,13,17), 'canonical counts')
    coverage(data['requirements'], [r['id'] for r in req], 'requirements')
    coverage(data['transversal'], [r['id'] for r in trans], 'transversal')
    coverage(data['controls'], [r['id'] for r in controls], 'controls')
    coverage(data['use_cases'], uc, 'use cases')
    for row in data['requirements']:
        expected = sorted(c['id'] for c in controls if row['id'] in c['requirements'])
        need(expected and row['controls'] == expected, 'canonical requirement links')
    for row in data['transversal']:
        if row['id'].startswith('COM-T'):
            need(row['status'] == 'DEPENDENT_PENDING', 'commercial criterion not approved in fixture')
    need(all(r['status'] == 'DEPENDENT_PENDING' for r in data['use_cases']), 'no UC activation')
    need(any(r['status'] in {'PARTIAL_LOCAL','PENDING_LOCAL'} for r in data['transversal']), 'local gaps remain explicit')
    evidence = data['evidence']
    need(bool(evidence), 'historical evidence references')
    for key, item in evidence.items():
        need(re.fullmatch(r'[a-z0-9_-]+', key) is not None and re.fullmatch(r'[a-f0-9]{40}', item['sha']) is not None, 'evidence identity')
        need(type(item['run']) is int and item['run'] > 0 and type(item['job']) is int and item['job'] > 0 and item['marker'].startswith('PASS '), 'evidence run/job/marker')
    for row in data['controls'] + data['transversal']:
        need(set(row['evidence']) <= set(evidence), 'known evidence only')
        if row['status'] in {'REUSED_LOCAL','REUSED_FIXTURE','PARTIAL_LOCAL'}:
            need(bool(row['evidence']), 'no approval without evidence')
    need(set(data['source_pins']) >= {MATRIX, DESIGN, MODEL}, 'canonical source pins')
    need(all(re.fullmatch(r'[a-f0-9]{40}', h) for h in data['source_pins'].values()), 'valid source pin')


def self_test(data, matrix, design, model):
    validate(data, matrix, design, model)
    def remove_req(d): d['requirements'].pop()
    def duplicate_req(d): d['requirements'].append(copy.deepcopy(d['requirements'][0]))
    def unlink_req(d): d['requirements'][0]['controls'] = []
    def mark_com(d): next(r for r in d['transversal'] if r['id'].startswith('COM-T'))['status'] = 'REUSED_LOCAL'
    def mark_uc(d): d['use_cases'][0]['status'] = 'REUSED_FIXTURE'
    def fake_ref(d): d['controls'][0]['evidence'] = ['not-real']
    def certify(d): d['certified'] = True
    def remove_pin(d): del d['source_pins'][MATRIX]
    mutations = [remove_req, duplicate_req, unlink_req, mark_com, mark_uc, fake_ref, certify, remove_pin]
    for mutate in mutations:
        bad = copy.deepcopy(data)
        mutate(bad)
        try:
            validate(bad, matrix, design, model)
        except AssertionError:
            continue
        raise AssertionError('mutation accepted: ' + mutate.__name__)
    print(f'PASS C07-04 coverage: 25 requirements, 28 transverse, 13 SEC, 17 UC; {len(mutations)} mutations rejected; not runtime certification')


def git(*args):
    return subprocess.check_output(['git', *args], cwd=ROOT, text=True).strip()


def load(path):
    return json.loads((ROOT / path).read_text(encoding='utf-8'))


def main():
    data, matrix, design, model = map(load, (MANIFEST, MATRIX, DESIGN, MODEL))
    self_test(data, matrix, design, model)
    need(git('merge-base', BASE, 'HEAD') == BASE, 'approved C07-03 ancestor')
    event = os.environ.get('GITHUB_EVENT_NAME')
    if event == 'pull_request':
        need(os.environ.get('GITHUB_BASE_REF') == 'dev' and git('rev-parse', 'origin/dev') == BASE, 'exact dev PRE')
    elif event == 'push':
        need(os.environ.get('GITHUB_REF') == 'refs/heads/dev' and git('rev-parse', 'HEAD^1') == BASE, 'exact dev POST')
        need(git('rev-parse', 'HEAD^{tree}') == git('rev-parse', 'HEAD^2^{tree}'), 'exact candidate tree')
    else:
        need(event is None, 'unsupported CI event')
    changes = git('diff', '--name-status', '--no-renames', BASE, 'HEAD').splitlines()
    need(len(changes) == len(PATHS) and set(changes) == {'A\t' + p for p in PATHS}, 'additive seven-file QA delta')
    for path, sha in data['source_pins'].items():
        need(git('rev-parse', BASE + ':' + path) == sha and git('rev-parse', 'HEAD:' + path) == sha, 'reviewed source unchanged ' + path)
    print('PASS C07-04 scope: exact seven additions; existing product, tests, workflows, authority and master unchanged')


if __name__ == '__main__':
    main()
