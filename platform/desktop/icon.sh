#!/bin/sh
# Render the first-party master using a local FFmpeg with the librsvg decoder.
set -eu
umask 077
out=${1:?Specify a new icon output directory}
source=$(dirname "$0")/Icon.svg
mkdir "$out"
mkdir "$out/Labyrinth.iconset"
for size in 16 32 128 256 512; do
    for scale in 1 2; do
        suffix=""
        if [ "$scale" -eq 2 ]; then suffix="@2x"; fi
        width=$((size * scale))
        ffmpeg -nostdin -v error -n -threads 1 -i "$source" -frames:v 1 -threads 1 \
            -vf "scale=$width:$width:flags=lanczos" -pix_fmt rgba \
            "$out/Labyrinth.iconset/icon_${size}x${size}$suffix.png"
    done
done
cp "$out/Labyrinth.iconset/icon_512x512@2x.png" "$out/Labyrinth.png"
if [ "$(uname -s)" = Darwin ]; then
    /usr/bin/iconutil -c icns -o "$out/Labyrinth.icns" "$out/Labyrinth.iconset"
fi
