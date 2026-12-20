#!/bin/bash
# End to end: opens the real app, drags a JPG out of a Finder window, presses Shift, and drops it on PNG.
set -u
cd "$(dirname "$0")/.."; mkdir -p ../shots build; S=$(cd ../shots && pwd)
T=$HOME/draggy-test; rm -rf "$T"; mkdir "$T"; sips -Z 800 -s format jpeg "/System/Library/Desktop Pictures/iMac Blue.heic" --out "$T/photo.jpg" >/dev/null
swiftc -o build/drag tests/drag.swift
defaults write app.draggy.mac welcomed -bool true
open /Applications/Draggy.app; sleep 3
pgrep -x Draggy || { echo "Draggy isn't running"; exit 1; }
osascript <<OSA
tell application "Finder"
  activate
  open (POSIX file "$T" as alias)
  delay 2
  set current view of front Finder window to icon view
  set bounds of front Finder window to {60, 80, 700, 560}
  delay 1
  set position of item "photo.jpg" of front Finder window to {150, 120}
  delay 1
  get position of item "photo.jpg" of front Finder window
end tell
OSA
screencapture -x "$S/finder-before.png"
ids=$(/Applications/Draggy.app/Contents/MacOS/Draggy --list "$T/photo.jpg" | head -1); echo "wheel: $ids"
read -r dx dy <<< "$(python3 -c '
import sys, math
ids = sys.argv[1].split(); a = 2 * math.pi * ids.index("png") / len(ids)
print(round(114 * math.sin(a)), round(-114 * math.cos(a)))' "$ids")"
build/drag "${DRAG_X:-210}" "${DRAG_Y:-250}" "$dx" "$dy" "$S/finder-wheel.png"
sleep 2; screencapture -x "$S/finder-after.png"
ls -la "$T"
file "$T/photo.png" | grep "PNG image" && [ -f "$T/photo.jpg" ] && echo "PASS: dropped on PNG, original kept"
