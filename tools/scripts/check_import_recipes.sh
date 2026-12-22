#!/bin/bash
# Release check (10-importer.md 4.4): does an import made by the last release get everything the new importer writes?
#
#   check_import_recipes.sh OLD_TREE NEW_TREE OUT_DIR < versions.txt
#
# OLD_TREE / NEW_TREE: source trees of the last release and of the new one, each with src/OpenPhantasie.Importer.Cli built
# in Release. OUT_DIR: a new folder for the imports and logs. versions.txt: one version a line, "NAME<TAB>PATH[<TAB>PATH...]"
# (its disk images). Each version is imported by the old importer; when the new one writes something else (--check), the
# new one must also re-run it (--refresh), and the refreshed import must then check as the same. JOBS (default 6) run at once.
# Exit 1 when an import would stay behind: raise that pipeline's RecipeVersion.
set -uo pipefail
if [[ ${1:-} == --one ]]; then
  old=$2 new=$3 out=$4; IFS=$'\t' read -r -a f <<< "$5"; name=${f[0]}; paths=("${f[@]:1}")
  cli=src/OpenPhantasie.Importer.Cli/bin/Release/net10.0/openphantasie-import.dll
  run() { nice -n 19 timeout 300 dotnet "$@" < /dev/null; }
  run "$old/$cli" "${paths[@]}" --out "$out/$name" --keep-maps > "$out/$name.import.log" 2>&1 || { echo "FAIL  $name: the old import failed"; exit 1; }
  run "$new/$cli" "${paths[@]}" --check --out "$out/$name" --keep-maps > "$out/$name.check.log" 2>&1 && { echo "same  $name"; exit 0; }
  run "$new/$cli" --refresh --out "$out/$name" > "$out/$name.refresh.log" 2>&1
  run "$new/$cli" "${paths[@]}" --check --out "$out/$name" --keep-maps > "$out/$name.after.log" 2>&1 && { echo "ok    $name: re-run"; exit 0; }
  echo "FAIL  $name: its output changed and the re-run does not bring it up to date"; exit 1
fi
[[ $# == 3 && ! -e $3 ]] || { sed -n '2,14p' "$0"; exit 2; }
mkdir -p "$3"
xargs -d '\n' -P "${JOBS:-6}" -I{} "$0" --one "$1" "$2" "$3" {} || exit 1
