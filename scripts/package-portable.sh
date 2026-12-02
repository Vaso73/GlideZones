#!/usr/bin/env bash
# SPDX-License-Identifier: GPL-3.0-or-later
set -euo pipefail

if [[ $# != 2 || ! ${1:-} =~ ^[0-9]{1,5}(\.[0-9]{1,5}){3}$ ]]; then
    printf 'Usage: bash scripts/package-portable.sh <major.minor.year.date> <output-directory>\n' >&2
    exit 2
fi

version=$1
repo=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)
commit=$(git -C "$repo" rev-parse --verify HEAD)
mkdir -p -- "$2"
output=$(cd -- "$2" && pwd)
scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT

project="GlideZones-$version"
binary_zip=GlideZones-Portable.zip
source_zip="$project-source.zip"
for asset in "$binary_zip" "$source_zip" SHA256SUMS.txt; do
    if [[ -e "$output/$asset" || -L "$output/$asset" ]]; then
        printf 'Output already contains %s. Choose a new output directory.\n' "$asset" >&2
        exit 1
    fi
done

git -C "$repo" archive --format=zip --prefix="$project/" -o "$scratch/$source_zip" "$commit"
unzip -tq "$scratch/$source_zip"
unzip -q "$scratch/$source_zip" -d "$scratch"
bash "$scratch/$project/scripts/build-portable.sh" "$version" "$scratch" release

cd -- "$scratch"
zip -q -j -X "$binary_zip" GlideZones-Portable.exe
unzip -p "$binary_zip" GlideZones-Portable.exe | cmp - GlideZones-Portable.exe
sha256sum -- "$binary_zip" "$source_zip" > SHA256SUMS.txt
cp -- "$binary_zip" "$source_zip" SHA256SUMS.txt "$output/"
printf 'Packaged commit %s\n' "$commit"
