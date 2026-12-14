#!/usr/bin/env bash
set -euo pipefail
source "$(dirname -- "$0")/../database/tests/c07_06_fixture_root.sh"
count=0
pass() { count=$((count+1)); printf 'PASS %s\n' "$1"; }
assert() { local msg=$1; shift; if "$@"; then pass "$msg"; else printf 'FAIL %s\n' "$msg" >&2; exit 1; fi; }
reject() { local msg=$1; shift; if "$@"; then printf 'FAIL %s accepted\n' "$msg" >&2; exit 1; else pass "$msg"; fi; }
# Real private-file operations; the Docker calls below are simulated, never sent to a daemon.
assert mode-755 crecisol_qa_root_mode_safe 755
assert mode-555 crecisol_qa_root_mode_safe 555
assert mode-4755 crecisol_qa_root_mode_safe 4755
reject mode-group-write crecisol_qa_root_mode_safe 775
reject mode-other-write crecisol_qa_root_mode_safe 757
reject mode-invalid crecisol_qa_root_mode_safe 7a5
reject mode-empty crecisol_qa_root_mode_safe ''
reject mode-arity crecisol_qa_root_mode_safe
reject invalid-name crecisol_qa_root_create foreign-container
assert create-private-dir crecisol_qa_root_create crecisol-c01-03-test
first=$(cat "$CRECISOL_QA_ROOT_DIR/password")
assert assert-private-files crecisol_qa_root_assert_ready
assert private-directory test "$(stat -c %a "$CRECISOL_QA_ROOT_DIR")" = 700
assert private-password test "$(stat -c %a "$CRECISOL_QA_ROOT_DIR/password")" = 600
assert private-options test "$(stat -c %a "$CRECISOL_QA_ROOT_DIR/client.cnf")" = 600
reject duplicate-create crecisol_qa_root_create crecisol-c01-03-other
chmod 644 "$CRECISOL_QA_ROOT_DIR/password"
reject permissive-password crecisol_qa_root_assert_ready
chmod 600 "$CRECISOL_QA_ROOT_DIR/password"
printf 'extra\n' >> "$CRECISOL_QA_ROOT_DIR/client.cnf"
reject modified-options crecisol_qa_root_assert_ready
{ printf '[client]\nuser=root\npassword='; cat "$CRECISOL_QA_ROOT_DIR/password"; } > "$CRECISOL_QA_ROOT_DIR/client.cnf"
old=$CRECISOL_QA_ROOT_DIR
assert cleanup-before-launch crecisol_qa_root_cleanup
assert removed-directory test ! -e "$old"
assert recreate crecisol_qa_root_create crecisol-c01-03-test
assert fresh-password test "$(cat "$CRECISOL_QA_ROOT_DIR/password")" != "$first"
unset first
fake_id=$(printf 'a%.0s' {1..64})
state=$(mktemp /tmp/crecisol-root-test.XXXXXXXXXXXX)
trap 'rm -f -- "$state"; if [ -n "$CRECISOL_QA_ROOT_DIR" ]; then crecisol_qa_root_destroy || :; fi' EXIT
printf '%s\n' "$fake_id" > "$CRECISOL_QA_ROOT_DIR/cid"
CRECISOL_QA_ROOT_LAUNCH_ATTEMPTED=1
scenario=normal
# The fake rejects unrecognized invocations and records removal in a file, including subshells.
docker() {
  local op=$1; shift
  case "$op" in
    ps) [ "$*" = "-aq --no-trunc --filter label=$CRECISOL_QA_ROOT_LABEL=${CRECISOL_QA_ROOT_DIR##*.}" ] || return 88
      if [ -s "$state" ]; then return 0; fi
      if [ "$scenario" = duplicate ]; then printf '%s\n%s\n' "$fake_id" "$fake_id"; else printf '%s\n' "$fake_id"; fi;;
    container) [ "$1" = inspect ] && [ "$2" = --format ] && [ "$4" = "$fake_id" ] || return 88
      case "$3" in
        *'.Config.Labels'*) if [ "$scenario" = owner ]; then printf '%s /foreign %s\n' "$fake_id" "${CRECISOL_QA_ROOT_DIR##*.}"; else printf '%s /%s %s\n' "$fake_id" "$CRECISOL_QA_ROOT_NAME" "${CRECISOL_QA_ROOT_DIR##*.}"; fi;;
        *'.NetworkMode'*) if [ "$scenario" = network ]; then printf 'bridge false false 0\n'; else printf 'none false false 0\n'; fi;;
        *'.Mounts'*) if [ "$scenario" = mount ]; then printf 'bind %s true\n' "$CRECISOL_QA_ROOT_DIR"; else printf 'bind %s false\n' "$CRECISOL_QA_ROOT_DIR"; fi;;
        *'.Config.Env'*) printf 'MYSQL_ROOT_HOST=localhost\nMYSQL_ROOT_PASSWORD_FILE=/run/crecisol-qa-credentials/password\n'; if [ "$scenario" = unsafe-env ]; then printf 'MYSQL_ALLOW_EMPTY_PASSWORD=yes\n'; fi;;
        *) return 88;;
      esac;;
    exec) [ "$1" = --user ] && [ "$3" = "$fake_id" ] || return 88
      shift 3
      case "$1" in
        cat) [ "$2" = /proc/1/comm ] || return 88; printf 'mysqld\n';;
        chown) [ "$2" = -R ] && [ "$4" = /var/run/mysqld ] || return 88;;
        mysql) if [[ " $* " == *' --skip-password '* ]]; then
            if [ "$scenario" = empty ]; then printf '1\n'; else printf 'ERROR 1045 (28000): Access denied\n' >&2; return 1; fi
          elif [[ " $* " == *' --defaults-file=/run/crecisol-qa-credentials/client.cnf '* ]]; then
            if [[ " $* " == *'SELECT Host FROM mysql.user'* ]]; then
              if [ "$scenario" = host ]; then printf '%%\n'; else printf 'localhost\n'; fi
            else printf '1\n'; fi
          else return 88; fi;;
        *) return 88;;
      esac;;
    rm) [ "$*" = "-f -v $fake_id" ] || return 88; printf 'removed\n' > "$state";;
    *) return 88;;
  esac
}
assert ownership test "$(crecisol_qa_root_owned)" = "$fake_id"
for scenario in duplicate owner network mount unsafe-env host empty; do reject "reject-$scenario" crecisol_qa_root_prove; done
scenario=normal
printf '%064d\n' 0 > "$CRECISOL_QA_ROOT_DIR/cid"
reject mismatched-cid crecisol_qa_root_prove
printf '%s\n' "$fake_id" > "$CRECISOL_QA_ROOT_DIR/cid"
assert proof crecisol_qa_root_prove
assert verified-id test "$CRECISOL_QA_ROOT_ID" = "$fake_id"
scenario=owner
reject cleanup-foreign crecisol_qa_root_cleanup
assert no-foreign-removal test ! -s "$state"
scenario=normal
old=$CRECISOL_QA_ROOT_DIR
assert cleanup-owned crecisol_qa_root_cleanup restore-socket-owner
assert removed-owned test "$(cat "$state")" = removed
assert no-residual-private-files test ! -e "$old"
printf 'TOTAL %s controls\n' "$count"
