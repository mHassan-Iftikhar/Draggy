#!/bin/bash
# Builds build/Draggy.app (Apple silicon + Intel) and build/Draggy-<version>-macos.dmg.
# Needs Xcode's command line tools and cmake.
set -euo pipefail
cd "$(dirname "$0")"
WEBP=1.5.0
VERSION=$(/usr/libexec/PlistBuddy -c 'Print CFBundleShortVersionString' Info.plist)
APP=build/Draggy.app
mkdir -p build

if [ ! -f build/webp/lib/libwebp.a ]; then
  rm -rf build/libwebp
  git -c advice.detachedHead=false clone -q --depth 1 -b "v$WEBP" https://github.com/webmproject/libwebp build/libwebp
  cmake -S build/libwebp -B build/libwebp/out -DCMAKE_BUILD_TYPE=Release -DCMAKE_OSX_ARCHITECTURES='arm64;x86_64' -DCMAKE_OSX_DEPLOYMENT_TARGET=13.0 \
    -DBUILD_SHARED_LIBS=OFF -DCMAKE_INSTALL_PREFIX="$PWD/build/webp" \
    -DWEBP_BUILD_{ANIM_UTILS,CWEBP,DWEBP,GIF2WEBP,IMG2WEBP,VWEBP,WEBPINFO,WEBPMUX,EXTRAS}=OFF >/dev/null
  cmake --build build/libwebp/out -j 4 --target install >/dev/null
fi

for arch in arm64 x86_64; do
  swiftc -O -swift-version 5 -suppress-warnings -target "$arch-apple-macos13.0" -import-objc-header Sources/Bridge.h -Ibuild/webp/include \
    Sources/*.swift build/webp/lib/libwebp.a build/webp/lib/libsharpyuv.a -o "build/Draggy-$arch"
done

rm -rf "$APP" && mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
lipo -create build/Draggy-arm64 build/Draggy-x86_64 -output "$APP/Contents/MacOS/Draggy"
cp Info.plist "$APP/Contents/"
cp build/libwebp/COPYING "$APP/Contents/Resources/libwebp-license.txt"
swift icon.swift build/Draggy.iconset
iconutil -c icns build/Draggy.iconset -o "$APP/Contents/Resources/Draggy.icns"
codesign --force --sign - "$APP"
codesign --verify --strict "$APP"

rm -rf build/dmg && mkdir build/dmg
cp -R "$APP" build/dmg/
ln -s /Applications build/dmg/Applications
hdiutil create -quiet -ov -volname Draggy -srcfolder build/dmg -format UDZO "build/Draggy-$VERSION-macos.dmg"
ls -lh "build/Draggy-$VERSION-macos.dmg"
