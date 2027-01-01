#!/usr/bin/env bash
# The AppImage opens its window (run under xvfb-run): window.sh <AppImage>
APPIMAGE_EXTRACT_AND_RUN=1 "$1" --config-dir "$(mktemp -d)" &
app=$!
for _ in $(seq 60); do
  if xwininfo -root -tree | grep -q '"OpenJamboree"'; then echo "window open"; kill $app; exit 0; fi
  kill -0 $app || { echo "the launcher closed" >&2; exit 1; }
  sleep 1
done
echo "no window after a minute" >&2; kill $app; exit 1
