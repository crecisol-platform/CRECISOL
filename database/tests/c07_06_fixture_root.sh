#!/usr/bin/env bash
# Isolated MySQL fixture credentials and owned-container lifecycle. No product use.
case $- in *x*) printf '%s\n' 'FAIL: tracing is unsafe for fixture credentials' >&2; return 1;; esac
CRECISOL_QA_ROOT_DIR=''
CRECISOL_QA_ROOT_NAME=''
CRECISOL_QA_ROOT_ID=''
CRECISOL_QA_ROOT_LAUNCH_ATTEMPTED=0
CRECISOL_QA_ROOT_LABEL='io.crecisol.qa.fixture-root'

crecisol_qa_root_dir_valid() {
  local dir=${CRECISOL_QA_ROOT_DIR:-}
  [[ "$dir" =~ ^/tmp/crecisol-qa-root\.[a-zA-Z0-9]{12}$ ]] &&
    [ -d "$dir" ] && [ ! -L "$dir" ] && [ -O "$dir" ] &&
    [ "$(/usr/bin/stat -c %a -- "$dir")" = 700 ]
}

crecisol_qa_root_destroy() {
  [ -n "${CRECISOL_QA_ROOT_DIR:-}" ] || return 0
  crecisol_qa_root_dir_valid || return 1
  local dir=$CRECISOL_QA_ROOT_DIR
  /usr/bin/rm -f -- "$dir/password" "$dir/client.cnf" "$dir/cid" || return 1
  if [ -d "$dir/docker-config" ]; then
    [ ! -L "$dir/docker-config" ] && [ -O "$dir/docker-config" ] || return 1
    /usr/bin/rmdir -- "$dir/docker-config" || return 1
  fi
  /usr/bin/rmdir -- "$dir" || return 1
  CRECISOL_QA_ROOT_DIR='' CRECISOL_QA_ROOT_NAME='' CRECISOL_QA_ROOT_ID='' CRECISOL_QA_ROOT_LAUNCH_ATTEMPTED=0
}

crecisol_qa_root_create() {
  [ "$#" -eq 1 ] && [ -z "$CRECISOL_QA_ROOT_DIR" ] || return 1
  [[ "$1" =~ ^crecisol-c[0-9]{2}-[a-zA-Z0-9-]+$ ]] || return 1
  case $- in *x*) return 1;; esac
  CRECISOL_QA_ROOT_NAME=$1
  CRECISOL_QA_ROOT_DIR=$(umask 077; /usr/bin/mktemp -d /tmp/crecisol-qa-root.XXXXXXXXXXXX) || return 1
  local dir=$CRECISOL_QA_ROOT_DIR
  if ! (umask 077; /usr/bin/mkdir -m 700 "$dir/docker-config" &&
      /usr/bin/openssl rand -hex 32 > "$dir/password" &&
      /usr/bin/grep -Eq '^[a-f0-9]{64}$' "$dir/password" &&
      [ "$(/usr/bin/wc -c < "$dir/password")" -eq 65 ] &&
      { printf '[client]\nuser=root\npassword='; /usr/bin/cat -- "$dir/password"; } > "$dir/client.cnf" &&
      /usr/bin/chmod 600 "$dir/password" "$dir/client.cnf"); then
    crecisol_qa_root_destroy || :
    return 1
  fi
  if ! crecisol_qa_root_assert_ready; then
    crecisol_qa_root_destroy || :
    return 1
  fi
}

crecisol_qa_root_assert_ready() {
  crecisol_qa_root_dir_valid || return 1
  local dir=$CRECISOL_QA_ROOT_DIR
  local file
  for file in password client.cnf; do
    [ -f "$dir/$file" ] && [ ! -L "$dir/$file" ] && [ -O "$dir/$file" ] &&
      [ "$(/usr/bin/stat -c %a -- "$dir/$file")" = 600 ] || return 1
  done
  [ -d "$dir/docker-config" ] && [ ! -L "$dir/docker-config" ] &&
    [ -O "$dir/docker-config" ] && [ "$(/usr/bin/stat -c %a -- "$dir/docker-config")" = 700 ] &&
    [ "$(/usr/bin/wc -c < "$dir/password")" -eq 65 ] &&
    /usr/bin/grep -Eq '^[a-f0-9]{64}$' "$dir/password" &&
    /usr/bin/cmp -s <(printf '[client]\nuser=root\npassword='; /usr/bin/cat -- "$dir/password") "$dir/client.cnf"
}

crecisol_qa_root_mode_safe() {
  [ "$#" -eq 1 ] && [[ "$1" =~ ^[0-7]?[0-7][0145][0145]$ ]]
}

# Every migrated fixture uses the same explicit local daemon and private config.
# Never inherit Docker contexts, service credentials, proxies or executable paths.
docker() {
  crecisol_qa_root_dir_valid || return 1
  local dir=$CRECISOL_QA_ROOT_DIR
  [ -d "$dir/docker-config" ] && [ ! -L "$dir/docker-config" ] &&
    [ -O "$dir/docker-config" ] && [ "$(/usr/bin/stat -c %a -- "$dir/docker-config")" = 700 ] || return 1
  case ${1:-} in run|exec|logs|rm|ps|container) ;; *) return 1;; esac
  [ -f /usr/bin/docker ] && [ ! -L /usr/bin/docker ] && [ -x /usr/bin/docker ] &&
    [ "$(/usr/bin/stat -c %u /usr/bin/docker)" = 0 ] || return 1
  local mode
  mode=$(/usr/bin/stat -c %a /usr/bin/docker) || return 1
  crecisol_qa_root_mode_safe "$mode" || return 1
  if [ "$1" = run ]; then CRECISOL_QA_ROOT_LAUNCH_ATTEMPTED=1; fi
  /usr/bin/env -i PATH=/usr/bin:/bin HOME="$dir" TMPDIR="$dir" LC_ALL=C \
    /usr/bin/docker --host unix:///var/run/docker.sock --config "$dir/docker-config" "$@"
}

