#!/bin/sh
# Takes the files of the original project that this folder does not keep ( Linux, macOS ). Nothing else: the protocol
# code ( get-sdk.sh ) is a separate step that you run yourself.
#   sh setup.sh                  downloads the original named in base/archive.txt
#   sh setup.sh archive.tar.gz   uses an archive that you downloaded
set -eu
archive=
if [ $# -gt 0 ]; then archive=$(cd "$(dirname "$1")" && pwd)/$(basename "$1"); fi
cd "$(dirname "$0")"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
if [ -z "$archive" ]; then
    url=$(grep -v '^#' base/archive.txt | tr -d '\r' | head -n 1)
    archive=$work/base.tar.gz
    echo "Download $url"
    curl -fL --retry 3 -o "$archive" "$url"
fi
mkdir "$work/src"
tar -xzf "$archive" -C "$work/src" --strip-components=1
grep -v '^#' base/files.txt | tr -d '\r' | while IFS='|' read -r to from; do
    if [ -z "$to" ] || [ -e "$to" ]; then continue; fi
    case $to in */*) dir=${to%/*}; [ -d "$dir" ] || mkdir -p "$dir" ;; esac
    cp "$work/src/${from:-$to}" "$to"
done
