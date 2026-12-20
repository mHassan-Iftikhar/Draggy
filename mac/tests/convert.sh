#!/bin/bash
# Converts sample files to everything the wheel offers and checks that each result really is that format.
# Each sample runs in its own background process.
# Usage: tests/convert.sh <Draggy binary> <work folder>
set -u
command -v ffmpeg >/dev/null && [ -x "$1" ] || { echo "needs ffmpeg and the Draggy binary"; exit 1; }
D=$1; W=$2; FF=$(command -v ffmpeg); PROBE=$(command -v ffprobe); bad=0
rm -rf "$W"; mkdir -p "$W/in" "$W/out"; cd "$W/in" || exit 1

# A real photo if the system has one, otherwise a test pattern.
for p in /System/Library/Desktop\ Pictures/*.heic /System/Library/Desktop\ Pictures/*.jpg /Library/User\ Pictures/*/*.heic; do
  [ -f "$p" ] && sips -Z 1600 -s format jpeg "$p" --out photo.jpg >/dev/null 2>&1 && [ -f photo.jpg ] && echo "photo: $p" && break
done
gen() { "$FF" -loglevel error -y "$@"; }
[ -f photo.jpg ] || gen -f lavfi -i testsrc2=s=1600x1000 -frames:v 1 photo.jpg
gen -f lavfi -i "color=red@0.5:s=640x480,format=rgba" -frames:v 1 alpha.png
gen -f lavfi -i testsrc2=s=1280x720:d=4:r=25 -f lavfi -i sine=d=4 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest clip.mp4
gen -f lavfi -i testsrc2=s=1280x720:d=2:r=25 -c:v libx264 -pix_fmt yuv420p silent.mov
gen -i clip.mp4 -c:v libvpx-vp9 -cpu-used 8 -b:v 1M web.webm
gen -f lavfi -i sine=d=40 -c:a pcm_s16le song.wav
gen -i song.wav -b:a 320k song2.mp3
echo '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 100"><rect width="200" height="100" rx="20" fill="#48f"/><circle cx="50" cy="50" r="30" fill="#fff"/></svg>' > logo.svg
{ echo "Hello – ünïcode"; for i in $(seq 1 120); do echo "Line $i of a long document."; done; } > notes.txt
echo '<h1>Title</h1><p>Some <b>bold</b> text.</p><table border=1><tr><td>a</td><td>b</td></tr></table>' > page.html
printf 'name,qty\napples,3\npears,4\n' > sheet.csv
"$D" --convert notes.txt docx . >/dev/null; "$D" --convert notes.txt pdf . >/dev/null

right() { # file, extension
  local kind; kind=$(file -b "$1")
  case "$2" in
    png) [[ $kind == PNG* ]];; jpg) [[ $kind == JPEG* ]];; webp) [[ $kind == *Web/P* ]];; pdf) [[ $kind == PDF* ]];;
    gif) [[ $kind == GIF* ]];; tiff) [[ $kind == TIFF* ]];; bmp) [[ $kind == "PC bitmap"* ]];; ico) [[ $kind == *icon* ]];;
    docx|xlsx|odt|ods) [[ $kind == *Microsoft* || $kind == *Zip* || $kind == *OpenDocument* ]];;
    mp4|mov|m4v|m4a|m4r|mkv|webm|avi|wmv|mpg|flv|mp3|wav|flac|ogg|opus|aiff) "$PROBE" -v error "$1" >/dev/null 2>&1;;
    *) [ -s "$1" ];;
  esac
}

check() { # one sample file, every format and tool on its wheel
  local f=$1 ids id spec out first bad=0 n=0
  ids=$("$D" --list "$f" | sed -n 2p); echo "== $f: $ids"
  for id in $ids; do
    spec=$id
    case "$id" in tool:trim) spec="$id?a=1&b=2";; tool:crop) spec="$id?w=800&h=600";; esac
    n=$((n+1))
    if out=$("$D" --convert "$f" "$spec" "$W/out" 2>&1); then
      first=$(echo "$out" | grep "^$W" | head -1)
      if right "$first" "${first##*.}"; then echo "  ok   $id -> $(basename "$first") ($(file -b "$first" | cut -c1-60))"
      else echo "  BAD  $id -> $out ($(file -b "$first"))"; bad=$((bad+1)); fi
    elif [[ $out == *"clear subject"* || $out == *"small as it gets"* || ( $out == *"no sound"* && $f == silent* ) ]]; then echo "  ok   $id said: $out"
    else echo "  FAIL $id: $out"; bad=$((bad+1)); fi
  done
  echo "$n $bad" > "$W/$f.count"
}
# Something with a clear subject, for Remove BG.
p=$(ls /Library/User\ Pictures/Animals/*.heic 2>/dev/null | head -1); echo "subject: $p"
[ -n "$p" ] && sips -s format jpeg "$p" --out subject.jpg >/dev/null && "$D" --convert subject.jpg removebg "$W/out"
samples="photo.jpg alpha.png logo.svg clip.mp4 silent.mov web.webm song.wav song2.mp3 notes.txt page.html notes.docx notes.pdf sheet.csv"
for f in $samples; do check "$f" > "$W/$f.log" 2>&1 & done
wait
for f in $samples; do cat "$W/$f.log"; done
read -r n bad <<< "$(cat "$W"/*.count | awk '{n+=$1; b+=$2} END {print n, b}')"
[ "$n" -gt 60 ] || { echo "only $n conversions ran"; bad=$((bad+1)); }

ls -A "$W/out" | grep '^\.draggy' && { echo "temp files left behind"; bad=$((bad+1)); }
cp photo.jpg "$W/same.jpg"; a=$("$D" --convert "$W/same.jpg" png); b=$("$D" --convert "$W/same.jpg" png)
[ "$a" != "$b" ] && [ -f "$a" ] && [ -f "$b" ] || { echo "FAIL: overwrote $a"; bad=$((bad+1)); }
echo "mixed kinds offer: $("$D" --list photo.jpg notes.txt | head -1)"
echo "$n conversions, $bad problems"; [ $bad = 0 ]
