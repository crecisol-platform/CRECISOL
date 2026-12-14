#!/usr/bin/env python3
"""Conservative candidate discovery; no command execution or automatic clearance."""
import re
import sys

PATTERNS = {
    'privileged': r'--privileged(?:\s|=true\b|[\'",;]|$)|\bprivileged\s*:\s*true\b',
    'host-network': r'--(?:network|net)(?:=|[\s\'",]+)[\'"\s]*host\b|\bnetwork_mode\s*:\s*[\'\"]?host\b',
    'host-namespace': r'--(?:pid|ipc|uts|cgroupns)(?:=|[\s\'",]+)[\'"\s]*host\b',
    'docker-socket': r'(?:/var/run|/run)/docker\.sock\b|\bDOCKER_HOST\s*=\s*[^\n]*tcp://',
    'powerful-capability': r'--cap-add(?:=|[\s\'",]+)[\'"\s]*(?:ALL|SYS_ADMIN|SYS_PTRACE|NET_ADMIN)\b',
    'unconfined': r'--security-opt(?:=|[\s\'",]+)[\'"\s]*(?:seccomp|apparmor)(?:=|:)[\'"\s]*unconfined\b',
    'publish-all': r'--publish-all(?:\s|[\'",;]|$)|(?:^|[\s\x27\x22,])-(?-i:P)(?:[\s\x27\x22,]|$)',
    'non-loopback-publish': r'(?:--publish(?:=|[\s\'",]+)|(?:^|[\s\x27\x22,])-(?-i:p)[\s\x27\x22,]+)[\'"\s]*(?:0\.0\.0\.0:|\[::\]:|[0-9]+:)[0-9]+\b',
    'empty-root-password': r'\bMYSQL_ALLOW_EMPTY_PASSWORD(?:=|[\s\'",]+)[\'"\s]*(?:yes|true|1)\b',
    'device-access': r'--device(?:=|[\s\'",]+)[\'"\s]*/dev/[^\s\'",]+',
}
RULES = {key: re.compile(pattern, re.I | re.M) for key, pattern in PATTERNS.items()}


def discover(text):
    # Preserve original line positions. Do not classify absence of a lexical
    # match as a safe launch: aliases, computed arguments and YAML wrappers
    # remain subject to independent review of effective runtime configuration.
    normalized = text.replace('\\\n', ' \n')
    rows = set()
    for rule, pattern in RULES.items():
        for match in pattern.finditer(normalized):
            rows.add((normalized.count('\n', 0, match.start()) + 1, rule))
    return [{'line': line, 'rule': rule, 'state': 'review-required'} for line, rule in sorted(rows)]


def self_test():
    cases = [
        ('docker run --privileged image', 'privileged'),
        ('privileged: true', 'privileged'),
        ("['run', '--network', 'host', image]", 'host-network'),
        ('docker run --net=host image', 'host-network'),
        ('docker run --pid=host image', 'host-namespace'),
        ('docker run -v /var/run/docker.sock:/sock image', 'docker-socket'),
        ('docker run --cap-add=SYS_ADMIN image', 'powerful-capability'),
        ("['--security-opt', 'seccomp=unconfined']", 'unconfined'),
        ('docker run -P image', 'publish-all'),
        ('docker run -p 3306:3306 image', 'non-loopback-publish'),
        ('docker run --publish=0.0.0.0:3306:3306 image', 'non-loopback-publish'),
        ('docker run -e MYSQL_ALLOW_EMPTY_PASSWORD=yes image', 'empty-root-password'),
        ('docker run --device=/dev/fixture image', 'device-access'),
    ]
    for source, expected in cases:
        rows = discover(source)
        assert any(r['rule'] == expected for r in rows), expected
        assert all(set(r) == {'line', 'rule', 'state'} for r in rows)
    assert not discover('docker run --network none --cap-drop ALL -p 127.0.0.1::3306 image')
    assert not discover('docker run --privileged=false image')
    assert discover('fixture\ndocker run --network \\\n host image')[0]['line'] == 2
    assert discover('# --privileged in documentation')[0]['state'] == 'review-required'
    print(f'PASS C07-06 I03 config discovery: {len(cases)+4} controls; candidates only')


if __name__ == '__main__':
    if sys.argv[1:] != ['--self-test']:
        sys.exit(2)
    self_test()
