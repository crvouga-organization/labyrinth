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
python3 - "$O/scene/scene.json" "$F" "$cams" <<'P' > "$F/list"
import json, os, re, sys
rates = {l.split()[0]: re.search(r"clip=[\d.]+@(\d+)", l).group(1) for l in open(sys.argv[3]) if re.search(r"clip=[\d.]+@\d+", l) and l[0] != "#"}
for cam in json.load(open(sys.argv[1]))["cams"]:
    n, name = len(cam["frames"]), cam["name"]
    frame = lambda i: f"{sys.argv[2]}/{name}-{i:04d}.jpg"
    here = sum(os.path.exists(frame(i)) and os.path.getsize(frame(i)) > 0 for i in range(n))
    if here and name in rates:
        if here != n: sys.exit(f"{name}: {here} of {n} frames")
        print(name, rates[name])
P
while read -r name rate; do
  ffmpeg -v error -y -framerate "$rate" -i "$F/$name-%04d.jpg" -c:v libx264 -preset slow -crf 21 -pix_fmt yuv420p -vf "crop=trunc(iw/2)*2:trunc(ih/2)*2" -movflags +faststart -an "$O/$name.mp4"
  ffmpeg -v error -y -framerate "$rate" -i "$F/$name-%04d.jpg" -vf "fps=15,scale=${SMALL:-640}:-2:flags=lanczos" -c:v libwebp_anim -quality 62 -compression_level 5 -loop 0 -an "$O/$name.webp"
  ls -la "$O/$name.mp4" "$O/$name.webp" | awk '{ printf "%s %.1f MB\n", $NF, $5 / 1e6 }'
done < "$F/list"
