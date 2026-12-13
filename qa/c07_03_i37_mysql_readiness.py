#!/usr/bin/env python3
"""Offline regression of the reviewed C05 shell readiness blocks; no Docker/DB."""
from pathlib import Path
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
PATHS = (
    ROOT / 'database/tests/c05_sha1_cutover_mysql.sh',
    ROOT / 'database/tests/c05_sha1_offline_rekey_mysql.sh',
)
START = '# Socket readiness can match the entrypoint\'s temporary --skip-networking\n'
END = "  echo 'FAIL: final MySQL TCP listener did not become ready' >&2\n  exit 1\nfi\n"

# Only this reviewed readiness program and its four explicit mutations may run.
APPROVED_BLOCK = r'''# Socket readiness can match the entrypoint's temporary --skip-networking
# server. Require the final authenticated TCP listener for every test query.
db() { MYSQL_PWD="$PASS" docker exec -i -e MYSQL_PWD "$NAME" mysql --protocol=TCP -h127.0.0.1 --connect-timeout=2 -uroot -N -B -D crecisol_c05 -e "$1"; }
apply() { MYSQL_PWD="$PASS" docker exec -i -e MYSQL_PWD "$NAME" mysql --protocol=TCP -h127.0.0.1 --connect-timeout=2 -uroot -D crecisol_c05 < "$1"; }
ready=0
for _ in $(seq 1 120); do
  if probe="$(db 'SELECT 1' 2>/dev/null)" && [ "$probe" = '1' ]; then ready=1; break; fi
  sleep 1
done
if [ "$ready" -ne 1 ]; then
  echo 'FAIL: final MySQL TCP listener did not become ready' >&2
  exit 1
fi
'''
BASH_ENVIRONMENT = {'PATH': '/usr/bin:/bin', 'LC_ALL': 'C'}

MOCK = r'''
set -euo pipefail
PASS='synthetic-test-only'
NAME='isolated-fixture'
export PASS NAME
sleep() { test "$1" = 1; }
docker() {
  test "$MYSQL_PWD" = "$PASS" || return 91
  local common="exec -i -e MYSQL_PWD $NAME mysql --protocol=TCP -h127.0.0.1 --connect-timeout=2 -uroot"
  if [ "$*" = "$common -N -B -D crecisol_c05 -e SELECT 1" ]; then
    local n
    n=$(cat "$TRACK")
    n=$((n+1))
    printf '%s' "$n" > "$TRACK"
    case "$MODE" in
      bootstrap) if [ "$n" -lt 4 ]; then return 1; fi ;;
      wrong-output) if [ "$n" -eq 1 ]; then echo 2; return 0; fi ;;
      failed-one) if [ "$n" -eq 1 ]; then echo 1; return 1; fi ;;
      unavailable|auth-denied) return 1 ;;
      never-exact) echo 2; return 0 ;;
    esac
    echo 1
  elif [ "$*" = "$common -D crecisol_c05" ]; then
    test "$(cat)" = 'synthetic migration' || return 92
    printf '%s' 'apply' > "$MIGRATED"
    if [ "$MODE" = 'migration-failure' ]; then return 9; fi
  else
    return 93
  fi
}
'''
CASES = (
    ('bootstrap', 4, True, 0),
    ('wrong-output', 2, True, 0),
    ('failed-one', 2, True, 0),
    ('ready', 1, True, 0),
    ('unavailable', 120, False, 1),
    ('auth-denied', 120, False, 1),
    ('never-exact', 120, False, 1),
    ('migration-failure', 1, True, 9),
)


def require(value, message):
    if not value:
        raise AssertionError(message)


def extract_block(source):
    require(source.count(START) == source.count(END) == 1, 'ambiguous readiness block')
    start = source.index(START)
    end = source.index(END, start) + len(END)
    block = source[start:end]
    require(block == APPROVED_BLOCK, 'unreviewed readiness block')
    return block


