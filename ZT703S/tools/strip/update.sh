#!/usr/bin/env bash
# The next OpenOSC merged into the firmware of this folder. Upstream is cut the same way on both sides of the merge, so the
# merge sees only what upstream changed and what AdHoc changes. firmware/ is not touched: the result is in <work>/OpenOSC.
#   tools/strip/update.sh <work folder> <new commit or tag> [<commit the firmware is based on>]
# The last one is read from upstream.txt beside this script. Needs git and Python; UPSTREAM_URL names another clone.
set -e
here=$(cd "$(dirname "$0")" && { pwd -W 2>/dev/null || pwd; })
fw=$(cd "$here/../../firmware" && { pwd -W 2>/dev/null || pwd; })
work=$1 new=$2 old=${3:-$(tr -d '\r\n ' < "$here/upstream.txt")}
[ -n "$work" ] && [ -n "$new" ] || { sed -n 2,6p "$0"; exit 1; }
[ ! -e "$work/OpenOSC" ] || { echo "$work/OpenOSC exists: name an empty work folder"; exit 1; }
PYTHON=${PYTHON:-python}
mkdir -p "$work"
git clone -q -n "${UPSTREAM_URL:-https://github.com/bve/OpenOSC}" "$work/OpenOSC"
cd "$work/OpenOSC"
git config core.autocrlf false
echo '* -text' > .git/info/attributes   # git converts nothing; all three sides are brought to LF here
lf() {
    "$PYTHON" -I -c 'import pathlib
for p in pathlib.Path(".").rglob("*"):
    if p.is_file() and ".git" not in p.parts and p.suffix not in (".cmd", ".bat"):
        b = p.read_bytes()
        if b"\r\n" in b and 0 not in b:
            p.write_bytes(b.replace(b"\r\n", b"\n"))'
}
commit() { lf; git add -A -f; git -c user.name=update -c user.email=update@localhost commit -q --allow-empty -m "$1"; }

git -c advice.detachedHead=false checkout -q -b base "$old"
"$PYTHON" "$here/strip.py" . --lenient > /dev/null 2>&1   # the script may already know places this older one lacks
commit "base: $old, cut"

git checkout -q -b theirs
git rm -rq .
git checkout -q "$new" -- .
"$PYTHON" "$here/strip.py" . > /dev/null   # stops here, with the places named, when upstream moved what it cuts
find . -name __pycache__ -type d -prune -exec rm -rf {} +
commit "theirs: $new, cut"

git checkout -q -b ours base
git rm -rq .
cp -a "$fw/." .
find . -name __pycache__ -type d -prune -exec rm -rf {} +
git checkout -q base -- .github 2>/dev/null || true   # not kept in this folder
commit "ours: the firmware of this folder"

if git -c user.name=update -c user.email=update@localhost merge -q theirs -m "OpenOSC $new"; then
    echo "merged without conflicts in $work/OpenOSC"
else
    echo "conflicts to resolve in $work/OpenOSC:"
    git diff --name-only --diff-filter=U
fi
echo "Then put it in place of firmware/ ( without .git and .github ), write $(git rev-parse "$new^{commit}") into"
echo "tools/strip/upstream.txt, and build with tools/build-fw.sh."
