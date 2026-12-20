#!/bin/bash
# Builds build/Draggy.app (Apple silicon + Intel) and build/Draggy-<version>-macos.dmg.
# Needs Xcode's command line tools.
#
# By default the app is unsigned as far as Apple is concerned, so macOS blocks its first launch. With a paid Apple
# developer account, set these and the DMG opens without a warning:
#   SIGN_IDENTITY       "Developer ID Application: Name (TEAMID)", present in the keychain
#   APPLE_ID, APPLE_TEAM_ID, APPLE_APP_PASSWORD   for notarization
set -euo pipefail
cd "$(dirname "$0")"
WEBP=1.5.0
VERSION=$(/usr/libexec/PlistBuddy -c 'Print CFBundleShortVersionString' Info.plist)
APP=build/Draggy.app
mkdir -p build

# Google's WebP encoder, compiled straight into the app for both chips.
if [ ! -f build/libwebp.a ]; then
  rm -rf build/libwebp build/obj && mkdir build/obj
  git -c advice.detachedHead=false clone -q --depth 1 -b "v$WEBP" https://github.com/webmproject/libwebp build/libwebp
  (cd build/obj && ls ../libwebp/{src/{dec,dsp,enc,utils},sharpyuv}/*.c |
    xargs -P 4 -n 12 clang -c -O2 -w -arch arm64 -arch x86_64 -mmacosx-version-min=13.0 -I../libwebp)
  libtool -static -no_warning_for_no_symbols -o build/libwebp.a build/obj/*.o
fi

swift icon.swift build/Draggy.iconset & icon=$!
pids=("$icon")
for arch in arm64 x86_64; do
  swiftc -O -swift-version 5 -suppress-warnings -target "$arch-apple-macos13.0" -import-objc-header Sources/Bridge.h -Ibuild/libwebp/src \
    Sources/*.swift build/libwebp.a -o "build/Draggy-$arch" & pids+=($!)
done
for p in "${pids[@]}"; do wait "$p"; done

rm -rf "$APP" && mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
lipo -create build/Draggy-arm64 build/Draggy-x86_64 -output "$APP/Contents/MacOS/Draggy"
cp Info.plist "$APP/Contents/"
cp build/libwebp/COPYING "$APP/Contents/Resources/libwebp-license.txt"
iconutil -c icns build/Draggy.iconset -o "$APP/Contents/Resources/Draggy.icns"
if [ -n "${SIGN_IDENTITY:-}" ]; then
  codesign --force --options runtime --timestamp --sign "$SIGN_IDENTITY" "$APP"
else
  codesign --force --sign - "$APP"
fi
codesign --verify --strict "$APP"

rm -rf build/dmg && mkdir build/dmg
cp -R "$APP" build/dmg/
ln -s /Applications build/dmg/Applications
hdiutil create -quiet -ov -volname Draggy -srcfolder build/dmg -format UDZO "build/Draggy-$VERSION-macos.dmg"
if [ -n "${SIGN_IDENTITY:-}" ]; then
  DMG="build/Draggy-$VERSION-macos.dmg"
  codesign --timestamp --sign "$SIGN_IDENTITY" "$DMG"
  xcrun notarytool submit "$DMG" --apple-id "$APPLE_ID" --team-id "$APPLE_TEAM_ID" --password "$APPLE_APP_PASSWORD" --wait
  xcrun stapler staple "$DMG"
  spctl --assess --type open --context context:primary-signature -v "$DMG"
fi
ls -lh "build/Draggy-$VERSION-macos.dmg"
