# Copyright (c) Ice Tea Group LLC.
#
# The .NET Framework checks of SDM's net48 build (the managed engine on .NET Framework), for a Windows machine with
# the .NET SDK (8 or later) and .NET Framework 4.8:
#
#   1. builds SDM for net48 and net8.0;
#   2. runs tests/System.Drawing.NetFx.Smoke (API, casts to and from GDI+, fonts, icons, printing) on .NET Framework;
#   3. runs tests/System.Drawing.NetFx.WinForms (WinForms painting with SDM objects, PictureBox, and the Windows Forms
#      designer: DesignSurface, CodeDom serialization, a control with an SDM Image property, the SvgImage TintColor
#      edit and a resx round trip of a tinted SvgImage) on .NET Framework;
#   4. runs the golden corpus with the net48 build (corpus flavour sdm-net48) and with the net8.0 build, compares both
#      with the GDI+ goldens (goldens/gdiplus/v1) and the two result sets with each other (pixel parity).
#
# Usage, from the repository root:  powershell -ExecutionPolicy Bypass -File tools/netfx-windows-check.ps1 [-SkipCorpus]
# Results: the console output, and the reports under tests/System.Drawing.Corpus/out/.

param([switch]$SkipCorpus)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$failed = @()

function Step($name, [scriptblock]$body) {
	Write-Host "=== $name"
	& $body
	if ($LASTEXITCODE -ne 0) {
		Write-Host "--- $name FAILED (exit code $LASTEXITCODE)"
		$script:failed += $name
	}
}

Step 'build SDM net48' { dotnet build System.Drawing.Managed.csproj -c Release -f net48 }
Step 'build SDM net8.0' { dotnet build System.Drawing.Managed.csproj -c Release -f net8.0 }

Step 'build NetFx.Smoke' { dotnet build tests/System.Drawing.NetFx.Smoke -c Release }
Step 'run NetFx.Smoke' { & tests/System.Drawing.NetFx.Smoke/bin/Release/net48/System.Drawing.NetFx.Smoke.exe }

Step 'build NetFx.WinForms' { dotnet build tests/System.Drawing.NetFx.WinForms -c Release }
Step 'run NetFx.WinForms' { & tests/System.Drawing.NetFx.WinForms/bin/Release/net48/System.Drawing.NetFx.WinForms.exe }

if (-not $SkipCorpus) {
	Push-Location tests/System.Drawing.Corpus
	try {
		Step 'build corpus (net8.0 SDM)' { dotnet build -c Release }
		Step 'build corpus (net48 SDM)' { dotnet build -c Release -p:CorpusTarget=sdm-net48 }
		Step 'run corpus (net8.0 SDM)' { dotnet bin/sdm/Release/net8.0/DrawingCorpus.dll run --engine sdm-net8 }
		Step 'run corpus (net48 SDM)' { dotnet bin/sdm-net48/Release/net8.0/DrawingCorpus.dll run --engine sdm-net48 }
		Step 'compare net8.0 with GDI+' { dotnet bin/sdm/Release/net8.0/DrawingCorpus.dll compare --actual out/sdm-net8 --report out/report-net8 }
		Step 'compare net48 with GDI+' { dotnet bin/sdm/Release/net8.0/DrawingCorpus.dll compare --actual out/sdm-net48 --report out/report-net48 }
		Step 'net48 vs net8.0 (side by side)' { dotnet bin/sdm/Release/net8.0/DrawingCorpus.dll sbs --old out/sdm-net8 --new out/sdm-net48 --report out/report-net48-sbs }
	}
	finally {
		Pop-Location
	}
}

Write-Host ''
if ($failed.Count -eq 0) {
	Write-Host 'All .NET Framework checks passed.'
	exit 0
}

Write-Host ('Failed: ' + ($failed -join ', '))
exit 1
