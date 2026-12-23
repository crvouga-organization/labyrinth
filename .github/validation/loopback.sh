#!/usr/bin/env bash
# Only the namespace setup needs privilege. Run all project code as the runner
# with a fresh home, no inherited groups, capabilities or Actions environment.
set -euo pipefail
if [[ $# -gt 1 || (${1-} != --browser && $# -ne 0) ]]; then
  echo 'Usage: loopback.sh [--browser]' >&2
  exit 2
fi
uid=$(id -u)
gid=$(id -g)
test "$uid" -ne 0
test "$gid" -ne 0
home=$(mktemp -d "$RUNNER_TEMP/recovery.XXXXXXXX")
trap 'rm -rf -- "$home"' EXIT

# No inherited groups. A GPU run gets only the one that opens the render node.
groups=--clear-groups
if [[ -n ${LABYRINTH_GPU-} ]]; then
  groups=--groups=$(stat -c %g /dev/dri/renderD128)
fi

sudo -n /usr/bin/unshare --net -- /bin/sh -eu -c '
  /usr/sbin/ip link set dev lo up
  marker=
  if [ "$5" = 1 ]; then marker=GITHUB_ACTIONS=true; fi
  uid=$1 gid=$2 home=$3 path=$4 turn=$7 groups=$8 gpu=$9
  if [ "$6" = --browser ]; then
    set -- npm --prefix tools/browser test
  else
    set -- npm --prefix platform/cloudflare test
  fi
  exec /usr/bin/setpriv --reuid "$uid" --regid "$gid" "$groups" --no-new-privs \
    --bounding-set=-all --inh-caps=-all --ambient-caps=-all \
    /usr/bin/env -i HOME="$home" PATH="$path" CI=true $marker npm_config_offline=true \
    PLAYWRIGHT_BROWSERS_PATH=0 DOTNET_PROCESSOR_COUNT=2 DOTNET_CLI_TELEMETRY_OPTOUT=1 LABYRINTH_TURN="$turn" LABYRINTH_GPU="$gpu" "$@"
' sh "$uid" "$gid" "$home" "$PATH" "${GITHUB_ACTIONS+1}" "${1-}" "${LABYRINTH_TURN-}" "$groups" "${LABYRINTH_GPU-}"
