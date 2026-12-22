#!/bin/bash
# shoot.sh OUT SEED CAMERAS [PAGE]: photograph one island offline. SIZE=1600x900 to change the picture.
set -euo pipefail
cd "$(dirname "$0")/../.."; R=$PWD; S=$R/.local/studio; O=$S/out/$1; seed=$2; cams=$3; page=${4:-0}
export SIZE=${SIZE:-1120x700}
mkdir -p "$O/frames" "$S/charts"; rm -f "$O"/frames/*
if [ -z "${NOBUILD:-}" ]; then
  python3 -B tools/studio/translate.py
  dotnet build -c Release -v q --nologo tools/studio/Studio.csproj -o "$S/bin" > "$S/build.log" 2>&1 || { grep error "$S/build.log" | sort -u | head -30; exit 1; }
fi
[ -f "$S/charts/$seed.chart" ] && cp -n "$S/charts/$seed.chart" "$O/chart-$seed.chart" || true
dotnet "$S/bin/Studio.dll" "$O" "$seed" "$page" "$cams"
cp -n "$O/chart-$seed.chart" "$S/charts/$seed.chart" || true
if [ -n "${FOLK:-}" ]; then export FOLK=$O/folk.bin; fi
SHADERS=$S/light FRAMES=$O/frames EGL_PLATFORM=surfaceless LIBGL_ALWAYS_SOFTWARE=1 LP_NUM_THREADS=${THREADS:-8} "$S/tools/show" "$O/scene.bin" 2>&1 | grep -v MESA
i=0; while read -r n; do ffmpeg -nostdin -loglevel error -y -f rawvideo -pix_fmt rgb24 -s "$SIZE" -i "$O/frames/f$i.rgb" "$O/$n.png"; i=$((i+1)); done < "$O/names.txt"
rm -f "$O"/frames/*.rgb "$O/scene.bin" "$O/folk.bin"
