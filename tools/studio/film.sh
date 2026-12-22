#!/bin/bash
# film.sh OUT CAMERAS FRAMES: encode the numbered pictures that look.mjs left in FRAMES.
#   SMALL=640 (width of the small one)   used by clip.sh
set -euo pipefail
cd "$(dirname "$0")/../.."; O=$1; cams=$2; F=$3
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
  ffmpeg -nostdin -v error -y -framerate "$rate" -i "$F/$name-%04d.jpg" -c:v libx264 -preset slow -crf 21 -pix_fmt yuv420p -vf "crop=trunc(iw/2)*2:trunc(ih/2)*2" -movflags +faststart -an "$O/$name.mp4"
  ffmpeg -nostdin -v error -y -framerate "$rate" -i "$F/$name-%04d.jpg" -vf "fps=15,scale=${SMALL:-640}:-2:flags=lanczos" -c:v libwebp_anim -quality 62 -compression_level 5 -loop 0 -an "$O/$name.webp"
  ls -la "$O/$name.mp4" "$O/$name.webp" | awk '{ printf "%s %.1f MB\n", $NF, $5 / 1e6 }'
done < "$F/list"
