#!/usr/bin/env bash
# Copies small sample files from the repository into one seed directory per fuzz target:
#   <out>/image, <out>/svg, <out>/font, <out>/metafile
# Nothing is committed: the corpus is built on demand from the files tests/, samples/ and tools/ already hold.
#
# Usage: tools/Fuzz/seed-corpus.sh [out-dir] [max-files-per-target] [max-file-kib]
#   out-dir               default: tools/Fuzz/corpus (git-ignored)
#   max-files-per-target  default: 200 (the 3,000+ test PNGs are sampled evenly by size)
#   max-file-kib          default: 64 (small seeds mutate faster)
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
out="${1:-$root/tools/Fuzz/corpus}"
max_files="${2:-200}"
max_kib="${3:-64}"

declare -A extensions=(
  [image]="png jpg jpeg gif bmp tif tiff webp avif heic ico jp2 j2k jxl psd"
  [svg]="svg"
  [font]="ttf otf ttc woff woff2"
  [metafile]="emf wmf"
)

for target in image svg font metafile; do
  dir="$out/$target"
  mkdir -p "$dir"
  find_args=()
  for ext in ${extensions[$target]}; do
    find_args+=(-o -iname "*.$ext")
  done
  # Sorted by size, then every n-th file so the sample covers tiny and larger files alike.
  list="$(cd "$root" && find tests samples docs tools -type f \( "${find_args[@]:1}" \) -size -"${max_kib}"k \
    -not -path '*/bin/*' -not -path '*/obj/*' -not -path 'tools/Fuzz/corpus/*' \
    -printf '%s %p\n' | sort -n | cut -d' ' -f2-)"
  count="$(printf '%s\n' "$list" | grep -c . || true)"
  step=1
  if [ "$count" -gt "$max_files" ]; then
    step=$(( (count + max_files - 1) / max_files ))
  fi
  copied=0
  n=0
  while IFS= read -r file; do
    [ -n "$file" ] || continue
    if [ $(( n % step )) -eq 0 ]; then
      # Flatten the path into the name so equal file names from different folders do not collide.
      cp "$root/$file" "$dir/$(printf '%s' "$file" | tr '/ ' '__')"
      copied=$(( copied + 1 ))
    fi
    n=$(( n + 1 ))
  done <<< "$list"
  echo "$target: $copied of $count candidate file(s) -> $dir"
done
