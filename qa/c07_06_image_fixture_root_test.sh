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
reject mode-setuid crecisol_qa_root_mode_safe 4755
reject mode-setgid crecisol_qa_root_mode_safe 2755
reject mode-sticky crecisol_qa_root_mode_safe 1755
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
trap 'rm -f -- "$state"; if [ -n "$CRECISOL_QA_ROOT_DIR" ]; then crecisol_qa_root_destroy || :; fi; crecisol_qa_socket_cleanup || :' EXIT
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
        *'.Config.Image'*)
          if [ "$scenario" = wrong-image ]; then printf 'foreign sha256:bad\n'; else printf '%s\n' 'mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902 sha256:0f1a0ccadda3a1734d1db557e203ec58621d56fa248525016e85fe4f631311ec'; fi;;
        *'.PidMode'*)
          case "$scenario" in
            host-pid) printf 'host|private||private|\n';;
            host-ipc) printf '|host||private|\n';;
            host-uts) printf '|private|host|private|\n';;
            host-cgroup) printf '|private||host|\n';;
            host-userns) printf '|private||private|host\n';;
            *) printf '|private||private|\n';;
          esac;;
        *'.CapAdd'*)
          case "$scenario" in
            cap-added) printf '1 0 0 0 0\n';;
            device-added) printf '0 1 0 0 0\n';;
            device-request) printf '0 0 1 0 0\n';;
            device-rule) printf '0 0 0 1 0\n';;
            security-override) printf '0 0 0 0 1\n';;
            inspect-failed) return 88;;
            *) printf '0 0 0 0 0\n';;
          esac;;
        *'.Mounts'*)
          if [ "$scenario" = mount ]; then printf 'bind|/run/crecisol-qa-credentials|true|%s\n' "$CRECISOL_QA_ROOT_DIR"; else printf 'bind|/run/crecisol-qa-credentials|false|%s\n' "$CRECISOL_QA_ROOT_DIR"; fi
          if [ "$scenario" != missing-volume ]; then printf 'volume|/var/lib/mysql|true|/var/lib/docker/volumes/synthetic/_data\n'; fi
          if [ "$scenario" = extra-mount ]; then printf 'bind|/foreign|true|/foreign\n'; fi
          if [ "$scenario" = duplicate-mount ]; then printf 'bind|/run/crecisol-qa-credentials|false|%s\n' "$CRECISOL_QA_ROOT_DIR"; fi
          if [ "$scenario" = wrong-socket ]; then printf 'bind|/var/run/mysqld|true|/foreign\n'; elif [ -n "$SOCKET_DIR" ] && [ "$scenario" != missing-socket ]; then printf 'bind|/var/run/mysqld|true|%s\n' "$SOCKET_DIR"; fi;;
        *'.Config.Env'*) printf 'MYSQL_ROOT_HOST=localhost\nMYSQL_ROOT_PASSWORD_FILE=/run/crecisol-qa-credentials/password\n'; if [ "$scenario" = unsafe-env ]; then printf 'MYSQL_ALLOW_EMPTY_PASSWORD=yes\n'; fi;;
        *) return 88;;
      esac;;
    exec) [ "$1" = --user ] && [ "$3" = "$fake_id" ] || return 88
      shift 3
      case "$1" in
        cat) [ "$2" = /proc/1/comm ] || return 88; printf 'mysqld\n';;
        chown) [ "$2" = -R ] && [ "$4" = /var/run/mysqld ] || return 88
          [ "$scenario" != wrong-socket ] || { printf 'unsafe-chown\n' > "$state"; return 88; };;
        mysql) if [[ " $* " == *' --skip-password '* ]]; then
            if [ "$scenario" = empty ]; then printf '1\n'; else printf 'ERROR 1045 (28000): Access denied\n' >&2; return 1; fi
          elif [[ " $* " == *' --defaults-file=/run/crecisol-qa-credentials/client.cnf '* ]]; then
            if [[ " $* " == *'SELECT Host FROM mysql.user'* ]]; then
              if [ "$scenario" = host ]; then printf '%%\n'; else printf 'localhost\n'; fi
            else printf '1\n'; fi
          else return 88; fi;;
        *) return 88;;
      esac;;
    rm) [ "$*" = "-f -v $fake_id" ] && [ ! -s "$state" ] || return 88; printf 'removed\n' > "$state";;
    *) return 88;;
  esac
}
assert ownership test "$(crecisol_qa_root_owned)" = "$fake_id"
for scenario in duplicate owner network mount unsafe-env host empty wrong-image host-pid host-ipc host-uts host-cgroup host-userns cap-added device-added device-request device-rule security-override inspect-failed missing-volume extra-mount duplicate-mount; do reject "reject-$scenario" crecisol_qa_root_prove; done
scenario=normal
printf '%064d\n' 0 > "$CRECISOL_QA_ROOT_DIR/cid"
reject mismatched-cid crecisol_qa_root_prove
printf '%s\n' "$fake_id" > "$CRECISOL_QA_ROOT_DIR/cid"
assert proof crecisol_qa_root_prove
assert verified-id test "$CRECISOL_QA_ROOT_ID" = "$fake_id"
assert create-private-socket crecisol_qa_socket_create
for scenario in wrong-socket missing-socket; do reject "reject-$scenario" crecisol_qa_root_prove; done
scenario=normal
assert socket-proof crecisol_qa_root_prove
scenario=owner
reject cleanup-foreign crecisol_qa_root_cleanup
assert no-foreign-removal test ! -s "$state"
scenario=normal
old=$CRECISOL_QA_ROOT_DIR
assert cleanup-owned crecisol_qa_root_cleanup restore-socket-owner
assert removed-owned test "$(cat "$state")" = removed
assert no-residual-private-files test ! -e "$old"
: > "$state"
assert recreate-for-unsafe-cleanup crecisol_qa_root_create crecisol-c01-03-test
printf '%s\n' "$fake_id" > "$CRECISOL_QA_ROOT_DIR/cid"
CRECISOL_QA_ROOT_LAUNCH_ATTEMPTED=1
scenario=wrong-socket
old=$CRECISOL_QA_ROOT_DIR
reject cleanup-unsafe-socket crecisol_qa_root_cleanup restore-socket-owner
assert removed-unsafe-owned test "$(cat "$state")" = removed
assert no-residual-unsafe-private-files test ! -e "$old"
assert cleanup-private-socket crecisol_qa_socket_cleanup
assert initial-socket-cleanup crecisol_qa_socket_cleanup
reject invalid-create-arity crecisol_qa_socket_create invalid
assert create-socket crecisol_qa_socket_create
parent=$CRECISOL_QA_SOCKET_PARENT; child=$SOCKET_DIR
assert valid-socket crecisol_qa_socket_valid
assert parent-mode test "$(stat -c %a "$parent")" = 700
assert child-mode test "$(stat -c %a "$child")" = 777
assert parent-owner test -O "$parent"
reject duplicate-socket-create crecisol_qa_socket_create
reject invalid-cleanup-arity crecisol_qa_socket_cleanup invalid
CRECISOL_QA_ROOT_DIR=fixture-live
reject cleanup-live-fixture crecisol_qa_socket_cleanup
assert live-keeps-dir test -d "$child"
CRECISOL_QA_ROOT_DIR=''
chmod 755 "$parent"
reject permissive-parent crecisol_qa_socket_valid
reject cleanup-permissive-parent crecisol_qa_socket_cleanup
chmod 700 "$parent"
SOCKET_DIR="$parent/other"
reject wrong-child crecisol_qa_socket_valid
reject cleanup-wrong-child crecisol_qa_socket_cleanup
SOCKET_DIR=$child
rmdir "$child"
foreign=$(mktemp -d)
printf 'sentinel\n' > "$foreign/keep"
ln -s "$foreign" "$child"
reject linked-child crecisol_qa_socket_valid
reject cleanup-linked-child crecisol_qa_socket_cleanup
assert foreign-preserved test -f "$foreign/keep"
rm "$child"
mkdir -m 777 "$child"
ln -s "$foreign" "$child/inner-link"
assert cleanup-owned-socket crecisol_qa_socket_cleanup
assert foreign-still-preserved test -f "$foreign/keep"
assert parent-removed test ! -e "$parent"
assert socket-reset test -z "$CRECISOL_QA_SOCKET_PARENT$SOCKET_DIR"
assert recreate-socket crecisol_qa_socket_create
assert fresh-parent test "$CRECISOL_QA_SOCKET_PARENT" != "$parent"
parent=$CRECISOL_QA_SOCKET_PARENT
rmdir "$SOCKET_DIR"
assert cleanup-missing-child crecisol_qa_socket_cleanup
assert missing-child-parent-removed test ! -e "$parent"
rm "$foreign/keep"; rmdir "$foreign"
printf 'TOTAL %s controls\n' "$count"
