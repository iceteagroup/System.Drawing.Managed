# SDM fuzzing (SharpFuzz)

A console harness that feeds arbitrary bytes to the decoders of System.Drawing.Managed through its **public API**:

| Target | What runs | Documented invalid-input exceptions (caught) |
| --- | --- | --- |
| `image` | `Image.FromStream`, the second frame of the first frame dimension, `Save` to PNG | `ArgumentException` ("Parameter is not valid": the decoders' `InvalidDataException`, `EndOfStreamException`, `OverflowException` are mapped to it), `OutOfMemoryException` (GDI+ parity; before net10.0, and the codec limits), `ExternalException` (net10.0 and later for the same cases), `NotSupportedException` (a format whose platform decoder is missing, such as HEIF without libheif) |
| `svg` | `SvgDocument.Load`, `ToBitmap(256, 256)`, `Render` into a `Graphics` | `SvgFormatException` (not well-formed XML, no root element); everything else the loader reports as warnings |
| `font` | `PrivateFontCollection.AddMemoryFont`, then `MeasureString`, `DrawString` and `GraphicsPath.AddString` for every family and available style | `FileNotFoundException` and `ArgumentException`, **from loading only**: a font that loaded must not throw when used |
| `metafile` | `new Metafile(Stream)`, `GetMetafileHeader`, `DrawImage` into a bitmap | the `image` list |
| `pdf` | `Image.FromStream`, the first two pages drawn enlarged and recorded into a metafile, `Save` to PNG | the `image` list |

Every other exception (an `IndexOutOfRangeException`, a stray `InvalidDataException`, a `NullReferenceException`, ...)
escapes the target, so the fuzzer or `--replay` reports it as a crash. That is deliberate: the list above is the
library's contract (README.md, `Image.cs`, `ImageCodecs.cs`); widening a `catch` hides bugs.

Files: `Program.cs` (modes, `--replay`), `Mutate.cs` (`--mutate`), `Gentle.cs` (`--gentle`), `Targets.cs` (the targets),
`SeedFiles.cs` (`--write-seeds`), `seed-corpus.sh`.

## Build

The library multi-targets up to net10.0. With an SDK that cannot build that (a .NET 9 SDK), or to build one target, pass
`-p:TargetFrameworks=net10.0` to every step:

```sh
dotnet publish tools/Fuzz -c Release -o out/fuzz -p:TargetFrameworks=net10.0
```

## Seed corpus

```sh
tools/Fuzz/seed-corpus.sh [out-dir] [max-files-per-target] [max-file-kib]   # default: tools/Fuzz/corpus (git-ignored)
```

Copies small samples from `tests/`, `samples/`, `docs/` and `tools/` into `corpus/{image,svg,font,metafile,pdf}` (at most 200
files of at most 64 KiB per file extension, so that the 3,000+ test PNGs, sampled evenly by size, leave room for the
other formats). Nothing is committed: the files already live in the repository and the corpus is rebuilt on demand. (The
script uses GNU `find -printf`; on macOS install `findutils` and use `gfind`.)

The repository holds almost no JPEG, GIF, BMP, TIFF, WebP, ICO and PSD files. When ImageMagick (`convert`) is installed,
the script also writes about 80 small files of those formats and of JPEG 2000 into `corpus/image/generated_*`, in the
variants that decoders treat differently: progressive, arithmetic and CMYK JPEG, palettes and bit depths, the TIFF
compressions with strips, tiles, planes and pages, animations, layers. Without ImageMagick the step is skipped, and the
corpus covers those formats with the few files the repository has.

The repository has one metafile and no PDF file. `Fuzz` writes small ones itself: EMF, EMF+ and WMF files with shapes, text
and pictures, and PDF files with uncompressed contents (paths, fonts, shadings, patterns, functions, images, soft masks,
groups). Give the script the built tool, or run the two commands on their own:

```sh
FUZZ=out/fuzz/Fuzz.dll tools/Fuzz/seed-corpus.sh
dotnet out/fuzz/Fuzz.dll pdf --write-seeds tools/Fuzz/corpus/pdf
dotnet out/fuzz/Fuzz.dll metafile --write-seeds tools/Fuzz/corpus/metafile
```

## Replay (no fuzzer)

```sh
dotnet out/fuzz/Fuzz.dll image --replay tests --ext png,jpg,gif,bmp,tif,webp,avif,heic,ico,jp2,j2k,jxl,psd
dotnet out/fuzz/Fuzz.dll svg --replay samples/svg
dotnet out/fuzz/Fuzz.dll font --replay tests --ext ttf
dotnet out/fuzz/Fuzz.dll metafile --replay tools/Mcp/samples --ext emf,wmf
dotnet out/fuzz/Fuzz.dll image --replay findings/image/default/crashes        # fuzzer findings (their names have no extension)
```

Every file in the directory (recursively; one file works too) runs through the target in this process. A crash prints the
file, its size and the full stack trace and the run goes on; the summary ends with the accepted / rejected / crash
counts and the exit code is 1 when anything crashed. Options:

- `--ext png,jpg`: only those extensions (default: every file).
- `--verbose`: print each file before it runs, to attribute a fatal crash that cannot be caught (stack overflow).
- `--rethrow`: stop at the first crash and let it escape, so a debugger breaks on it
  (`dotnet out/fuzz/Fuzz.dll image --replay crash-file --rethrow`, or run the project from the IDE with these arguments).
- `--slow <seconds>`: also report files that take longer than this (default 5), the symptom of a hang or quadratic input.

## Mutate (no fuzzer)

```sh
dotnet out/fuzz/Fuzz.dll image --mutate tools/Fuzz/corpus/image --seeds 1-20
dotnet out/fuzz/Fuzz.dll image --mutate tools/Fuzz/corpus/image --seeds 1-20 --out failures.json --save findings
```

Damages every file of the corpus once per seed (flipped bits, extreme values, cut, repeated and moved parts) and runs the
result through the target. A seed always gives the same bytes, so two versions of the library can be compared on the same
inputs. Child processes run the inputs with a 1.5 GiB heap: a stack overflow, or an input that takes longer than 30 seconds,
counts as a failure and the rest goes on. Failures with the same exception and method count as one. `--save` writes one
damaged file for each, for `--replay`.

Most of these inputs end at the first check of a header. `--gentle` makes one small change instead, behind the header: a
field of one, two or four bytes set to a value near its own or an extreme one, a PNG chunk with its checksum repaired, a
number or a word replaced in SVG and in the text parts of PDF. Run both kinds. The summary shows for each extension how many
inputs ran to the end, which tells whether a decoder is tested at all, and the slowest inputs.

## Instrument the library

SharpFuzz needs coverage hooks in the code under test, so instrument `System.Drawing.Managed.dll` in the publish
folder, and only that assembly (not `Fuzz.dll`, `SharpFuzz.dll` or the framework):

```sh
dotnet tool install --global SharpFuzz.CommandLine
sharpfuzz out/fuzz/System.Drawing.Managed.dll
```

The assembly is strong-name signed; .NET (Core) does not validate strong-name signatures, so the instrumented, unsigned
copy loads. Instrument once per build: re-run `dotnet publish` to get a clean copy.

Hints for both fuzzers: set `DOTNET_GCHeapHardLimit=0x40000000` (hex bytes, here 1 GiB) so that a huge allocation becomes
the documented `OutOfMemoryException` instead of the fuzzer's memory limit killing the process, and
`DOTNET_TieredCompilation=0` for steadier timing. Run one instance per target.

## AFL++ / AFL

```sh
export AFL_SKIP_BIN_CHECK=1          # dotnet itself is not instrumented
afl-fuzz -i tools/Fuzz/corpus/image -o findings/image -t 10000 -m none -- dotnet out/fuzz/Fuzz.dll image
```

`Fuzz <target>` without a mode reads the input from stdin through `SharpFuzz.Fuzzer.Run`, which is how afl-fuzz delivers
it. Use `svg`, `font` or `metafile` and the matching corpus folder for the other targets. Crashes land in
`findings/<target>/default/crashes`; hangs (`-t`) in `.../hangs`. The harness exits normally for documented invalid input,
so only undocumented exceptions count as crashes.

## libFuzzer

[libfuzzer-dotnet](https://github.com/Metalnem/libfuzzer-dotnet) drives the harness (built from its repository; it needs
clang with libFuzzer). Its single `--target_arg` selects the target, and the mode comes from an environment variable:

```sh
SDM_FUZZ_LIBFUZZER=1 libfuzzer-dotnet --target_path=out/fuzz/Fuzz --target_arg=image \
    --rss_limit_mb=2048 -timeout=10 tools/Fuzz/corpus/image
```

(`--libfuzzer` on the command line does the same for a direct run.) libFuzzer writes `crash-*`, `timeout-*` and `oom-*` files
to the working directory; replay them with `--replay <file>`.

## Triage

1. `dotnet out/fuzz/Fuzz.dll <target> --replay <crash-file> --rethrow` reproduces it, with the stack, on the *uninstrumented*
   `Fuzz.dll` too (publish again without running `sharpfuzz`, or point at a regular `dotnet build` output) to debug it.
2. Minimize with `afl-tmin` / libFuzzer `-minimize_crash=1`.
3. Fix the library; add the minimized file as a regression test beside the codec's tests.
