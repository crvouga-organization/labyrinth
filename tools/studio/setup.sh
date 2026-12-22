#!/bin/bash
# setup.sh: fetch the shader translators and a browser driver without installing them.
# Ubuntu or Debian. Everything lands in .local/studio, outside Git.
set -euo pipefail
cd "$(dirname "$0")/../.."; T=$PWD/.local/studio/tools; mkdir -p "$T"
if [ ! -x "$T/usr/bin/spirv-cross" ]; then
  (cd "$T" && apt-get download glslang-tools spirv-tools spirv-cross && for d in *.deb; do dpkg -x "$d" .; done)
fi
pin=$(python3 -c 'import json; print(json.load(open("tools/browser/package.json"))["devDependencies"]["playwright-core"])' 2>/dev/null || echo 1.66.0)
N=.local/studio/node; mkdir -p "$N"
[ -d "$N/node_modules/playwright-core" ] || (cd "$N" && { [ -f package.json ] || echo '{"private":true}' > package.json; } && npm i --no-audit --no-fund "playwright-core@$pin")
if [ ! -f .local/StreamingAssets/Ingredients/ingredients.index ]; then
  dotnet run --project tools/ingredients -c Release -- stage "$PWD/.local/StreamingAssets" --cache "$PWD/.local/art-cache" > .local/studio/ingredients.json
fi
echo ready
