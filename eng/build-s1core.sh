#!/usr/bin/env bash
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
reference_root="${RUNNER_TEMP:-${TMPDIR:-/tmp}}/s1core-melonloader-references"
archive="$reference_root/MelonLoader.x64.zip"
mkdir -p "$reference_root"

curl --fail --location --retry 3 --output "$archive" \
  https://github.com/LavaGang/MelonLoader/releases/download/v0.7.3/MelonLoader.x64.zip
echo "5b2b2f3d1cd42b59ec886c5bdc2663edae87a0097a4f4a8f58c0965a99dda416  $archive" \
  | sha256sum --check
unzip -q -o "$archive" 'MelonLoader/net6/*' -d "$reference_root"

dotnet build "$repo_root/CompatibilityHelper/CompatibilityHelper.csproj" \
  --configuration Release \
  -p:MelonLoaderDir="$reference_root/MelonLoader" \
  "$@"
