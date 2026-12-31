#!/usr/bin/env bash
# Copies small sample files from the repository into one seed directory per fuzz target:
#   <out>/image, <out>/svg, <out>/font, <out>/metafile, <out>/pdf
# Nothing is committed: the corpus is built on demand from the files tests/, samples/ and tools/ already hold.
#
# Usage: tools/Fuzz/seed-corpus.sh [out-dir] [max-files-per-target] [max-file-kib]
#   out-dir               default: tools/Fuzz/corpus (git-ignored)
#   max-files-per-target  default: 200 per file extension (the 3,000+ test PNGs are sampled evenly by size)
#   max-file-kib          default: 64 (small seeds mutate faster)
# With FUZZ=<path of the built Fuzz.dll> the tool also writes its own metafiles and PDF files.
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
  [pdf]="pdf"
)

for target in image svg font metafile pdf; do
  dir="$out/$target"
  mkdir -p "$dir"
  total=0
  # Each extension is sampled on its own: the 3,000+ test PNGs must not push the few files of the other formats out.
  for ext in ${extensions[$target]}; do
    # Sorted by size, then every n-th file so the sample covers tiny and larger files alike.
    list="$(cd "$root" && find tests samples docs tools -type f -iname "*.$ext" -size -"${max_kib}"k \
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
    [ "$count" -eq 0 ] || echo "$target: $copied of $count .$ext file(s)"
    total=$(( total + copied ))
  done
  echo "$target: $total file(s) from the repository -> $dir"
done

