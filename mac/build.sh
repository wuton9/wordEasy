#!/bin/bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")" && pwd)"
cd "$ROOT"
mkdir -p build dist

python3 scripts/gen_locales.py >/dev/null
python3 scripts/make_icon.py >/dev/null

APP="$ROOT/dist/沃得易.app"
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"

SOURCES=(Sources/*.swift)
echo "== compiling arm64 =="
swiftc -O -swift-version 5 -target arm64-apple-macosx13.0 \
  -framework Cocoa -framework AVFoundation -framework ServiceManagement \
  "${SOURCES[@]}" -o build/WordEasy-arm64

BINARY="build/WordEasy-arm64"
if swiftc -O -swift-version 5 -target x86_64-apple-macosx13.0 \
  -framework Cocoa -framework AVFoundation -framework ServiceManagement \
  "${SOURCES[@]}" -o build/WordEasy-x86_64 2>build/x86.log; then
  echo "== universal binary =="
  lipo -create build/WordEasy-arm64 build/WordEasy-x86_64 -output build/WordEasy-universal
  BINARY="build/WordEasy-universal"
else
  echo "== x86_64 build skipped (see build/x86.log) =="
fi

cp "$BINARY" "$APP/Contents/MacOS/WordEasy"
cp Info.plist "$APP/Contents/Info.plist"
cp Resources/languages.tsv "$APP/Contents/Resources/"
cp -R Resources/locales "$APP/Contents/Resources/locales"
cp build/AppIcon.icns "$APP/Contents/Resources/AppIcon.icns"

xattr -cr "$APP"
codesign --force --deep --sign - --identifier com.wodeyi.easyword "$APP"
echo "== built $APP =="
ls -la "$APP/Contents/MacOS"
