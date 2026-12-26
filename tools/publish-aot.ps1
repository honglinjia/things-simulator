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
    Windows PowerShell 5.1 (built into Windows, command `powershell`) and
    PowerShell 7 (`pwsh`) both work. If the full MSVC toolset (link.exe/lib.exe)
    is missing, the script downloads only the official ~26 MB MSVC 14.44
    toolset package from Microsoft into %LOCALAPPDATA%\ThingsSimulator\msvc-toolchain
    and links against MSVC "onecore" + NuGet Windows SDK import libraries.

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

function Find-OneCoreLibs([string]$arch) {
    $vs = Find-VsInstall
    $roots = @()
    if ($vs) { $roots += (Join-Path $vs 'VC\Tools\MSVC') }
    foreach ($r in $roots) {
        if (-not (Test-Path $r)) { continue }
        $vers = Get-ChildItem $r -Directory | Sort-Object Name -Descending
        foreach ($v in $vers) {
            $dir = Join-Path $v.FullName "lib\onecore\$arch"
            if (Test-Path (Join-Path $dir 'msvcrt.lib')) { return $dir }
        }
    }
    return $null
}

function Ensure-PortableMsvcToolset {
    # Official MSVC 14.44.35207 x64 host toolset payload from VS 17.14 release manifest.
    # Only ~26 MB; no admin rights or Visual Studio modification required.
    $url = 'https://download.visualstudio.microsoft.com/download/pr/68398668-2749-47a9-a7be-0f777acfa4bf/fb0eb9097fcac86ae264917fa543aecb6ab88c6656f29d912de56bfde802c541/Microsoft.VC.14.44.17.14.Tools.HostX64.TargetX64.base.vsix'
    $expectedSha = 'fb0eb9097fcac86ae264917fa543aecb6ab88c6656f29d912de56bfde802c541'
    $cacheRoot = Join-Path $env:LOCALAPPDATA 'ThingsSimulator\msvc-toolchain'
    $existing = Get-ChildItem $cacheRoot -Directory -ErrorAction SilentlyContinue |
        Where-Object { Test-Path (Join-Path $_.FullName 'bin\Hostx64\x64\link.exe') } |
        Sort-Object Name -Descending | Select-Object -First 1
    if (-not $existing) {
        Write-Host '[aot] MSVC link.exe missing; downloading official 26 MB MSVC 14.44 toolset to local cache ...'
        New-Item -ItemType Directory -Path $cacheRoot -Force | Out-Null
        $tmp = Join-Path ([System.IO.Path]::GetTempPath()) ('msvc-toolset-' + [guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $tmp | Out-Null
        try {
            $vsix = Join-Path $tmp 'toolset.vsix'
            $zip = Join-Path $tmp 'toolset.zip'
            # Direct connection without system/local proxy (proxy may hijack or block VS CDN)
            $wc = New-Object System.Net.WebClient
            $wc.Proxy = $null
            $wc.DownloadFile($url, $vsix)
            $wc.Dispose()
            $hash = (Get-FileHash -Path $vsix -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($hash -ne $expectedSha) { throw "MSVC toolset download SHA256 mismatch: $hash" }
            Copy-Item $vsix $zip -Force
            Expand-Archive -Path $zip -DestinationPath $tmp\expanded -Force
            $vcDir = Get-ChildItem (Join-Path $tmp 'expanded\Contents\VC\Tools\MSVC') -Directory | Select-Object -First 1
            if (-not $vcDir) { throw 'downloaded toolset package has unexpected layout' }
            $dest = Join-Path $cacheRoot $vcDir.Name
            if (Test-Path $dest) { Remove-Item $dest -Recurse -Force -ErrorAction SilentlyContinue }
            Move-Item $vcDir.FullName $dest
            $existing = Get-Item $dest
        } finally {
            Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
    $bin = Join-Path $existing.FullName 'bin\Hostx64\x64'
    return @{ Root = $existing.FullName; Bin = $bin; Link = (Join-Path $bin 'link.exe'); Lib = (Join-Path $bin 'lib.exe') }
}

Write-Host "[aot] project : $proj"
Write-Host "[aot] output  : $Output"
Write-Host "[aot] config  : $Configuration / $Runtime"

$arch = if ($Runtime -like '*arm64*') { 'arm64' } elseif ($Runtime -like '*x86*') { 'x86' } else { 'x64' }
$publishArgs = @('publish', $proj, '-c', $Configuration, '-r', $Runtime, '-o', $Output, '--nologo')

$sdkLibs = Find-WindowsSdkLibs $arch
$vs = Find-VsInstall
$msvc = Find-MsvcTools $vs

if ($sdkLibs -and $msvc) {
    Write-Host '[aot] Windows SDK and MSVC toolchain found, using standard toolchain'
    & dotnet @publishArgs
} else {
    $linkExe = $null; $libExe = $null; $msvcBin = $null
    $onecoreDirs = @()
    if ($msvc) {
        $linkExe = Join-Path $msvc 'bin\Hostx64\x64\link.exe'
        $libExe = Join-Path $msvc 'bin\Hostx64\x64\lib.exe'
        $msvcBin = Join-Path $msvc 'bin\Hostx64\x64'
        $oc = Join-Path $msvc "lib\onecore\$arch"
        if (Test-Path $oc) { $onecoreDirs += $oc }
    } else {
        $pt = Ensure-PortableMsvcToolset
        $linkExe = $pt.Link; $libExe = $pt.Lib; $msvcBin = $pt.Bin
    }

    Write-Host '[aot] using fallback toolchain (portable/existing MSVC link.exe + NuGet Windows SDK libs)'
    $onecoreShared = Find-OneCoreLibs $arch
    if ($onecoreShared -and ($onecoreDirs -notcontains $onecoreShared)) { $onecoreDirs = @($onecoreShared) + $onecoreDirs }
    if ($onecoreDirs.Count -eq 0) {
        throw 'MSVC CRT libraries (lib/onecore/x64) not found in Visual Studio installation.'
    }

    if ($sdkLibs) {
        $libPaths = ($onecoreDirs + $sdkLibs)
    } else {
        $pkg = Ensure-SdkLibPackage $arch
        $ucrt = Join-Path $pkg "c\ucrt\$arch"
        $um = Join-Path $pkg "c\um\$arch"
        $libPaths = ($onecoreDirs + @($ucrt, $um))
    }

    $env:LIB = ($libPaths -join ';')
    $env:PATH = "$msvcBin;$env:PATH"
    $publishArgs += '-p:IlcUseEnvironmentalTools=true'
    $publishArgs += ('-p:CppLinker=' + $linkExe)
    $publishArgs += ('-p:CppLibCreator=' + $libExe)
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
