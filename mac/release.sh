#!/bin/sh
# Makes "PARAFAC Studio <version>.dmg" for other people: builds, signs with a Developer ID, notarizes with Apple, and packs.
#   mac/release.sh          the real thing; needs a Developer ID Application certificate and the stored login "parafac" (see README.md)
#   mac/release.sh --try    signs with any certificate and stops before Apple is asked. For testing only.
set -eu
cd "$(dirname "$0")/.."
profile=${NOTARY_PROFILE:-parafac}; kind="Developer ID Application"; [ "${1:-}" = --try ] && kind="Apple Development"
identity=$(security find-identity -v -p codesigning | grep "\"$kind" | head -1 | awk '{print $2}')
if [ -z "$identity" ]; then echo "error: No \"$kind\" certificate was found. See mac/README.md."; exit 1; fi
if [ "${1:-}" != --try ] && ! xcrun notarytool history --keychain-profile "$profile" >/dev/null 2>&1; then echo "error: The login \"$profile\" for Apple's notary service does not work. See mac/README.md."; exit 1; fi

out=dist/release; app="$out/PARAFAC Studio.app"; rm -rf "$out"; mkdir -p "$out"
xcodebuild -quiet -project mac/ParafacStudio.xcodeproj -scheme ParafacStudio -configuration Release -derivedDataPath dist/mac build
ditto "dist/mac/Build/Products/Release/PARAFAC Studio.app" "$app"

# From the inside out. .NET compiles while it runs, so the engine, and only the engine, may do that.
codesign --force --timestamp --options runtime --entitlements mac/engine.entitlements --sign "$identity" "$app/Contents/Helpers/parafac-bridge"
codesign --force --timestamp --options runtime --sign "$identity" "$app"
codesign --verify --deep --strict "$app"
version=$(/usr/libexec/PlistBuddy -c "Print CFBundleShortVersionString" "$app/Contents/Info.plist")

notarize() { # Fails when Apple does not accept the file, and shows why.
    xcrun notarytool submit "$1" --keychain-profile "$profile" --wait --output-format json > "$out/notary.json" || true
    id=$(plutil -extract id raw "$out/notary.json" || true); state=$(plutil -extract status raw "$out/notary.json" || true); echo "Notary: ${state:-no answer}"
    if [ "$state" != Accepted ]; then [ -n "$id" ] && xcrun notarytool log "$id" --keychain-profile "$profile"; exit 1; fi
}
if [ "${1:-}" != --try ]; then ditto -c -k --keepParent "$app" "$out/app.zip"; notarize "$out/app.zip"; rm "$out/app.zip"; xcrun stapler staple "$app"; fi

dmg="$out/PARAFAC Studio $version.dmg"; box=$(mktemp -d); ditto "$app" "$box/PARAFAC Studio.app"; ln -s /Applications "$box/Applications"; cp TERMS.txt "$box/Terms.txt"
hdiutil create -quiet -volname "PARAFAC Studio" -srcfolder "$box" -fs HFS+ -format UDZO "$dmg"; rm -rf "$box"
codesign --force --timestamp --sign "$identity" "$dmg"
if [ "${1:-}" != --try ]; then notarize "$dmg"; rm "$out/notary.json"; xcrun stapler staple "$dmg"; spctl --assess --type open --context context:primary-signature -v "$dmg"; spctl --assess --type execute -v "$app"; fi
echo "Ready: $dmg"
