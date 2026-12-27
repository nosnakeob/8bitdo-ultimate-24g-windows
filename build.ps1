# Windows x64, .NET Framework 4.8. No driver installation or device changes.
param([string]$Package, [switch]$Test)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'build'
$null = New-Item -ItemType Directory -Force -Path $out
$sha = 'FF460031B33E0882CD1166FE2D072D0FE97578480C61ED85DCCFA6C930FDB55E'
if (!$Package) {
    $Package = Join-Path $out 'nefarius.vigem.client.1.21.256.nupkg'
    if (!(Test-Path -LiteralPath $Package)) {
        $url = 'https://api.nuget.org/v3-flatcontainer/nefarius.vigem.client/1.21.256/nefarius.vigem.client.1.21.256.nupkg'
        $curl = Join-Path $env:SystemRoot 'System32\curl.exe'
        & $curl --fail --silent --show-error --noproxy '*' --proto '=https' -o $Package $url
        if ($LASTEXITCODE) { throw 'NuGet download failed. Supply -Package with a local copy.' }
    }
}
if ((Get-FileHash -LiteralPath $Package -Algorithm SHA256).Hash -ne $sha) { throw 'Unexpected ViGEm package checksum.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$lib = Join-Path $out 'Nefarius.ViGEm.Client.dll'
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Package).Path)
try {
    $entry = $zip.GetEntry('lib/netstandard2.0/Nefarius.ViGEm.Client.dll')
    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$lib,$true)
} finally { $zip.Dispose() }
$csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$facade = Get-ChildItem "$env:SystemRoot\Microsoft.NET\assembly\GAC_MSIL\netstandard" -Recurse -Filter netstandard.dll | Select-Object -First 1
if (!$facade -or !(Test-Path $csc)) { throw 'Requires .NET Framework 4.8 x64.' }
$common = @('/nologo','/platform:x64','/optimize+','/warnaserror+',
    "/r:$($facade.FullName)", "/r:$lib", '/r:System.Drawing.dll','/r:System.Windows.Forms.dll',
    "$root\src\BatteryPad.cs", "$root\src\Meter.cs")
if ($Test) {
    & $csc /target:exe /main:MapperValidation "/out:$out\Tests.exe" @common "$root\tests\BatteryPadTests.cs"
    if ($LASTEXITCODE) { throw 'Test compilation failed' }
    & "$out\Tests.exe"
    if ($LASTEXITCODE) { throw 'Bridge tests failed' }
    & "$root\tests\Descriptor.Tests.ps1"
}
& $csc /target:winexe "/out:$out\BatteryPad.exe" @common
if ($LASTEXITCODE) { throw 'Bridge compilation failed' }
Write-Output "Built $out\BatteryPad.exe"
