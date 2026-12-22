#!/bin/bash
# shoot.sh OUT SEED CAMERAS [options as JSON]: photograph one island offline.
#   SIZE=1600x1000   ONLY=beach,brook   PAGE=1 (the pair's second island)   NOBUILD=1   NOPACK=1 (same scene again)   DRAW=0 (stop after packing)
set -euo pipefail
cd "$(dirname "$0")/../.."; R=$PWD; S=$R/.local/studio; O=$S/out/$1; seed=$2; cams=$3; more=${4:-}
export SIZE=${SIZE:-1120x700} PLAYWRIGHT=${PLAYWRIGHT:-$S/node/package.json}
heavy() { if [ -n "${HEAVY:-}" ]; then "$HEAVY" "$@"; else "$@"; fi; }
mkdir -p "$O" "$S/charts"
if [ -z "${NOBUILD:-}" ]; then
  python3 -B tools/studio/look/translate.py > "$S/translate.log" 2>&1 & t=$!
  dotnet build -c Release -v q --nologo tools/studio/Studio.csproj -o "$S/bin" > "$S/build.log" 2>&1 || { grep error "$S/build.log" | sort -u | head -30; exit 1; }
  wait $t || { tail -30 "$S/translate.log"; exit 1; }
fi
if [ -z "${NOPACK:-}" ]; then
  [ ! -f "$S/charts/$seed.chart" ] || [ -f "$O/chart-$seed.chart" ] || cp "$S/charts/$seed.chart" "$O/chart-$seed.chart"
  heavy dotnet "$S/bin/Studio.dll" "$O" "$seed" "${PAGE:-0}" "$cams"
  [ -f "$S/charts/$seed.chart" ] || cp "$O/chart-$seed.chart" "$S/charts/$seed.chart"
fi
[ "${DRAW:-1}" != 0 ] || exit 0
options=$(python3 -c 'import json,os,sys; o=json.loads(sys.argv[1] or "{}"); o.setdefault("size",os.environ["SIZE"]); e=os.environ.get("ONLY"); e and o.setdefault("only",e); c=os.environ.get("CHROME"); c and o.setdefault("chrome",c); print(json.dumps(o))' "$more")
heavy node tools/studio/look/look.mjs "$O/scene" "$S/look" "$O" "$options"
