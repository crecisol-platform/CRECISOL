#!/usr/bin/env python3
"""Deterministic, bounded C07-04 transport vectors; no runtime/network/PII."""
import base64
import itertools
import json
import re
import sys
from pathlib import Path

MAX = 16384
FIELDS = {
    'incidentId': '12345678-1234-1234-1234-123456789abc',
    'expectedVersion': 1,
    'requestId': 'abcdef12-1234-1234-1234-123456789abc',
    'target': 2,
    'evidenceSha256': 'a' * 64,
}


def require(condition, message):
    if not condition:
        raise AssertionError(message)


def wire(fields=FIELDS):
    return json.dumps(fields, separators=(',', ':'), ensure_ascii=True).encode('ascii')


def reference(payload):
    """Independent Python oracle for the intentionally canonical wire grammar.

    JSON parses numeric lexemes as tagged tuples, preserving aliases; escaped
    strings are forbidden in this closed five-field grammar. No authorization.
    """
    if not 2 <= len(payload) <= MAX or b'\\' in payload:
        return False

    def pairs(items):
        if len(dict(items)) != len(items):
            raise ValueError('duplicate')
        return dict(items)

    def number(token):
        return ('number', token)

    try:
        value = json.loads(payload.decode('utf-8', errors='strict'),
                           object_pairs_hook=pairs, parse_int=number,
                           parse_float=number, parse_constant=number)
        if type(value) is not dict or set(value) != set(FIELDS):
            return False
        for field in ('incidentId', 'requestId'):
            val = value[field]
            if not isinstance(val, str) or not re.fullmatch(r'[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}', val) or not val.replace('-', '').strip('0'):
                return False
        for field, limit, minimum in (('expectedVersion', 2**63-2, 1), ('target', 7, 2)):
            val = value[field]
            if not isinstance(val, tuple) or val[0] != 'number' or not re.fullmatch(r'[1-9][0-9]{0,18}', val[1]) or not minimum <= int(val[1]) <= limit:
                return False
        digest = value['evidenceSha256']
        return isinstance(digest, str) and bool(re.fullmatch(r'[a-f0-9]{64}', digest)) and bool(digest.strip('0'))
    except (UnicodeError, ValueError, TypeError, RecursionError):
        return False


def generate():
    cases = []
    names = set()
    def add(name, payload, accept):
        require(name not in names, 'duplicate case name')
        require(reference(payload) == accept, 'oracle mismatch: ' + name)
        names.add(name)
        expected = json.loads(payload) if accept else None
        cases.append(dict(name=name, body=base64.b64encode(payload).decode('ascii'), expected=expected))

    canonical = wire()
    for index, order in enumerate(itertools.permutations(FIELDS)):
        add('permutation-' + str(index), wire({k: FIELDS[k] for k in order}), True)
    for target in range(2, 8):
        for revision in (1, 2147483648, 9223372036854775806):
            add(f'positive-{target}-{revision}', wire(dict(FIELDS, target=target, expectedVersion=revision)), True)
    for length in (MAX-1, MAX):
        add('boundary-' + str(length), canonical.ljust(length, b' '), True)
    add('pretty', json.dumps(FIELDS, indent=2).encode('ascii'), True)
    add('outside-whitespace', b'\t\r\n' + canonical + b'\r\n', True)
    for key in FIELDS:
        item = wire({key: FIELDS[key]})[1:-1]
        add('missing-' + key, wire({k: v for k, v in FIELDS.items() if k != key}), False)
        add('duplicate-' + key, canonical[:-1] + b',' + item + b'}', False)
        quoted = json.dumps(key).encode('ascii')
        add('case-' + key, canonical.replace(quoted, json.dumps(key[0].upper()+key[1:]).encode('ascii')), False)
        escaped = ('"\\u%04x%s"' % (ord(key[0]), key[1:])).encode('ascii')
        add('escaped-' + key, canonical.replace(quoted, escaped), False)
        for index, value in enumerate((None, True, [], {}, 'https://example.test/', '<script>synthetic</script>')):
            add(f'type-{key}-{index}', wire(dict(FIELDS, **{key: value})), False)
    for key in ('tenantId', 'branchId', 'actorId', 'role', 'authorityId', 'csrf', 'mfaVerified', 'url', 'sql', 'html', 'price', 'constructor', '__proto__'):
        add('unknown-' + key, wire(dict(FIELDS, **{key: 'synthetic'})), False)
    for key, baseline in (('expectedVersion', b'1'), ('target', b'2')):
        old = json.dumps(key).encode('ascii') + b':' + baseline
        for index, replacement in enumerate((b'0', b'-1', b'01', b'1.0', b'2e0', b'9223372036854775807', b'9223372036854775808', b'"2"')):
            add(f'number-{key}-{index}', canonical.replace(old, old[:-1]+replacement), False)
    for key in ('incidentId', 'requestId'):
        for index, value in enumerate((FIELDS[key].upper(), '0'*36, '00000000-0000-0000-0000-000000000000', FIELDS[key].replace('-', ''), FIELDS[key]+' ')):
            add(f'guid-{key}-{index}', wire(dict(FIELDS, **{key: value})), False)
    for index, digest in enumerate(('0'*64, 'A'*64, 'a'*63, 'a'*65, 'g'*64)):
        add('digest-'+str(index), wire(dict(FIELDS, evidenceSha256=digest)), False)
    for index, payload in enumerate((b'', b'{', b'[]', b'null', b'{}', b'\xef\xbb\xbf'+canonical, b'\xff'+canonical, b'\xc0\xaf'+canonical, canonical+b'{}', b'/*x*/'+canonical, canonical[:-1]+b',}', canonical+b'\x00', canonical.ljust(MAX+1, b' '))):
        add('malformed-'+str(index), payload, False)
    # All proper prefixes of the compact object lack the closing root delimiter.
    for length in range(1, len(canonical)):
        add('truncated-'+str(length), canonical[:length], False)
    # Insert a raw control byte at each position of a valid compact document.
    # Raw NUL is invalid even between tokens or inside a quoted string.
    for position in range(len(canonical)+1):
        add('nul-'+str(position), canonical[:position]+b'\x00'+canonical[position:], False)
    require(len(cases) <= 1000, 'bounded corpus')
    return cases


def self_test(cases):
    positive = sum(row['expected'] is not None for row in cases)
    negative = len(cases)-positive
    require(positive == 142 and negative >= 450, 'coverage counts')
    require(len({row['name'] for row in cases}) == len(cases), 'unique labels')
    for row in cases:
        require(reference(base64.b64decode(row['body'], validate=True)) == (row['expected'] is not None), 'serialized oracle mismatch')
    for payload, expected in ((wire(), False), (wire()[:-1], True), (wire(dict(FIELDS, role='synthetic')), True), (wire(dict(FIELDS, expectedVersion=2**63-1)), True)):
        require(reference(payload) != expected, 'flipped expected result not detected')
    print(f'PASS C07-04 corpus preflight: {len(cases)} vectors ({positive} positive, {negative} negative); 4 flipped expectations rejected; Python oracle only')


if __name__ == '__main__':
    require(len(sys.argv) == 2, 'output JSON path required')
    rows = generate()
    self_test(rows)
    Path(sys.argv[1]).write_text(json.dumps(rows, separators=(',', ':')), encoding='utf-8')
