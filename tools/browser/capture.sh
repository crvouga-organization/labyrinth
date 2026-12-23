#!/usr/bin/env bash
# Use the same isolated network and privilege drop as the two-browser rehearsal.
set -euo pipefail
if [[ ($# != 4 && ! ($# == 5 && $5 == --stream-stills)) || $(id -u) == 0 || $(id -g) == 0 ]]; then
  echo 'Usage: tools/browser/capture.sh PAIR_SOURCE SEED deck|listen|crossing|market|watch|ruins|sight|sight-plan NEW_DIRECTORY [--stream-stills]' >&2
  exit 2
fi
# One recording at a time on this computer. This also stops a lost one's browsers.
if [[ -z ${LABYRINTH_TURN-} ]]; then
  exec python3 -IB "$(dirname -- "${BASH_SOURCE[0]}")/../headless/turns.py" render -- "$0" "$@"
fi
umask 077
case ${LABYRINTH_CAPTURE_RENDERER:-swiftshader} in
  swiftshader) renderer=swiftshader ;;
  llvmpipe) renderer=llvmpipe ;;
  *) echo 'Use swiftshader or llvmpipe for LABYRINTH_CAPTURE_RENDERER' >&2; exit 2 ;;
esac
home=$(mktemp -d)
trap 'rm -rf -- "$home"' EXIT
sudo -n /usr/bin/unshare --net -- /bin/sh -eu -c '
  /usr/sbin/ip link set dev lo up
  uid=$1 gid=$2 home=$3 path=$4 renderer=$5 turn=$6
  shift 6
  exec /usr/bin/setpriv --reuid "$uid" --regid "$gid" --clear-groups --no-new-privs \
    --bounding-set=-all --inh-caps=-all --ambient-caps=-all \
    /usr/bin/env -i HOME="$home" PATH="$path" PLAYWRIGHT_BROWSERS_PATH=0 \
    LABYRINTH_CAPTURE_RENDERER="$renderer" LABYRINTH_TURN="$turn" \
    DOTNET_PROCESSOR_COUNT=2 DOTNET_CLI_TELEMETRY_OPTOUT=1 WRANGLER_SEND_METRICS=false \
    node tools/browser/capture.mjs "$@"
' sh "$(id -u)" "$(id -g)" "$home" "$PATH" "$renderer" "$LABYRINTH_TURN" "$@"
