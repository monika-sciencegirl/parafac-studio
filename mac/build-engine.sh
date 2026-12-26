#!/bin/sh
# Builds the C# engine and puts it inside the Mac app. Xcode runs this as a build phase.
set -eu
cd "$(dirname "$0")/.."

for d in "${DOTNET:-}" "$(command -v dotnet || true)" /opt/homebrew/opt/dotnet@10/bin/dotnet /usr/local/share/dotnet/dotnet /opt/homebrew/bin/dotnet; do
    if [ -n "$d" ] && [ -x "$d" ] && "$d" --list-sdks | grep -q '^10\.'; then dotnet=$d; break; fi
done
if [ -z "${dotnet:-}" ]; then echo "error: The .NET 10 SDK was not found. Install it with: brew install dotnet@10"; exit 1; fi
case "$dotnet" in /opt/homebrew/opt/*) export DOTNET_ROOT=/opt/homebrew/opt/dotnet@10/libexec ;; esac
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

# Xcode sets variables such as TARGETNAME and CONFIGURATION, which MSBuild would take for its own settings. So only a few are passed on.
made="$DERIVED_FILE_DIR/engine"; helpers="$TARGET_BUILD_DIR/$CONTENTS_FOLDER_PATH/Helpers"
# Homebrew's own .NET runtime needs Homebrew libraries, which other people do not have. With this folder, the runtime of Microsoft is taken from nuget.org instead.
env -i HOME="$HOME" PATH="$PATH" ${DOTNET_ROOT:+DOTNET_ROOT="$DOTNET_ROOT"} DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 \
    "$dotnet" publish src/ParafacStudio.Bridge -c Release -r osx-arm64 --self-contained true -p:PublishSingleFile=true -p:DebugType=none -p:NetCoreTargetingPackRoot="$made/no-local-packs" -p:AllowMissingPrunePackageData=true -o "$made"
if otool -L "$made/parafac-bridge" | tail -n +2 | grep -vE '^[[:space:]]+(/usr/lib/|/System/)'; then echo "error: The engine needs the libraries above, which other Macs do not have."; exit 1; fi
mkdir -p "$helpers"
cp -f "$made/parafac-bridge" "$helpers/parafac-bridge"
# A program inside the app needs its own signature before Xcode signs the app around it. .NET compiles while it runs, which the strict rules for notarized apps allow only with the entitlement.
identity=${EXPANDED_CODE_SIGN_IDENTITY:--}; RUNTIME=; [ "$identity" != - ] && [ "${ENABLE_HARDENED_RUNTIME:-NO}" = YES ] && RUNTIME=1
codesign --force ${RUNTIME:+--options runtime --timestamp} --entitlements mac/engine.entitlements --sign "$identity" "$helpers/parafac-bridge"
