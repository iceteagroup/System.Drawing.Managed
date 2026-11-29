#!/usr/bin/env bash
# Copies the net48 smoke job into the root of another repository checkout, self-contained (the
# workflow of github/.github is for the SDM repository itself and builds from source):
#   <dest>/.github/workflows/windows-netfx.yml
#   <dest>/netfx/{System.Drawing.NetFx.Smoke.csproj,Directory.Build.props,.gitignore,Program.cs}
#   <dest>/netfx/lib/   the net48 Release build of this checkout, its dependencies, satellites and BUILD.txt
# Usage: tests/System.Drawing.NetFx.Smoke/github/export.sh <dest-repo-root>
set -euo pipefail
dest="${1:?usage: export.sh <dest-repo-root>}"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
smoke="$(cd "$here/.." && pwd)"
repo="$(cd "$smoke/../.." && pwd)"
dotnet build "$repo/System.Drawing.Managed.csproj" -c Release -f net48 --nologo -v q
out="$repo/bin/Release/net48"
mkdir -p "$dest/.github/workflows" "$dest/netfx"
cp "$here/export/.github/workflows/windows-netfx.yml" "$dest/.github/workflows/"
cp "$here/export/netfx/System.Drawing.NetFx.Smoke.csproj" "$here/export/netfx/Directory.Build.props" "$here/export/netfx/.gitignore" "$dest/netfx/"
cp "$smoke/Program.cs" "$dest/netfx/"
rm -rf "$dest/netfx/lib"
mkdir -p "$dest/netfx/lib"
cp "$out"/*.dll "$dest/netfx/lib/"
(cd "$out" && find . -name '*.resources.dll' -exec cp --parents {} "$dest/netfx/lib/" \;)
{
	echo "System.Drawing.Managed net48 (new SDM: NETFX proxy over GDI+, no third-party library)"
	echo "branch: $(git -C "$repo" rev-parse --abbrev-ref HEAD)"
	echo "commit: $(git -C "$repo" rev-parse --short HEAD)$(git -C "$repo" diff --quiet HEAD -- . ':!tests' || echo ' + uncommitted changes')"
	echo "build: dotnet build -c Release -f net48"
	echo "sha256: $(sha256sum "$out/System.Drawing.Managed.dll" | cut -d' ' -f1)"
	echo "other DLLs: Microsoft NuGet dependencies (System.Memory, System.Buffers, System.Numerics.Vectors, System.Runtime.CompilerServices.Unsafe; MIT)"
} > "$dest/netfx/lib/BUILD.txt"
echo "Exported the net48 smoke job to $dest ($(sed -n 3p "$dest/netfx/lib/BUILD.txt"))."
