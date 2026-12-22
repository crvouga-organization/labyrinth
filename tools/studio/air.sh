#!/bin/bash
# air.sh SEED [CAMERAS] [options as JSON]: time the offline viewer on a real Mac.
#   MAC=alias        an SSH host, taken from the environment and never written down, or "here": this machine's own chip
#   ONLY=beach,wood  SIZE=2560x1664  FRAMES=240  NOBUILD=1  NOPACK=1  OUT=name   LOOK=look (the folder of translated shaders)
#   TRY=file.json    {"name": [["exact text", "cheaper text"], ...], "other": "git ref"}: each name is a second
#                    translation of the shaders, with those lines changed or from that commit, timed beside the plain one
#   BESIDE=name:look  another exported scene with its own shaders, timed turn about with the first
#   options: {"without":"shadows,ground","tries":[{"samples":2},{"scale":0.8},{"atlas":2048},{"far":3},{"dome":1024,"sky":1}]}
#   PICTURES=1       no timing: a picture of every camera comes back as NAME/<camera>.png
#   CLIP=1           no timing: every camera with a "clip=6@30" comes back as <camera>.mp4 and a small <camera>.webp.
#                    SIZE is 1280x720 then. Chrome on the Mac encodes, NOSMALL=1 leaves the small one out.
# One headless, silent Chrome with a profile of its own. Everything sent is one
# temporary folder, removed at the end whatever happens. One run at a time.
# The numbers are this viewer's: no simulation, no Unity, no display.
set -euo pipefail
cd "$(dirname "$0")/../.."; S=$PWD/.local/studio; seed=$1; cams=${2:-tools/studio/standing.cams}; more=${3:-}
[[ ${MAC:-} =~ ^[A-Za-z0-9][A-Za-z0-9._-]*$ ]] || { echo "Set MAC to a configured SSH host" >&2; exit 2; }
[ -n "${CLIP:-}" ] && SIZE=${SIZE:-1280x720}
export MAC SIZE=${SIZE:-2560x1664} BLOCKS=1 CLIP=${CLIP:-} PICTURES=${PICTURES:-}; L=${LOOK:-look}; name=${OUT:-air-$seed}; O=$S/out/$name; mkdir -p "$O"
DRAW=0 tools/studio/shoot.sh "$name" "$seed" "$cams"
mac() { if [ "$MAC" = here ]; then bash -c "$*"; else ssh -T -oBatchMode=yes -oConnectTimeout=15 -oForwardAgent=no "$MAC" "$@"; fi; }
exec 9> "${TMPDIR:-/var/tmp}/labyrinth-$([ "$MAC" = here ] && echo here || echo air).lock"; flock 9
python3 - "$more" "$cams" > "$O/options.json" <<'P'
import json, os, re, sys
o = {"time": int(os.environ.get("FRAMES", 240)), "size": os.environ["SIZE"]}
if os.environ["MAC"] != "here": o.update(metal=True, chrome="/Applications/Google Chrome.app/Contents/MacOS/Google Chrome")
if os.environ["CLIP"] or os.environ["PICTURES"]: del o["time"]
films = {l.split()[0]: int(re.search(r"clip=[\d.]+@(\d+)", l).group(1)) for l in open(sys.argv[2]) if l[0] != "#" and re.search(r"clip=[\d.]+@\d+", l)}
if os.environ["CLIP"]:
    if not films: sys.exit("No camera has a clip=SECONDS@RATE")
    o["only"], o["film"] = ",".join(films), films
if os.environ.get("ONLY"): o["only"] = os.environ["ONLY"]
o.update(json.loads(sys.argv[1] or "{}"))
if os.environ.get("BESIDE"):
    o["beside"] = True
    o.setdefault("tries", [{"name": os.environ["BESIDE"], "beside": True}])
if os.environ.get("TRY"):
    names = list(json.load(open(os.environ["TRY"])))
    o["sets"] = {n: "sets/" + n for n in names}
    o["tries"] = o.get("tries", []) + [{"set": n, "name": n} for n in names if n not in [t.get("set") for t in o.get("tries", []) if set(t) <= {"set", "name"}]]
