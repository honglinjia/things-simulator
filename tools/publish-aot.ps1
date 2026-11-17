<#
    Publish ThingsSimulator as a NativeAOT executable (win-x64).

    Usage:
        powershell -ExecutionPolicy Bypass -File tools\publish-aot.ps1
        powershell -ExecutionPolicy Bypass -File tools\publish-aot.ps1 -Configuration Release -Runtime win-x64

    Output:
        publish\<runtime>\ThingsSimulator.exe  (native, no .NET runtime needed)
        + libSkiaSharp.dll / libHarfBuzzSharp.dll / av_libglesv2.dll
          (Avalonia's rendering natives; no static libraries exist for them)

    Prerequisites:
        Visual Studio "Desktop development with C++" workload (MSVC linker)
        + Windows 10/11 SDK (um / ucrt import libraries).
        When the Windows SDK is missing, this script restores
        Microsoft.Windows.SDK.CPP.x64 from NuGet and links against the MSVC
        "onecore" import libraries instead - valid output, but installing the
        real Windows SDK is the cleaner setup.
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$Output = ''
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root 'src\ThingsSimulator.App\ThingsSimulator.App.csproj'
if (-not $Output) { $Output = Join-Path $root ('publish\' + $Runtime) }

function Find-VsInstall {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $p = & $vswhere -latest -products * -property installationPath 2>$null
        if ($p) { return $p.Trim() }
    }
    foreach ($d in @('C', 'D')) {
        $candidate = Get-ChildItem -Path "${d}:\Program Files\Microsoft Visual Studio" -Directory -ErrorAction SilentlyContinue |
            Sort-Object Name -Descending | Select-Object -First 1
        if ($candidate) { return $candidate.FullName }
    }
    return $null
}

function Find-MsvcTools([string]$vs) {
    if (-not $vs) { return $null }
    $base = Join-Path $vs 'VC\Tools\MSVC'
    if (-not (Test-Path $base)) { return $null }
    $ver = Get-ChildItem $base -Directory | Sort-Object Name -Descending | Select-Object -First 1
    if (-not $ver) { return $null }
    if (-not (Test-Path (Join-Path $ver.FullName 'bin\Hostx64\x64\link.exe'))) { return $null }
    return $ver.FullName
}

function Find-WindowsSdkLibs([string]$arch) {
    foreach ($base in @("${env:ProgramFiles(x86)}\Windows Kits\10\Lib", "${env:ProgramFiles}\Windows Kits\10\Lib")) {
        if (-not (Test-Path $base)) { continue }
        $ver = Get-ChildItem $base -Directory | Sort-Object Name -Descending | Select-Object -First 1
        if (-not $ver) { continue }
        $um = Join-Path $ver.FullName "um\$arch"
        $ucrt = Join-Path $ver.FullName "ucrt\$arch"
        if ((Test-Path (Join-Path $um 'kernel32.lib')) -and (Test-Path (Join-Path $ucrt 'ucrt.lib'))) {
            return @($ucrt, $um)
        }
    }
    return $null
}

function Ensure-SdkLibPackage([string]$arch) {
    $pkgRoot = Join-Path $env:USERPROFILE '.nuget\packages\microsoft.windows.sdk.cpp.x64'
    $probe = {
        Get-ChildItem $pkgRoot -Directory -ErrorAction SilentlyContinue |
            Where-Object { Test-Path (Join-Path $_.FullName "c\ucrt\$arch\ucrt.lib") } |
            Sort-Object Name -Descending | Select-Object -First 1
    }
    $existing = & $probe
    if ($existing) { return $existing.FullName }

    Write-Host '[aot] restoring Microsoft.Windows.SDK.CPP.x64 via NuGet ...'
    $temp = Join-Path ([System.IO.Path]::GetTempPath()) ('sdklibs-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $temp | Out-Null
    $csproj = Join-Path $temp 'sdklibs.csproj'
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <DisableImplicitFrameworkReferences>true</DisableImplicitFrameworkReferences>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.Windows.SDK.CPP.x64" Version="10.0.28000.2957" />
  </ItemGroup>
</Project>
'@ | Set-Content -Path $csproj -Encoding UTF8
    & dotnet restore $csproj --nologo | Out-Null
    Remove-Item -Recurse -Force $temp -ErrorAction SilentlyContinue

    $existing = & $probe
    if (-not $existing) { throw 'cannot obtain Microsoft.Windows.SDK.CPP.x64 package' }
    return $existing.FullName
}

Write-Host "[aot] project : $proj"
Write-Host "[aot] output  : $Output"
Write-Host "[aot] config  : $Configuration / $Runtime"

$arch = if ($Runtime -like '*arm64*') { 'arm64' } elseif ($Runtime -like '*x86*') { 'x86' } else { 'x64' }
$publishArgs = @('publish', $proj, '-c', $Configuration, '-r', $Runtime, '-o', $Output, '--nologo')

$sdkLibs = Find-WindowsSdkLibs $arch

if ($sdkLibs) {
    Write-Host '[aot] Windows SDK found, using standard toolchain'
    & dotnet @publishArgs
} else {
    $vs = Find-VsInstall
    $msvc = Find-MsvcTools $vs
    if (-not $msvc) { throw 'MSVC linker not found. Install Visual Studio "Desktop development with C++".' }

    Write-Host '[aot] Windows SDK missing, falling back to NuGet SDK libs + MSVC onecore libs'
    $pkg = Ensure-SdkLibPackage $arch
    $ucrt = Join-Path $pkg "c\ucrt\$arch"
    $um = Join-Path $pkg "c\um\$arch"
    $onecore = Join-Path $msvc "lib\onecore\$arch"
    if (-not (Test-Path $onecore)) { $onecore = Join-Path $msvc "lib\$arch" }

    $env:LIB = "$ucrt;$um;$onecore"
    $publishArgs += '-p:IlcUseEnvironmentalTools=true'
    $publishArgs += ('-p:CppLinker=' + (Join-Path $msvc 'bin\Hostx64\x64\link.exe'))
    $publishArgs += ('-p:CppLibCreator=' + (Join-Path $msvc 'bin\Hostx64\x64\lib.exe'))
    & dotnet @publishArgs
}

if ($LASTEXITCODE -ne 0) { throw "publish failed with exit code $LASTEXITCODE" }

Remove-Item (Join-Path $Output '*.pdb') -Force -ErrorAction SilentlyContinue

$exe = Join-Path $Output 'ThingsSimulator.exe'
if (Test-Path $exe) {
    Get-ChildItem $Output | Sort-Object Length -Descending |
        Select-Object Name, @{ n = 'Size(MB)'; e = { [math]::Round($_.Length / 1MB, 2) } } | Format-Table -AutoSize
    $total = (Get-ChildItem $Output | Measure-Object -Property Length -Sum).Sum / 1MB
    Write-Host ('[aot] done: {0} files, {1:N1} MB total' -f (Get-ChildItem $Output).Count, $total)
} else {
    Write-Host "[aot] finished, but $exe was not found"
}
