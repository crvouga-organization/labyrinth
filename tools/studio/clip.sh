#!/bin/bash
# clip.sh NAME SEED CAMERAS [options as JSON]: film every camera that has a "clip=6@30" in it.
#   Six seconds at thirty frames each. "to=ANCHOR;height;ANCHOR;height" also moves the camera from start to end, four more for every further stop.
#   SIZE=1280x800   JOBS=3 (browsers)   SMALL=640 (width of the small one)   ONLY=   NOBUILD=1   NOPACK=1   as for shoot.sh
# Leaves NAME/<camera>.mp4 and a small <camera>.webp that plays by itself. No sound: the live mix needs the game.
# The browsers share the frames as they get to them, so one free slot is enough and three are faster.
set -euo pipefail
cd "$(dirname "$0")/../.."; S=$PWD/.local/studio; O=$S/out/$1; cams=$3
export SIZE=${SIZE:-1280x800} PLAYWRIGHT=${PLAYWRIGHT:-$S/node/package.json}
heavy() { if [ -n "${HEAVY:-}" ]; then "$HEAVY" "$@"; else "$@"; fi; }
DRAW=0 tools/studio/shoot.sh "$1" "$2" "$cams"
F=$(mktemp -d "$O/frames.XXXXXX"); trap 'rm -rf -- "$F"' EXIT
films=$(awk '!/^#/ && /clip=/ { split($0, a, "@"); print $1 }' "$cams" | paste -sd,)
[ -n "$films" ] || { echo "No camera in $cams has a clip=SECONDS@RATE" >&2; exit 2; }
options=$(python3 -c 'import json,os,sys; o=json.loads(sys.argv[1] or "{}"); o.update(size=os.environ["SIZE"], share=True, only=os.environ.get("ONLY") or sys.argv[2]); print(json.dumps(o))' "${4:-}" "$films")
pids=(); for ((i = 0; i < ${JOBS:-3}; i++)); do heavy node tools/studio/look/look.mjs "$O/scene" "$S/look" "$F" "$options" > "$F/log.$i" 2>&1 & pids+=($!); done
bad=0; for p in "${pids[@]}"; do wait "$p" || bad=1; done
[ $bad = 0 ] || { cat "$F"/log.*; exit 1; }
tools/studio/film.sh "$O" "$cams" "$F"