print(json.dumps(o))
P
rm -rf "$O/sets"; mkdir -p "$O/sets"
if [ -n "${TRY:-}" ]; then
  python3 - "$TRY" "$O/sets" <<'P'
import json, os, shutil, subprocess, sys
jobs = []
for name, change in json.load(open(sys.argv[1])).items():
    env = {**os.environ, "LOOK_OUT": f"{sys.argv[2]}/{name}"}
    # {"over": [folder, folder]}: translated already, the files of the later ones over those of the first.
    if isinstance(change, dict) and "over" in change:
        for folder in change["over"]: shutil.copytree(folder, env["LOOK_OUT"], dirs_exist_ok=True)
        continue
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
sys.exit(max([j.wait() for j in jobs], default=0))
P
fi
rm -rf "$O/beside"; mkdir -p "$O/beside"
if [ -n "${BESIDE:-}" ]; then ln -s "$S/out/${BESIDE%%:*}/scene" "$O/beside/scene"; ln -s "$S/${BESIDE##*:}" "$O/beside/look"; fi
there=$(mac 'mktemp -d -t labyrinth-look.XXXXXXXX')
[[ $there == /*labyrinth-look* ]] || { echo "No folder on the Mac" >&2; exit 1; }
trap 'mac "rm -rf -- '"'$there'"'"' EXIT
tar -chf - -C "$O" scene options.json sets beside -C "$S" "$L" node/package.json node/node_modules/playwright-core -C "$PWD/tools/studio" --transform 's,^look/\(look.mjs\|view\.\),run/\1,;s,^'"$L"'/,look/,' look/look.mjs look/view.js look/view.html |
  zstd -q -T4 -6 | mac "PATH=/opt/homebrew/bin:\$HOME/.local/share/mise/shims:\$PATH; node -e 'process.stdin.pipe(require(\"zlib\").createZstdDecompress()).pipe(process.stdout)' | tar -xf - -C '$there'"
note() { [ "$MAC" != here ] || { echo 'echo "$(uname -sm), load $(cut -d" " -f1-3 /proc/loadavg)"'; return; }; cat <<'R'
echo "$(/usr/sbin/sysctl -n machdep.cpu.brand_string), macOS $(sw_vers -productVersion), load $(uptime | sed 's/.*averages*: //'), $(pmset -g batt | head -1 | sed "s/.*'\(.*\)'/\1/"), $(pmset -g therm | grep -q 'No thermal' && echo 'no heat warning' || echo 'HEAT WARNING')"
R
}
{ echo 'set -eu; cd "$1"; export TMPDIR=$1 PATH=/opt/homebrew/bin:$HOME/.local/share/mise/shims:$PATH'; note
  echo 'PLAYWRIGHT=$1/node/package.json node run/look.mjs scene look out "$(cat options.json)" 2>&1'; note; } |
  mac /bin/bash -s "$there" | tee "$O/air.txt"
rm -f "$O"/apart-*.png "$O"/whole-*.png
mac "tar -cf - -C '$there/out' ." | tar --warning=no-unknown-keyword -xf - -C "$O"
if [ -n "$CLIP" ]; then
  # Put into a container here, without encoding again. The small one is made from it.
  python3 -c 'import json,sys; [print(k, v) for k, v in json.load(open(sys.argv[1]))["film"].items()]' "$O/options.json" | while read -r film rate; do
    [ -f "$O/$film.h264" ] || continue
    ffmpeg -nostdin -v error -y -framerate "$rate" -i "$O/$film.h264" -c copy -bsf:v "setts=ts=N/$rate/TB:duration=1/$rate/TB" -movflags +faststart "$O/$film.mp4" && rm -f "$O/$film.h264"
    [ -n "${NOSMALL:-}" ] || ffmpeg -nostdin -v error -y -i "$O/$film.mp4" -vf "fps=15,scale=${SMALL:-640}:-2:flags=lanczos" -c:v libwebp_anim -quality 62 -compression_level 3 -loop 0 -an "$O/$film.webp"
  done
fi