def extract(path):
    require(path in PATHS and path.is_file() and path.resolve(strict=True) == path,
            'only canonical readiness sources are permitted')
    with path.open('rb') as stream:
        raw = stream.read(1024 * 1024 + 1)
    require(len(raw) <= 1024 * 1024, 'oversized readiness source')
    source = raw.decode('utf-8')
    block = extract_block(source)
    subprocess.run(['/bin/bash', '--noprofile', '--norc', '-n'], input=source,
                   text=True, env=BASH_ENVIRONMENT, cwd=ROOT, timeout=15, check=True)
    return block


def approved_mutations():
    block = APPROVED_BLOCK
    return (
        (block.replace('--protocol=TCP', '--protocol=SOCKET', 1), CASES[0]),
        (block.replace(' && [ "$probe" = \'1\' ]', '', 1), CASES[1]),
        (block.replace("probe=\"$(db 'SELECT 1' 2>/dev/null)\"", "probe=\"$(db 'SELECT 1' 2>/dev/null || true)\"", 1), CASES[2]),
        (block.replace('--protocol=TCP -h127.0.0.1 --connect-timeout=2 -uroot -D', '-uroot -D', 1), CASES[3]),
    )


def check(block, case):
    require((block == APPROVED_BLOCK and case in CASES) or
            (block, case) in approved_mutations(), 'unreviewed shell fixture')
    mode, probes, migrated, status = case
    with tempfile.TemporaryDirectory(prefix='crecisol-i37-') as temp:
        root = Path(temp)
        track, marker, fixture = (root / n for n in ('probe', 'applied', 'fixture'))
        track.write_text('0')
        fixture.write_text('synthetic migration\n')
        env = dict(BASH_ENVIRONMENT, HOME=str(root), MODE=mode, TRACK=str(track),
                   MIGRATED=str(marker), FIXTURE=str(fixture))
        result = subprocess.run(['/bin/bash', '--noprofile', '--norc', '-s'],
                                input=MOCK + block + '\napply "$FIXTURE"\n', cwd=root,
                                env=env, capture_output=True, text=True, timeout=15)
        require(result.returncode == status, f'{mode}: wrong exit status {result.returncode}')
        require(track.read_text() == str(probes), f'{mode}: wrong number of authenticated TCP probes')
        require(marker.exists() == migrated, f'{mode}: incorrect migration boundary')
        if status == 1:
            require('final MySQL TCP listener did not become ready' in result.stderr,
                    f'{mode}: missing bounded failure diagnostic')


def boundary_self_test():
    negatives = (
        lambda: extract(Path('/tmp/unapproved-readiness.sh')),
        lambda: extract_block(APPROVED_BLOCK.replace('ready=0', 'ready=1')),
        lambda: extract_block(APPROVED_BLOCK + APPROVED_BLOCK),
        lambda: extract_block(APPROVED_BLOCK.replace(END, '')),
        lambda: check(APPROVED_BLOCK + '\nprintf hostile\n', CASES[0]),
        lambda: check(APPROVED_BLOCK, ('unknown', 1, True, 0)),
        lambda: check(approved_mutations()[0][0], CASES[1]),
    )
    for probe in negatives:
        try:
            probe()
        except (AssertionError, ValueError):
            continue
        raise AssertionError('unsafe shell fixture accepted')
    print(f'PASS I37 shell boundary: {len(negatives)} hostile fixture inputs rejected')


def main():
    require(not sys.argv[1:], 'I37 does not accept alternate shell sources')
    boundary_self_test()
    blocks = [extract(p) for p in PATHS]
    require(len(blocks) == 2 and blocks[0] == blocks[1] == APPROVED_BLOCK,
            'C05 readiness implementations differ')
    for block in blocks:
        for case in CASES:
            check(block, case)
    mutations = approved_mutations()
    rejected = 0
    for mutated, case in mutations:
        require(mutated != blocks[0], 'ineffective mutation')
        try:
            check(mutated, case)
        except AssertionError:
            rejected += 1
        else:
            raise AssertionError('readiness mutation passed')
    print(f'PASS I37 shell readiness: {len(blocks) * len(CASES)} mocked scenarios, {rejected} mutations rejected; no Docker/MySQL')


if __name__ == '__main__':
    main()
