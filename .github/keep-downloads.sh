#!/bin/bash
# The websites and the README link to releases/latest/download/<file>. GitHub looks for the file only in the latest release,
# so a release with just the Windows or just the Mac app would break the other link. This copies the newest file into it.
set -euo pipefail
repo=${GITHUB_REPOSITORY:-monika-sciencegirl/parafac-studio}
latest=$(gh api "repos/$repo/releases/latest" -q .tag_name); echo "Latest release: $latest"
for file in PARAFAC_Studio_Setup.exe PARAFAC_Studio_Mac.dmg; do
    # tag and checksum of the newest published release that has this file, and the checksum in the latest release
    newest=$(gh api "repos/$repo/releases?per_page=100" | jq -r --arg f "$file" '[.[] | select(.draft or .prerelease | not) | {t: .tag_name, p: .published_at, d: (.assets[] | select(.name == $f and .state == "uploaded") | .digest)}] | sort_by(.p) | last // empty | "\(.t) \(.d)"')
    have=$(gh api "repos/$repo/releases/latest" | jq -r --arg f "$file" '.assets[] | select(.name == $f) | .digest')
    if [ -z "$newest" ]; then echo "error: No release has $file."; exit 1; fi
    if [ "${newest#* }" = "$have" ]; then echo "$file: up to date"; continue; fi
    echo "$file: copying from ${newest% *}"; dir=$(mktemp -d)
    gh release download "${newest% *}" -R "$repo" -p "$file" -D "$dir"
    sum=$( (sha256sum "$dir/$file" 2>/dev/null || shasum -a 256 "$dir/$file") | cut -d' ' -f1)
    if [ "sha256:$sum" != "${newest#* }" ]; then echo "error: The copy of $file is damaged."; exit 1; fi
    gh release upload "$latest" "$dir/$file" -R "$repo" --clobber; rm -r "$dir"
done
