#!/usr/bin/env bash
# Writes the CKAN metadata of one dev build: a <identifier>-<version>.ckan file for each package of a packages file, made of that
# file's "common" fields, the package's own, and the build's version and download.
# Usage: make-ckan.sh <packages file> <version-build> <zip url> <zip size> <zip sha256> <output folder>
# The packages files are in .github/ckan: packages.json for the build being made, and packages-older-builds.json for the dev builds
# published before each kept its own metadata, which must stay as it is.
set -euo pipefail

PACKAGES="$1" VERSION="$2" URL="$3" SIZE="$4" SHA256="$5" OUT="$6"

mkdir -p "$OUT"
for id in $(jq -r '.packages[].identifier' "$PACKAGES"); do
  jq --arg id "$id" --arg version "$VERSION" --arg download "$URL" --argjson size "$SIZE" --arg sha256 "${SHA256^^}" \
    '.common + (.packages[] | select(.identifier == $id)) + {
      version: $version,
      download: $download,
      download_size: $size,
      download_hash: {sha256: $sha256}
    }' "$PACKAGES" > "$OUT/$id-$VERSION.ckan"
done
