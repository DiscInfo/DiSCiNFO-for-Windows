#!/bin/sh
# Writes the NSIS File lines ($2) and the matching uninstall Delete lines ($3)
# for every file of the package folder $1 (absolute path).
set -e
SRC=$1; L=$2; U=$3
: > "$L"; : > "$U"
cd "$SRC"
find . -type d | sort | while read -r d; do
    rel=${d#./}
    if [ "$d" = . ]; then out='$INSTDIR'; else out='$INSTDIR\'$(printf '%s' "$rel" | tr / '\\'); fi
    printf 'SetOutPath "%s"\n' "$out" >> "$L"
    find "$d" -maxdepth 1 -type f | sort | while read -r f; do
        name=${f##*/}
        printf 'File "%s/%s"\n' "$SRC" "${f#./}" >> "$L"
        printf 'Delete "%s\\%s"\n' "$out" "$name" >> "$U"
    done
done
