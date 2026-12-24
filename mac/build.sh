#!/bin/sh
# Run from the project root. Pass --test only for the isolated test application.
set -eu
cd "$(dirname "$0")/.."
mode=app
flags=''
id=local.hachipet.community
if [ "${1:-}" = --test ]; then
    shift
    mode=test
    flags='-D SELFTEST mac/selftest.swift mac/selftest_shell.swift'
    id="$id.test"
fi
if [ "$#" -ne 0 ]; then
    echo 'Usage: sh mac/build.sh [--test]' >&2
    exit 2
fi
id="$id.skins"
out="build/$mode"
mkdir -p "$out"
app="$out/哈基米桌宠.app"
if [ -e "$app" ] || [ -L "$app" ]; then
    echo "Output already exists. Move the previous app before rebuilding: $app" >&2
    exit 1
fi
contents="$app/Contents"
mkdir -p "$contents/MacOS"
python3 tools/stage.py "$contents/Resources/web"
swiftc -j 1 -O -target "$(uname -m)-apple-macosx13.0" -module-cache-path build/modules \
    -file-prefix-map "$PWD"=. -o "$contents/MacOS/HachiPet" \
    mac/main.swift mac/agents.swift mac/menu.swift mac/presence.swift mac/screens.swift $flags
cat > "$contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>CFBundleExecutable</key><string>HachiPet</string>
<key>CFBundleIdentifier</key><string>$id</string>
<key>CFBundleName</key><string>哈基米桌宠</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>0.3.0</string>
<key>CFBundleVersion</key><string>1</string>
<key>LSMinimumSystemVersion</key><string>13.0</string>
<key>LSUIElement</key><true/>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
codesign --force --sign - "$app"
codesign --verify --strict "$app"
echo "$app"
