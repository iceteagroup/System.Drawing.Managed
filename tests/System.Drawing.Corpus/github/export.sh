#!/usr/bin/env bash
# Copies the Windows golden job into the root of another repository checkout, self-contained:
#   <dest>/.github/workflows/golden-windows.yml
#   <dest>/golden/DrawingCorpus.Golden.csproj, Directory.Build.props, .gitignore
#   <dest>/golden/src/{Program.cs,Cases/,Harness/}   (the corpus sources of this repository)
# The job builds the runner for net8.0 (System.Drawing.Common 8.0.0), net9.0 (9.0.23), net10.0 (10.0.15) and net11.0
# (11.0.0) and uploads one golden set per framework: corpus-goldens-gdiplus-<tfm>-<sha> (goldens/gdiplus/v1, v1-net9,
# v1-net10; the net11.0 set is checked against v1-net10).
# Usage: tests/System.Drawing.Corpus/github/export.sh <dest-repo-root>
set -euo pipefail
dest="${1:?usage: export.sh <dest-repo-root>}"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
corpus="$(cd "$here/.." && pwd)"
mkdir -p "$dest/.github/workflows" "$dest/golden"
cp "$here/.github/workflows/golden-windows.yml" "$dest/.github/workflows/"
cp "$here/golden/DrawingCorpus.Golden.csproj" "$here/golden/Directory.Build.props" "$here/golden/.gitignore" "$dest/golden/"
rm -rf "$dest/golden/src"
mkdir -p "$dest/golden/src"
cp "$corpus/Program.cs" "$dest/golden/src/"
cp -r "$corpus/Cases" "$corpus/Harness" "$dest/golden/src/"
echo "Exported the golden job to $dest (corpus version $(grep -o 'Version = [0-9]*' "$corpus/Harness/CaseRegistry.cs" | grep -o '[0-9]*'))."
