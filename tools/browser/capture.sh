#!/usr/bin/env bash
# Use the same isolated network and privilege drop as the two-browser rehearsal.
set -euo pipefail
if [[ $# != 4 || $(id -u) == 0 || $(id -g) == 0 ]]; then
  echo 'Usage: tools/browser/capture.sh PAIR_SOURCE SEED deck|crossing|market|watch|ruins NEW_DIRECTORY' >&2
  exit 2
fi
umask 077
home=$(mktemp -d)
trap 'rm -rf -- "$home"' EXIT
sudo -n /usr/bin/unshare --net -- /bin/sh -eu -c '
  /usr/sbin/ip link set dev lo up
  uid=$1 gid=$2 home=$3 path=$4
  shift 4
  exec /usr/bin/setpriv --reuid "$uid" --regid "$gid" --clear-groups --no-new-privs \
    --bounding-set=-all --inh-caps=-all --ambient-caps=-all \
    /usr/bin/env -i HOME="$home" PATH="$path" PLAYWRIGHT_BROWSERS_PATH=0 \
    DOTNET_PROCESSOR_COUNT=2 DOTNET_CLI_TELEMETRY_OPTOUT=1 WRANGLER_SEND_METRICS=false \
    node tools/browser/capture.mjs "$@"
' sh "$(id -u)" "$(id -g)" "$home" "$PATH" "$@"
