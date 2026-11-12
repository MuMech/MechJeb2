#!/usr/bin/env bash
# Sets a release's version in MechJeb2/Properties/AssemblyInfo.cs, per the comments above the attributes there:
# AssemblyFileVersion and KSPAssembly every release. AssemblyVersion is never touched: mods that link against MechJeb2
# bind to it, so changing it breaks every one of them.
# Usage: stamp-release-version.sh <major.minor.patch.build>
# build.yml stamps the DLLs it builds with it, and create-release.yml commits the same change, so the release and its tag agree.
set -euo pipefail

VERSION="$1"
file=MechJeb2/Properties/AssemblyInfo.cs
IFS=. read -r V1 V2 V3 V4 <<< "$VERSION"

sed -i -E "s/(AssemblyFileVersion\(\")[^\"]*(\"\))/\1${VERSION}\2/" "$file"
sed -i -E "s/(KSPAssembly\(\"MechJeb2\", )[0-9]+, [0-9]+, [0-9]+(\))/\1${V1}, ${V2}, ${V3}\2/" "$file"
grep -qF "AssemblyFileVersion(\"$VERSION\")" "$file"
grep -qF "KSPAssembly(\"MechJeb2\", $V1, $V2, $V3)" "$file"
