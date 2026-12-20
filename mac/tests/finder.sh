#!/bin/bash
# End to end: opens the real app, drags a JPG out of a Finder window, presses Shift, and drops it on PNG.
# Then again, through the Tools sub-wheel onto Rotate.
set -u
cd "$(dirname "$0")/.."; mkdir -p ../shots build; S=$(cd ../shots && pwd)
T=$HOME/draggy-test; rm -rf "$T"; mkdir "$T"; sips -Z 800 -s format jpeg "/System/Library/Desktop Pictures/iMac Blue.heic" --out "$T/photo.jpg" >/dev/null
swiftc -o build/drag tests/drag.swift
swiftc -o build/key tests/key.swift
open /Applications/Draggy.app; sleep 3
screencapture -x "$S/welcome.png"   # left open on purpose: the first drag has to close it
pgrep -x Draggy || { echo "Draggy isn't running"; exit 1; }
side=$(osascript <<OSA
tell application "Finder"
  activate
  open (POSIX file "$T" as alias)
  delay 2
  set current view of front Finder window to icon view
  set bounds of front Finder window to {60, 80, 700, 560}
  delay 1
  set position of item "photo.jpg" of front Finder window to {150, 120}
  delay 1
  get sidebar width of front Finder window
end tell
OSA
)
screencapture -x "$S/finder-before.png"
ids=$(/Applications/Draggy.app/Contents/MacOS/Draggy --list "$T/photo.jpg" | head -1); echo "wheel: $ids"
spot() { # offset of sector $1 of $2
  python3 -c 'import sys, math; i, n = map(int, sys.argv[1:]); a = 2 * math.pi * i / n; print(round(114 * math.sin(a)), round(-114 * math.cos(a)))' "$1" "$2"
}
sector() { local i=0 x; for x in $2; do [ "$x" = "$1" ] && { echo $i; return; }; i=$((i+1)); done; }
x=$((60 + side + 150)); y=253
build/drag $x $y "$S/finder-wheel.png" $(spot "$(sector png "$ids")" "$(wc -w <<< "$ids")")
sleep 2; screencapture -x "$S/finder-after.png"
# The Tools sub-wheel has 7 sectors; Rotate is the fourth.
build/drag $x $y "$S/finder-tools.png" $(spot 0 7) $(spot 3 7)
sleep 2
# Resize asks for a size first: Return accepts it.
build/drag $x $y "$S/finder-resize.png" $(spot 0 7) $(spot 1 7)
sleep 2; screencapture -x "$S/dialog-resize.png"; build/key 36; sleep 2
# Select everything (Cmd+A) and convert the batch to PDF: Draggy asks where to save.
osascript -e 'tell application "Finder" to activate'; sleep 1
build/key 0 cmd; sleep 1
pdf=($(/Applications/Draggy.app/Contents/MacOS/Draggy --list "$T"/*.* | head -1)); echo "batch wheel: ${pdf[*]}"
build/drag $x $y "$S/finder-batch.png" $(spot "$(sector pdf "${pdf[*]}")" ${#pdf[@]})
sleep 2; screencapture -x "$S/dialog-save.png"; build/key 36; sleep 3
screencapture -x "$S/batch-done.png"
ls -la "$T"; ok=0
[ -f "$T/photo.jpg" ] || { echo "FAIL: original is gone"; ok=1; }
file "$T/photo.png" | grep "PNG image" || { echo "FAIL: no PNG"; ok=1; }
file "$T/photo (rotated).jpg" | grep "JPEG image" || { echo "FAIL: not rotated"; ok=1; }
file "$T/photo (resized).jpg" | grep "JPEG image" || { echo "FAIL: not resized"; ok=1; }
[ "$(ls "$T/Converted to PDF" | grep -c pdf)" = 4 ] || { echo "FAIL: batch"; ls -R "$T"; ok=1; }
[ $ok = 0 ] && echo "PASS: all drops worked, original kept"; exit $ok
