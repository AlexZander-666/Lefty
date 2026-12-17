#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
[[ "$(uname -s)" == Darwin ]] || { echo 'Requires macOS and Xcode command line tools.' >&2; exit 1; }
mkdir -p dist artifacts
stage="$(mktemp -d "$PWD/artifacts/mac.XXXXXXXX")"
name=Lefty-v1.3.7-macos-universal
app="$stage/Lefty.app"
res="$app/Contents/Resources"
bin="$app/Contents/MacOS/Lefty"
mkdir -p "$res" "$(dirname "$bin")"
cp mac/Info.plist "$app/Contents/"
cp -R mac/en.lproj mac/zh-Hans.lproj "$res/"
plutil -lint "$res/"*.lproj/InfoPlist.strings
plutil -lint "$app/Contents/Info.plist"
cp mac/README.md "$res/"
cp assets/Mark.png "$res/"
cp assets/Lefty-pet-mac.bin "$res/Lefty-pet.bin"
tips=assets/Tips
if [[ ! -f "$tips/Alipay.jpg" ]]; then tips=src/Luobi/Tips; fi
cp "$tips/Alipay.jpg" "$tips/WeChat.png" "$res/"
cp assets/voice.json "$res/"
cp docs/licenses/Voice.md "$res/"
icons="$stage/Lefty.iconset"
mkdir -p "$icons"
# scripts/icons.ps1 exports the same transparent sprite at 256 and 1024 px.
# Use the bundled mark for small icons, and never enlarge it for Retina.
render_lefty_icon() {
    local size="$1" target="$2" source="$res/Mark.png"
    if ((size > 256)); then source=assets/Lefty.png; fi
    if ((size == 256 || size == 1024)); then
        cp "$source" "$target"
    else
        sips -z "$size" "$size" "$source" --out "$target" >/dev/null
    fi
}
for n in 16 32 128 256 512; do
    render_lefty_icon "$n" "$icons/icon_${n}x${n}.png"
    render_lefty_icon "$((2*n))" "$icons/icon_${n}x${n}@2x.png"
done
iconutil -c icns "$icons" -o "$res/Lefty.icns"
for arch in arm64 x86_64; do
    xcrun swiftc -swift-version 5 -parse-as-library -O -whole-module-optimization \
        -target "$arch-apple-macosx13.0" mac/*.swift -o "$stage/$arch"
done
lipo -create "$stage/arm64" "$stage/x86_64" -output "$bin"
lipo "$bin" -verify_arch arm64 x86_64
codesign --force --sign - "$app"
codesign --verify --strict --verbose "$app"
"$bin" --self-test
ditto -c -k --sequesterRsrc --keepParent "$app" "$stage/$name.zip"
ditto -x -k "$stage/$name.zip" "$stage/check"
cmp assets/Lefty-pet-mac.bin "$stage/check/Lefty.app/Contents/Resources/Lefty-pet.bin"
codesign --verify --strict "$stage/check/Lefty.app"
"$stage/check/Lefty.app/Contents/MacOS/Lefty" --self-test --snapshots "$PWD/artifacts/mac-views"
if [[ -e "dist/$name.zip" ]]; then mv "dist/$name.zip" "$stage/previous.zip"; fi
mv "$stage/$name.zip" dist/
(cd dist && shasum -a 256 "$name.zip" | tee "$name.sha256")
