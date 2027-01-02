#!/usr/bin/env bash
# The code of the protocols for the builds of the release, from the AdHoc generator ( .github/workflows/release.yml ).
#   ADHOC_UUID=<your personal volatile UUID> bash .github/release/generate.sh <output folder>
# The output folder gets the generated folders at the places of the repository. Each description is generated alone in an
# empty folder, so no deployment runs and nothing in the repository is written.
set -euo pipefail

: "${ADHOC_UUID:?set the repository secret ADHOC_UUID, see .github/release/README.md}"
root=$(cd "$(dirname "$0")/../.." && pwd)
mkdir -p "$1"
out=$(cd "$1" && pwd)
toml="$HOME/.local/share/adhoc-agent/AdHocAgent.toml"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# the agent's messages, without anything that looks like a key
hide() { sed -E 's/[0-9a-fA-F]{8}-([0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}/<uuid>/g'; }
key() { sed -nE 's/^[[:space:]]*PersonalVolatileUUID[[:space:]]*=[[:space:]]*"?([0-9a-fA-F-]{36}).*/\1/p' "$toml" 2>/dev/null | head -1; }

AdHocAgent "$ADHOC_UUID" < /dev/null 2>&1 | hide

# generate <description, from the root of the repository>
generate() {
    local name folder
    name=$(basename "$1" .cs)
    folder=$(dirname "$1")
    mkdir -p "$work/$name" "$out/$folder"
    cp "$root/$1" "$work/$name/"
    (cd "$work/$name" && timeout 900 AdHocAgent "$name.cs" < /dev/null 2>&1) | hide
    [ -d "$work/$name/$name" ] || { echo "the generator gave no code for $1" >&2; exit 1; }
    cp -r "$work/$name/$name" "$out/$folder/"
}

generate common/protocol/AdHocScope.cs
generate STM32G474/tester/protocol/G474Tester.cs
# the viewer takes its TypeScript from common/typescript: the place a deployment by AdHocScope.md would give it
mkdir -p "$out/common/typescript/protocol"
cp -r "$out/common/protocol/AdHocScope/InTS/Viewer" "$out/common/typescript/protocol/Viewer"

# The server may replace the UUID during a generation; the agent then stores the new one. The next run needs it.
now=$(key)
if [ -n "$now" ] && [ "$now" != "$ADHOC_UUID" ]; then
    echo "::add-mask::$now"
    if [ -n "${GH_TOKEN:-}" ]; then
        printf '%s' "$now" | gh secret set ADHOC_UUID && echo "::notice::the generator replaced the UUID; the secret ADHOC_UUID is updated"
    else
        echo "::warning::the generator replaced your volatile UUID. Put the new one into the secret ADHOC_UUID before the next run"
    fi
fi