crecisol_qa_root_owned() {
  crecisol_qa_root_dir_valid || return 1
  local dir=$CRECISOL_QA_ROOT_DIR nonce=${CRECISOL_QA_ROOT_DIR##*.} id observed saved
  id=$(docker ps -aq --no-trunc --filter "label=$CRECISOL_QA_ROOT_LABEL=$nonce") || return 1
  [ -n "$id" ] || return 0
  [[ "$id" =~ ^[a-f0-9]{64}$ ]] || return 1
  if [ -e "$dir/cid" ]; then
    [ -f "$dir/cid" ] && [ ! -L "$dir/cid" ] && [ -O "$dir/cid" ] || return 1
    saved=$(< "$dir/cid")
    [ "$saved" = "$id" ] || return 1
  fi
  observed=$(docker container inspect --format '{{.Id}} {{.Name}} {{index .Config.Labels "io.crecisol.qa.fixture-root"}}' "$id") || return 1
  [ "$observed" = "$id /$CRECISOL_QA_ROOT_NAME $nonce" ] || return 1
  printf '%s\n' "$id"
}

crecisol_qa_root_prove() {
  crecisol_qa_root_assert_ready || return 1
  local id mode mount env pid answer ready=0 denied attempt
  id=$(crecisol_qa_root_owned) || return 1
  [ -n "$id" ] && [ -f "$CRECISOL_QA_ROOT_DIR/cid" ] || return 1
  mode=$(docker container inspect --format '{{.HostConfig.NetworkMode}} {{.HostConfig.Privileged}} {{.HostConfig.PublishAllPorts}} {{len .HostConfig.PortBindings}}' "$id") || return 1
  [ "$mode" = 'none false false 0' ] || return 1
  mount=$(docker container inspect --format '{{range .Mounts}}{{if eq .Destination "/run/crecisol-qa-credentials"}}{{.Type}} {{.Source}} {{.RW}}{{end}}{{end}}' "$id") || return 1
  [ "$mount" = "bind $CRECISOL_QA_ROOT_DIR false" ] || return 1
  env=$(docker container inspect --format '{{range .Config.Env}}{{println .}}{{end}}' "$id") || return 1
  /usr/bin/grep -Fxq 'MYSQL_ROOT_HOST=localhost' <<< "$env" &&
    /usr/bin/grep -Fxq 'MYSQL_ROOT_PASSWORD_FILE=/run/crecisol-qa-credentials/password' <<< "$env" || return 1
  if /usr/bin/grep -Eq '^MYSQL_(ROOT_PASSWORD|ALLOW_EMPTY_PASSWORD|RANDOM_ROOT_PASSWORD)=' <<< "$env"; then return 1; fi
  local -a client=(mysql --defaults-file=/run/crecisol-qa-credentials/client.cnf --no-login-paths --protocol=socket -uroot --connect-timeout=5 -N -B)
  for ((attempt=0; attempt<90; attempt++)); do
    pid=$(docker exec --user 0:0 "$id" cat /proc/1/comm 2>/dev/null) || pid=''
    if [ "$pid" = mysqld ]; then
      answer=$(docker exec --user 0:0 "$id" "${client[@]}" -e 'SELECT 1' 2>/dev/null) || answer=''
      if [ "$answer" = 1 ]; then ready=1; break; fi
    fi
    /usr/bin/sleep 1
  done
  [ "$ready" -eq 1 ] || return 1
  answer=$(docker exec --user 0:0 "$id" "${client[@]}" -e "SELECT Host FROM mysql.user WHERE User='root' ORDER BY Host") || return 1
  [ "$answer" = localhost ] || return 1
  if denied=$(docker exec --user 0:0 "$id" mysql --no-defaults --no-login-paths --protocol=socket -uroot --skip-password --connect-timeout=5 -N -B -e 'SELECT 1' 2>&1); then return 1; fi
  [[ "$denied" == *'ERROR 1045 (28000)'* ]] || return 1
  answer=$(docker exec --user 0:0 "$id" "${client[@]}" -e 'SELECT 1') || return 1
  [ "$answer" = 1 ] || return 1
  CRECISOL_QA_ROOT_ID=$id
  printf '%s\n' 'PASS private root file, final MySQL, localhost-only root and empty-password denial'
}

crecisol_qa_root_cleanup() {
  [ -n "$CRECISOL_QA_ROOT_DIR" ] || return 0
  [ "$#" -le 1 ] || return 1
  if [ "$CRECISOL_QA_ROOT_LAUNCH_ATTEMPTED" = 0 ]; then
    crecisol_qa_root_destroy
    return
  fi
  local id status=0
  id=$(crecisol_qa_root_owned) || return 1
  if [ -n "$id" ]; then
    if [ "${1:-}" = restore-socket-owner ]; then
      docker exec --user root "$id" chown -R "$(/usr/bin/id -u):$(/usr/bin/id -g)" /var/run/mysqld >/dev/null 2>&1 || status=1
    elif [ "$#" -ne 0 ]; then return 1; fi
    docker rm -f -v "$id" >/dev/null 2>&1 || return 1
  fi
  id=$(crecisol_qa_root_owned) || return 1
  [ -z "$id" ] || return 1
  crecisol_qa_root_destroy || return 1
  return "$status"
}
