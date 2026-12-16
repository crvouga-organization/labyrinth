#!/usr/bin/env bash
# Only the namespace setup needs privilege. Run all project code as the runner
# with a fresh home, no inherited groups, capabilities or Actions environment.
set -euo pipefail
uid=$(id -u)
gid=$(id -g)
test "$uid" -ne 0
test "$gid" -ne 0
home=$(mktemp -d "$RUNNER_TEMP/recovery.XXXXXXXX")
trap 'rm -rf -- "$home"' EXIT

sudo -n /usr/bin/unshare --net -- /bin/sh -eu -c '
  /usr/sbin/ip link set dev lo up
  marker=
  if [ "$5" = 1 ]; then marker=GITHUB_ACTIONS=true; fi
  exec /usr/bin/setpriv --reuid "$1" --regid "$2" --clear-groups --no-new-privs \
    --bounding-set=-all --inh-caps=-all --ambient-caps=-all \
    /usr/bin/env -i HOME="$3" PATH="$4" CI=true $marker npm_config_offline=true \
    npm --prefix platform/cloudflare test
' sh "$uid" "$gid" "$home" "$PATH" "${GITHUB_ACTIONS+1}"
