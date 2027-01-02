#!/usr/bin/env bash
# Builds the web page of the viewer and the program ( gateway, recorder, access for an AI ) and packs them:
#   bash .github/release/apps.sh <output folder>
# The generated code of the protocol has to be in common/ already ( generate.sh ); node, npm, the .NET SDK 10, python3,
# zip and unzip on the PATH. Used by .github/workflows/release.yml; runs the same on a Linux computer.
set -euo pipefail

root=$(cd "$(dirname "$0")/../.." && pwd)
mkdir -p "$1"
out=$(cd "$1" && pwd)
version=${VERSION:-dev}
version=${version//\//-}                                     # "Run workflow" on a branch such as a/b
code="$root/common/protocol/AdHocScope/InCS/Viewer"
[ -d "$code" ] && [ -d "$root/common/typescript/protocol/Viewer" ] || { echo "no generated code in $root/common" >&2; exit 1; }
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
repository=${GITHUB_REPOSITORY:-AdHoc-Protocol/AdHocScope}

# ------------------------------------------------------------------------------------------------ the page
(cd "$root/viewer" && npm ci && node build.mjs && node --test test/*.test.mjs)
page="$root/viewer/dist/AdHocScope.html"

# the licenses of what the page carries inside it: the libraries, the letters, the runtime of the protocol
page_licenses() {
    mkdir -p "$1"
    local part
    for part in "$root"/viewer/vendor/*/; do cp "$part/LICENSE" "$1/$(basename "$part")-LICENSE"; done
    cp "$root/common/typescript/protocol/Viewer/LICENSE-GRANT.md" "$1/AdHoc-TypeScript-LICENSE-GRANT.md"
}

# read_me <file> <what it is>, then the lines of the standard input
read_me() {
    { echo "$2, from $repository $version ( ${GITHUB_SHA:-local build} )."
      echo
      cat
      echo
      echo "Instructions: https://github.com/$repository/blob/${GITHUB_SHA:-main}/README.md#download-and-run"
      echo "The licenses of the parts are in the folder \"licenses\"."; } > "$1"
}

viewer="$work/AdHocScope-viewer"
mkdir -p "$viewer"
cp "$page" "$viewer/"
page_licenses "$viewer/licenses"
read_me "$viewer/READ-ME.txt" "The viewer of AdHocScope" <<'TEXT'
Open AdHocScope.html in Chrome or Edge and press the button of your connection. It is one file and needs no server.
The OWON VDS3102 stores this same file and serves it itself.
TEXT
(cd "$work" && zip -qr "$out/AdHocScope-viewer-$version.zip" AdHocScope-viewer)

# ------------------------------------------------------------------------------------------------ the program
# The gateway reads the packs that pass it through a tap that the runtime of the generator does not have yet.
python3 "$root/.github/release/wiretap.py" "$code/lib/AdHoc.cs"

dotnet_root=$(dirname "$(readlink -f "$(command -v dotnet)")")
for rid in win-x64 linux-x64 linux-arm64 osx-arm64; do
    name="AdHocScope-$rid"
    d="$work/$name"
    dotnet publish "$root/common/tool/AdHocScope.csproj" -c Release -r "$rid" --self-contained \
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o "$d"
    cp "$page" "$d/"
    page_licenses "$d/licenses"
    find "$code" -maxdepth 1 \( -name 'LICENSE*' -o -name NOTICE \) -exec sh -c 'for f; do cp "$f" "$0/AdHoc-CSharp-$(basename "$f")"; done' "$d/licenses" {} +
    for f in LICENSE NOTICE; do
        unzip -p "$root"/common/csharp/obj/adhoc-crypto/*.nupkg "$f" > "$d/licenses/AdHoc.Crypto-$f"
    done
    for f in LICENSE.txt ThirdPartyNotices.txt; do
        [ -f "$dotnet_root/$f" ] && cp "$dotnet_root/$f" "$d/licenses/dotnet-$f"
    done
    case $rid in
    win-*)
        read_me "$d/READ-ME.txt" "The program of AdHocScope for Windows ( x64 )" <<'TEXT'
Unpack this folder first, then double-click adhocscope.exe. The file is not signed: if Windows says it protected your
PC, press More info, then Run anyway. The gateway starts, lists what is connected and prints the address of the viewer;
press V to open it. In a terminal, "adhocscope h" lists what else the program does.
TEXT
        (cd "$work" && zip -qr "$out/$name-$version.zip" "$name") ;;
    *)
        chmod +x "$d/adhocscope"
        read_me "$d/READ-ME.txt" "The program of AdHocScope for $rid" <<'TEXT'
In a terminal, in this folder: ./adhocscope gw page=AdHocScope.html
The gateway starts, serves the viewer and prints its address; open that address in a browser. "./adhocscope h" lists
what else the program does. macOS holds back a downloaded program until you run: xattr -d com.apple.quarantine adhocscope
TEXT
        tar -C "$work" -czf "$out/$name-$version.tar.gz" "$name" ;;
    esac
done

# the program built for this computer has to start
case $(uname -m) in x86_64) here=linux-x64 ;; aarch64) here=linux-arm64 ;; *) here= ;; esac
if [ "$(uname -s)" = Linux ] && [ -n "$here" ]; then "$work/AdHocScope-$here/adhocscope" h > /dev/null; fi
ls -l "$out"
