#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
[[ "$(uname -s)" == Darwin ]] || { echo 'Requires macOS and Xcode command line tools.' >&2; exit 1; }
mkdir -p dist artifacts
stage="$(mktemp -d "$PWD/artifacts/mac.XXXXXXXX")"
name=Luobi-v1.1-macos-universal
app="$stage/Luobi.app"
res="$app/Contents/Resources"
bin="$app/Contents/MacOS/Luobi"
mkdir -p "$res" "$(dirname "$bin")"
cp mac/Info.plist "$app/Contents/"
plutil -lint "$app/Contents/Info.plist"
gzip -dc src/Luobi/Lexicon/pinyin.gz > "$res/pinyin"
cp docs/licenses/PinyinIME-NOTICE.txt "$res/"
cp mac/README.md "$res/"
cp assets/Mark.png "$res/"
icons="$stage/Luobi.iconset"
mkdir -p "$icons"
for n in 16 32 128 256 512; do
    sips -z "$n" "$n" assets/Luobi.png --out "$icons/icon_${n}x${n}.png" >/dev/null
    sips -z "$((2*n))" "$((2*n))" assets/Luobi.png --out "$icons/icon_${n}x${n}@2x.png" >/dev/null
done
iconutil -c icns "$icons" -o "$res/Luobi.icns"
for arch in arm64 x86_64; do
    xcrun swiftc -swift-version 5 -parse-as-library -O -whole-module-optimization \
        -target "$arch-apple-macosx13.0" mac/*.swift -o "$stage/$arch"
done
lipo -create "$stage/arm64" "$stage/x86_64" -output "$bin"
lipo "$bin" -verify_arch arm64 x86_64
codesign --force --sign - "$app"
codesign --verify --strict --verbose "$app"
ditto -c -k --sequesterRsrc --keepParent "$app" "$stage/$name.zip"
ditto -x -k "$stage/$name.zip" "$stage/check"
codesign --verify --strict "$stage/check/Luobi.app"
"$stage/check/Luobi.app/Contents/MacOS/Luobi" --self-test --snapshots "$PWD/artifacts/mac-views"
if [[ -e "dist/$name.zip" ]]; then mv "dist/$name.zip" "$stage/previous.zip"; fi
mv "$stage/$name.zip" dist/
(cd dist && shasum -a 256 "$name.zip" | tee "$name.sha256")