# The repository holds almost no JPEG, GIF, BMP, TIFF, WebP, ICO and PSD files, and few variants of JPEG 2000. With
# ImageMagick on the machine, small files of those formats are written in the variants decoders treat differently
# (progressive, arithmetic, CMYK, palettes, compressions, tiles, pages, animations, bit depths). They are the output of
# another program, made on demand and never committed. Without ImageMagick the step is skipped.
if command -v convert >/dev/null 2>&1; then
  dir="$out/image"
  made=0
  # make <name> <arguments of convert>: one generated seed. A variant this ImageMagick cannot write is skipped.
  # "prefix=BMP3: make ..." picks a variant of the format that the extension alone does not.
  make() {
    local name="$1"
    shift
    if convert "$@" "${prefix:-}$dir/generated_$name" </dev/null >/dev/null 2>&1 && [ -s "$dir/generated_$name" ]; then
      made=$(( made + 1 ))
    else
      rm -f "$dir/generated_$name"
    fi
  }
  photo=(rose: -resize 48x32!)
  alpha=(rose: -resize 48x32! -alpha set -channel A -fx 'i/w' +channel)
  frames=(-delay 5 rose: -resize 32x24! \( +clone -negate \) \( +clone -flop \) -loop 2)

  make baseline.jpg "${photo[@]}" -quality 85
  make progressive.jpg "${photo[@]}" -interlace Plane -quality 75
  make gray.jpg "${photo[@]}" -colorspace Gray
  make cmyk.jpg "${photo[@]}" -colorspace CMYK
  make 444.jpg "${photo[@]}" -sampling-factor 1x1 -quality 95
  make 420.jpg "${photo[@]}" -sampling-factor 2x2 -quality 40
  make 422.jpg "${photo[@]}" -sampling-factor 2x1
  make arithmetic.jpg "${photo[@]}" -define jpeg:arithmetic-coding=true
  make optimized.jpg "${photo[@]}" -define jpeg:optimize-coding=true
  make progressive-gray.jpg "${photo[@]}" -colorspace Gray -interlace Plane
  make exif.jpg "${photo[@]}" -orient RightTop -density 300 -set comment seed
  make profile.jpg "${photo[@]}" -set colorspace sRGB -units PixelsPerInch -density 72 -interlace Line

  make plain.gif "${photo[@]}"
  make interlaced.gif "${photo[@]}" -interlace GIF
  make transparent.gif "${alpha[@]}" -channel A -threshold 50% +channel
  make colors4.gif "${photo[@]}" -colors 4
  make mono.gif "${photo[@]}" -monochrome
  make animated.gif "${frames[@]}"
  make animated-disposal.gif -dispose Background "${frames[@]}"
  make animated-optimized.gif "${frames[@]}" -layers Optimize

  prefix=BMP3: make 24.bmp "${photo[@]}"
  make 32.bmp "${alpha[@]}"
  prefix=BMP3: make 8.bmp "${photo[@]}" -colors 256 -type Palette
  prefix=BMP3: make 4.bmp "${photo[@]}" -colors 16 -type Palette
  prefix=BMP3: make 1.bmp "${photo[@]}" -monochrome
  prefix=BMP3: make rle8.bmp "${photo[@]}" -colors 200 -type Palette -compress RLE
  prefix=BMP2: make v2.bmp "${photo[@]}"
  make 16.bmp "${photo[@]}" -define bmp:subtype=RGB565
  make 16-555.bmp "${photo[@]}" -define bmp:subtype=ARGB1555
  make v4.bmp "${alpha[@]}" -define bmp:format=bmp4

  make none.tif "${photo[@]}" -compress None
  make lzw.tif "${photo[@]}" -compress LZW
  make lzw-predictor.tif "${photo[@]}" -compress LZW -define tiff:predictor=2
  make zip.tif "${photo[@]}" -compress Zip
  make packbits.tif "${photo[@]}" -compress RLE
  make jpeg.tif "${photo[@]}" -compress JPEG
  make group4.tif "${photo[@]}" -monochrome -compress Group4
  make fax.tif "${photo[@]}" -monochrome -compress Fax
  make tiled.tif "${photo[@]}" -define tiff:tile-geometry=16x16 -compress LZW
  make strips.tif "${photo[@]}" -define tiff:rows-per-strip=5
  make 16bit.tif "${photo[@]}" -depth 16
  make float.tif "${photo[@]}" -depth 32 -define quantum:format=floating-point
  make cmyk.tif "${photo[@]}" -colorspace CMYK
  make alpha.tif "${alpha[@]}"
  make gray.tif "${photo[@]}" -colorspace Gray
  make gray-alpha.tif "${alpha[@]}" -colorspace Gray
  make palette.tif "${photo[@]}" -colors 64 -type Palette
  make big-endian.tif "${photo[@]}" -endian MSB
  make planar.tif "${photo[@]}" -interlace Plane
  make pages.tif "${frames[@]}" -compress LZW
  make 4bit.tif "${photo[@]}" -colorspace Gray -depth 4
  make ycbcr.tif "${photo[@]}" -compress JPEG -define tiff:ycbcr-subsampling=2x2

  make lossy.webp "${photo[@]}" -quality 60
  make lossless.webp "${photo[@]}" -define webp:lossless=true
  make lossy-alpha.webp "${alpha[@]}" -quality 60
  make lossless-alpha.webp "${alpha[@]}" -define webp:lossless=true
  make lossless-palette.webp "${photo[@]}" -colors 12 -define webp:lossless=true
  make animated.webp "${frames[@]}"
  make animated-lossless.webp "${frames[@]}" -define webp:lossless=true

  make one.ico "${alpha[@]}" -resize 32x32!
  make sizes.ico "${alpha[@]}" -resize 64x64! -define icon:auto-resize=48,32,16
  make palette.ico "${photo[@]}" -resize 16x16! -colors 16
  make large.ico "${alpha[@]}" -resize 256x256!

  make lossy.jp2 "${photo[@]}" -quality 40
  make lossless.jp2 "${photo[@]}" -quality 100
  make gray.jp2 "${photo[@]}" -colorspace Gray
  make alpha.jp2 "${alpha[@]}"
  make layers.jp2 "${photo[@]}" -define jp2:rate=40,20,10 -define jp2:number-resolutions=3
  make rpcl.jp2 "${photo[@]}" -define jp2:progression-order=RPCL
  make lossy.j2k "${photo[@]}" -quality 40
  make lossless.j2k "${photo[@]}" -quality 100

  make rgb.psd "${photo[@]}"
  make alpha.psd "${alpha[@]}"
  make gray.psd "${photo[@]}" -colorspace Gray
  make cmyk.psd "${photo[@]}" -colorspace CMYK
  make 16bit.psd "${photo[@]}" -depth 16
  make raw.psd "${photo[@]}" -compress None
  make palette.psd "${photo[@]}" -colors 32 -type Palette
  make mono.psd "${photo[@]}" -monochrome
  make layers.psd \( "${photo[@]}" \) \( "${alpha[@]}" \) \( rose: -resize 48x32! -negate \)
  echo "image: $made generated file(s) (ImageMagick) -> $dir"
else
  echo "image: no generated files, ImageMagick (convert) is not installed"
fi

if [ -n "${FUZZ:-}" ]; then
  dotnet "$FUZZ" metafile --write-seeds "$out/metafile"
  dotnet "$FUZZ" pdf --write-seeds "$out/pdf"
else
  echo "metafile, pdf: no written files, set FUZZ to the built Fuzz.dll"
fi
