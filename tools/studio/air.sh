#!/bin/bash
# air.sh SEED [CAMERAS] [options as JSON]: time the offline viewer on a real Mac.
#   MAC=alias        an SSH host, taken from the environment and never written down
#   ONLY=beach,wood  SIZE=2560x1664  FRAMES=240  NOBUILD=1  NOPACK=1  OUT=name
#   TRY=file.json    {"name": [["exact text", "cheaper text"], ...], "other": "git ref"}: each name is a second
#                    translation of the shaders, with those lines changed or from that commit, timed beside the plain one
#   options: {"without":"shadows,ground","tries":[{"samples":2},{"scale":0.8},{"atlas":2048},{"far":3},{"dome":1024,"sky":1}]}
# One headless, silent Chrome with a profile of its own. Everything sent is one
# temporary folder, removed at the end whatever happens. One run at a time.
# The numbers are this viewer's: no simulation, no Unity, no display.
set -euo pipefail
cd "$(dirname "$0")/../.."; S=$PWD/.local/studio; seed=$1; cams=${2:-tools/studio/standing.cams}; more=${3:-}
[[ ${MAC:-} =~ ^[A-Za-z0-9][A-Za-z0-9._-]*$ ]] || { echo "Set MAC to a configured SSH host" >&2; exit 2; }
export SIZE=${SIZE:-2560x1664} BLOCKS=1; name=${OUT:-air-$seed}; O=$S/out/$name; mkdir -p "$O"
DRAW=0 tools/studio/shoot.sh "$name" "$seed" "$cams"
ssh=(ssh -T -oBatchMode=yes -oConnectTimeout=15 -oForwardAgent=no "$MAC")
exec 9> "${TMPDIR:-/var/tmp}/labyrinth-air.lock"; flock 9
python3 - "$more" > "$O/options.json" <<'P'
import json, os, sys
o = {"metal": True, "chrome": "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
     "time": int(os.environ.get("FRAMES", 240)), "size": os.environ["SIZE"]}
if os.environ.get("ONLY"): o["only"] = os.environ["ONLY"]
o.update(json.loads(sys.argv[1] or "{}"))
if os.environ.get("TRY"):
    names = list(json.load(open(os.environ["TRY"])))
    o["sets"] = {n: "sets/" + n for n in names}
    o["tries"] = o.get("tries", []) + [{"set": n} for n in names]
print(json.dumps(o))
P
rm -rf "$O/sets"; mkdir -p "$O/sets"
if [ -n "${TRY:-}" ]; then
  python3 - "$TRY" "$O/sets" <<'P'
import json, os, subprocess, sys
jobs = []
for name, change in json.load(open(sys.argv[1])).items():
    env = {**os.environ, "LOOK_OUT": f"{sys.argv[2]}/{name}"}
    # A ref, a list of changed lines, or both: {"from": ref, "lines": [...]}
    if isinstance(change, dict):
        change, lines = change["from"], change.get("lines", [])
        env["LOOK_PATCH"] = json.dumps(lines)
    if isinstance(change, str):
        env["LOOK_FROM"] = f"{sys.argv[2]}/../from-{name}"
        subprocess.run(["bash", "-euo", "pipefail", "-c", 'rm -rf "$1"; mkdir -p "$1"; git archive "$2" Assets/Labyrinth/Rendering/Resources tools/studio/look | tar -x -C "$1"', "-", env["LOOK_FROM"], change], check=True)
    else:
        env["LOOK_PATCH"] = json.dumps(change)
    jobs.append(subprocess.Popen([sys.executable, "-B", "tools/studio/look/translate.py"], env=env))
sys.exit(max(j.wait() for j in jobs))
P
fi
there=$("${ssh[@]}" 'mktemp -d -t labyrinth-look')
[[ $there == /*labyrinth-look* ]] || { echo "No folder on the Mac" >&2; exit 1; }
trap '"${ssh[@]}" "rm -rf -- '"'$there'"'"' EXIT
tar -chf - -C "$O" scene options.json sets -C "$S" look node/package.json node/node_modules/playwright-core -C "$PWD/tools/studio" --transform 's,^look/\(look.mjs\|view\.\),run/\1,' look/look.mjs look/view.js look/view.html |
  zstd -q -T4 -6 | "${ssh[@]}" "PATH=/opt/homebrew/bin:\$HOME/.local/share/mise/shims:\$PATH; node -e 'process.stdin.pipe(require(\"zlib\").createZstdDecompress()).pipe(process.stdout)' | tar -xf - -C '$there'"
note() { cat <<'R'
echo "$(/usr/sbin/sysctl -n machdep.cpu.brand_string), macOS $(sw_vers -productVersion), load $(uptime | sed 's/.*averages*: //'), $(pmset -g batt | head -1 | sed "s/.*'\(.*\)'/\1/"), $(pmset -g therm | grep -q 'No thermal' && echo 'no heat warning' || echo 'HEAT WARNING')"
R
}
{ echo 'set -eu; cd "$1"; export TMPDIR=$1 PATH=/opt/homebrew/bin:$HOME/.local/share/mise/shims:$PATH'; note
  echo 'PLAYWRIGHT=$1/node/package.json node run/look.mjs scene look out "$(cat options.json)" 2>&1'; note; } |
  "${ssh[@]}" /bin/bash -s "$there" | tee "$O/air.txt"
rm -f "$O"/apart-*.png "$O"/whole-*.png
"${ssh[@]}" "tar -cf - -C '$there/out' ." | tar --warning=no-unknown-keyword -xf - -C "$O"
