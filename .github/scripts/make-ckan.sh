#!/usr/bin/env bash
# Writes the CKAN metadata of one dev build: a <identifier>-<version>.ckan file for each package of .github/ckan/packages.json,
# made of that file's "common" fields, the package's own, and the build's version and download.
# Usage: make-ckan.sh <version-build> <zip url> <zip size> <zip sha256> <output folder>
set -euo pipefail

VERSION="$1" URL="$2" SIZE="$3" SHA256="$4" OUT="$5"
packages="$(dirname "$0")/../ckan/packages.json"

mkdir -p "$OUT"
for id in $(jq -r '.packages[].identifier' "$packages"); do
  jq --arg id "$id" --arg version "$VERSION" --arg download "$URL" --argjson size "$SIZE" --arg sha256 "${SHA256^^}" \
    '.common + (.packages[] | select(.identifier == $id)) + {
      version: $version,
      download: $download,
      download_size: $size,
      download_hash: {sha256: $sha256}
    }' "$packages" > "$OUT/$id-$VERSION.ckan"
done
