#!/usr/bin/env bash
# Packs System.Drawing.Managed.nuspec (SDM must be built in Release first: dotnet build -c Release at the repository
# root, and the GPU package with its native libraries: dotnet build Gpu -c Release, then
# dotnet build Gpu -t:FetchWgpuNative -f net8.0) and builds every scenario against the package, the way consumers get its build/buildTransitive targets.
# Usage: tests/System.Drawing.Package.Tests/build.sh [--clean]   (--clean removes artifacts/ at the end)
set -u
cd "$(dirname "$0")"
failures=0

pass() { echo "PASS  $1"; }
fail() { echo "FAIL  $1"; failures=$((failures + 1)); }

# A fresh package: the scenarios restore it into artifacts/packages (NuGet.config), never the machine's cache.
rm -rf artifacts/feed artifacts/packages/iceteagroup.systemdrawing-nt artifacts/packages/iceteagroup.systemdrawing-nt.gpu artifacts/build
dotnet pack Pack/Pack.csproj -nologo -v q || { echo "pack failed"; exit 1; }
dotnet pack Pack/Pack.csproj -nologo -v q -p:SdmNuspec=Gpu/System.Drawing.Managed.Gpu.nuspec || { echo "pack of the GPU package failed"; exit 1; }

# build <project> <description>: the project must build.
build() {
	if dotnet build "$1" -nologo -v q > "artifacts/$(basename "$1").log" 2>&1; then pass "$2"; else fail "$2"; grep -E "error" "artifacts/$(basename "$1").log" | sort -u | head -20; fi
}

# build_fails <project> <error code> <description>: the build must fail with that error.
build_fails() {
	if dotnet build "$1" -nologo -v q > "artifacts/$(basename "$1").log" 2>&1; then
		fail "$3 (it built)"
	elif grep -q "error $2" "artifacts/$(basename "$1").log"; then
		pass "$3 ($2: $(grep -c "error $2" "artifacts/$(basename "$1").log") errors)"
	else
		fail "$3 (no $2)"; grep -E "error" "artifacts/$(basename "$1").log" | sort -u | head -20
	fi
}

build WinForms.Net10 "(a) net10.0-windows WinForms: plain names bind to SDM"
build WinForms.Net48 "(b) net48 WinForms: plain names bind to SDM"
build Wpf.Net10 "(c) net10.0-windows WPF: plain names bind to SDM"
build Console.Net10 "(d) net10.0 console: compiles"
if [ -n "$(find artifacts/build/bin/Console.Net10 -name 'System.Drawing.Common.dll' 2>/dev/null)" ]; then fail "(d) System.Drawing.Common is in the console's output"; else pass "(d) no System.Drawing.Common in the console's output"; fi
if out=$(dotnet artifacts/build/bin/Console.Net10/debug/Console.Net10.dll 2>&1); then pass "(d) runs, dynamic included: $out"; else fail "(d) run: $out"; fi
build_fails OptOut CS0433 "(e) opt-out: today's behaviour, System.Drawing.Common and SDM both global"
build LegacyWinForms "(f) legacy WinForms: opt-out, System.Drawing.Common global, SDM through extern alias sdm"
build FrameworkTarget "(g) next to a framework target that removes global System.Drawing.Common references"
build DirectSdc "(h) direct System.Drawing.Common reference without aliases: aliased sdc, SDM global"
build DirectSdcGlobal "(i) direct System.Drawing.Common with Aliases=global and SDM with Aliases=sdm: left as set"
build_fails NetFx.CSharp73 CS0433 "(j) net48 with C# 7.3: System.Drawing.dll stays global"
if dotnet build NetFx.CSharp73 -nologo -v q -p:SystemDrawingManagedReplacesSystemDrawing=true 2>&1 | grep -q "error SDM0001"; then pass "(j) net48 with C# 7.3 and the property set: SDM0001"; else fail "(j) net48 with C# 7.3 and the property set: no SDM0001"; fi

build Vb.Console "(k) Visual Basic console without System.Drawing.Common: System.Drawing is SDM"
if out=$(dotnet artifacts/build/bin/Vb.Console/debug/Vb.Console.dll 2>&1); then pass "(k) runs: $out"; else fail "(k) run: $out"; fi
build Vb.Sdc "(l) Visual Basic with System.Drawing.Common: removed from the compile references"
if out=$(dotnet artifacts/build/bin/Vb.Sdc/debug/Vb.Sdc.dll 2>&1); then pass "(l) runs: $out"; else fail "(l) run: $out"; fi
if [ -n "$(find artifacts/build/bin/Vb.Sdc -name 'System.Drawing.Common.dll' 2>/dev/null)" ]; then pass "(l) System.Drawing.Common is still in the output"; else fail "(l) System.Drawing.Common is not in the output"; fi
build_fails Vb.OptOut BC30560 "(m) Visual Basic opt-out: System.Drawing.Common stays, ambiguous"
build_fails Vb.WinForms BC30560 "(n) Visual Basic Windows Forms: ambiguous"
if dotnet build Vb.WinForms -nologo -v n 2>&1 | grep -q "Visual Basic has no extern aliases"; then pass "(n) the package's message"; else fail "(n) no message from the package"; fi

build Gpu.Console "(o) console with the GPU package, .NET and .NET Framework"
if out=$(dotnet artifacts/build/bin/Gpu.Console/debug_net10.0/Gpu.Console.dll 2>&1); then pass "(o) runs: $out"; else fail "(o) run: $out"; fi
for rid in win-x64 win-x86 win-arm64; do
	if [ -f "artifacts/build/bin/Gpu.Console/debug_net48/wgpu/$rid/wgpu_native.dll" ]; then pass "(o) .NET Framework: the native library for $rid is in the output"; else fail "(o) .NET Framework: no native library for $rid in the output"; fi
done
if [ -n "$(find artifacts/build/bin/Console.Net10 -name '*wgpu*' -o -name 'System.Drawing.Managed.Gpu*' 2>/dev/null)" ]; then fail "(d) SDM alone brings native libraries"; else pass "(d) SDM alone brings no native libraries"; fi

echo
echo "$failures failed"
if [ "${1:-}" = "--clean" ]; then rm -rf artifacts */bin */obj; fi
exit $failures
