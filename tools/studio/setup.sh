#!/bin/bash
# setup.sh: fetch the shader translators without installing them, and compile the viewer.
# Ubuntu or Debian. Everything lands in .local/studio, outside Git.
set -euo pipefail
cd "$(dirname "$0")/../.."; T=$PWD/.local/studio/tools; mkdir -p "$T"
if [ ! -x "$T/usr/bin/spirv-cross" ]; then
  (cd "$T" && apt-get download glslang-tools spirv-tools spirv-cross libegl-dev libgles-dev libgl-dev && for d in *.deb; do dpkg -x "$d" .; done)
fi
gcc -O2 -w -I"$T/usr/include" -o "$T/show" tools/studio/show.c -l:libEGL.so.1 -l:libGLESv2.so.2 -lm
if [ ! -f .local/StreamingAssets/Ingredients/ingredients.index ]; then
  dotnet run --project tools/ingredients -c Release -- stage "$PWD/.local/StreamingAssets" --cache "$PWD/.local/art-cache" > .local/studio/ingredients.json
fi
echo ready
