#!/usr/bin/env python3
"""Offline regression of the reviewed C05 shell readiness blocks; no Docker/DB."""
from pathlib import Path
import os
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


def extract(path):
    subprocess.run(['bash', '-n', str(path)], check=True)
    source = path.read_text(encoding='utf-8')
    require(source.count(START) == source.count(END) == 1, 'ambiguous readiness block')
    start = source.index(START)
    return source[start:source.index(END, start) + len(END)]


def check(block, case):
    mode, probes, migrated, status = case
    with tempfile.TemporaryDirectory(prefix='crecisol-i37-') as temp:
        root = Path(temp)
        track, marker, fixture = (root / n for n in ('probe', 'applied', 'fixture'))
        track.write_text('0')
        fixture.write_text('synthetic migration\n')
        env = dict(os.environ, MODE=mode, TRACK=str(track), MIGRATED=str(marker), FIXTURE=str(fixture))
        result = subprocess.run(['bash', '-c', MOCK + block + '\napply "$FIXTURE"\n'],
                                env=env, capture_output=True, text=True, timeout=15)
        require(result.returncode == status, f'{mode}: wrong exit status {result.returncode}')
        require(track.read_text() == str(probes), f'{mode}: wrong number of authenticated TCP probes')
        require(marker.exists() == migrated, f'{mode}: incorrect migration boundary')
        if status == 1:
            require('final MySQL TCP listener did not become ready' in result.stderr,
                    f'{mode}: missing bounded failure diagnostic')


def main(paths):
    blocks = [extract(p) for p in paths]
    require(len(blocks) == 2 and blocks[0] == blocks[1], 'C05 readiness implementations differ')
    for block in blocks:
        for case in CASES:
            check(block, case)
    mutations = (
        (blocks[0].replace('--protocol=TCP', '--protocol=SOCKET', 1), CASES[0]),
        (blocks[0].replace(' && [ "$probe" = \'1\' ]', '', 1), CASES[1]),
        (blocks[0].replace("probe=\"$(db 'SELECT 1' 2>/dev/null)\"", "probe=\"$(db 'SELECT 1' 2>/dev/null || true)\"", 1), CASES[2]),
        (blocks[0].replace('--protocol=TCP -h127.0.0.1 --connect-timeout=2 -uroot -D', '-uroot -D', 1), CASES[3]),
    )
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
    main(tuple(Path(p) for p in sys.argv[1:]) if len(sys.argv) > 1 else PATHS)
