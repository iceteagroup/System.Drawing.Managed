#!/usr/bin/env bash
# Copies the Windows printing job into the root of another repository checkout, self-contained:
#   <dest>/.github/workflows/windows-printing.yml
#   <dest>/printing/{Probe.cs,Directory.Build.props,.gitignore,Sdc/,Sdm/}
#   <dest>/printing/lib/{System.Drawing.Managed.dll,BUILD.txt}   (net8.0 Release build of this checkout)
# Usage: tests/System.Drawing.Printing.Windows/github/export.sh <dest-repo-root>
set -euo pipefail
dest="${1:?usage: export.sh <dest-repo-root>}"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
probe="$(cd "$here/.." && pwd)"
repo="$(cd "$probe/../.." && pwd)"
dotnet build "$repo/System.Drawing.Managed.csproj" -c Release -f net8.0 --nologo -v q
dll="$repo/bin/Release/net8.0/System.Drawing.Managed.dll"
mkdir -p "$dest/.github/workflows" "$dest/printing/Sdc" "$dest/printing/Sdm" "$dest/printing/lib"
cp "$here/.github/workflows/windows-printing.yml" "$dest/.github/workflows/"
cp "$probe/Probe.cs" "$probe/Directory.Build.props" "$dest/printing/"
printf 'bin/\nobj/\n' > "$dest/printing/.gitignore"
cp "$probe/Sdc/PrintingProbe.Sdc.csproj" "$dest/printing/Sdc/"
cp "$probe/Sdm/PrintingProbe.Sdm.csproj" "$dest/printing/Sdm/"
cp "$dll" "$dest/printing/lib/"
{
	echo "System.Drawing.Managed (new SDM)"
	echo "branch: $(git -C "$repo" rev-parse --abbrev-ref HEAD)"
	echo "commit: $(git -C "$repo" rev-parse --short HEAD)$(git -C "$repo" diff --quiet HEAD -- . ':!tests' || echo ' + uncommitted changes')"
	echo "build: dotnet build -c Release -f net8.0"
	echo "sha256: $(sha256sum "$dll" | cut -d' ' -f1)"
} > "$dest/printing/lib/BUILD.txt"
echo "Exported the printing job to $dest ($(cat "$dest/printing/lib/BUILD.txt" | sed -n 3p))."
