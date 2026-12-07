param(
    [switch]$DebugBuild
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path $PSScriptRoot -Parent
$src = Join-Path $root 'src'
$ui = Join-Path $root 'ui'
$assets = Join-Path $root 'assets'
$dist = Join-Path $root 'dist'
$build = Join-Path $root '.build'
$pkgPath = Join-Path $root 'package.json'
$wvVersion = '1.0.4370.26'

function Read-Json($path) {
    return (Get-Content -LiteralPath $path -Raw | ConvertFrom-Json)
}

function Cs-Literal([string]$value) {
    if ($null -eq $value) { $value = '' }
    return '"' + $value.Replace('\', '\\').Replace('"', '\"').Replace("`r", '\r').Replace("`n", '\n') + '"'
}

function Get-Author($pkg) {
    $name = 'Your Name'
    $email = ''
    $url = ''
    if ($null -ne $pkg.author) {
        if ($pkg.author -is [string]) {
            $name = [string]$pkg.author
        } else {
            if ($pkg.author.name) { $name = [string]$pkg.author.name }
            if ($pkg.author.email) { $email = [string]$pkg.author.email }
            if ($pkg.author.url) { $url = [string]$pkg.author.url }
        }
    }
    return [pscustomobject]@{ Name = $name; Email = $email; Url = $url }
}

function Get-Version4([string]$value) {
    $v = $null
    if ([version]::TryParse($value, [ref]$v)) {
        $b = if ($v.Build -ge 0) { $v.Build } else { 0 }
        $r = if ($v.Revision -ge 0) { $v.Revision } else { 0 }
        return "$($v.Major).$($v.Minor).$b.$r"
    }
    return '1.0.0.0'
}

if (!(Test-Path $pkgPath)) { throw 'package.json was not found.' }
$pkg = Read-Json $pkgPath
$author = Get-Author $pkg
$appName = if ($pkg.productName) { [string]$pkg.productName } else { [string]$pkg.name }
$version = if ($pkg.version) { [string]$pkg.version } else { '1.0.0' }
$version4 = Get-Version4 $version
$description = if ($pkg.description) { [string]$pkg.description } else { '' }
$homepage = if ($pkg.homepage) { [string]$pkg.homepage } else { '' }
$appId = if ($pkg.build -and $pkg.build.appId) { [string]$pkg.build.appId } else { 'com.example.bathta2exe' }
$copyright = if ($pkg.build -and $pkg.build.copyright) { [string]$pkg.build.copyright } else { "Copyright (c) $(Get-Date -Format yyyy) $($author.Name)" }
$stamp = Get-Date -Format 'yyyyMMddHHmmss'

Write-Host ''
Write-Host "  $appName" -ForegroundColor Cyan
Write-Host "  Building v$version for $($author.Name)" -ForegroundColor DarkGray
Write-Host ''

New-Item -ItemType Directory -Force $dist | Out-Null
New-Item -ItemType Directory -Force $build | Out-Null

# App icons
if (!(Test-Path (Join-Path $assets 'app.ico')) -or !(Test-Path (Join-Path $assets 'script.ico'))) {
    Write-Host '  Generating icons...' -ForegroundColor DarkGray
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'make-icon.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed.' }
}

# WebView2 SDK
$wvRoot = Join-Path $build "webview2\$wvVersion"
$coreDll = Join-Path $wvRoot 'Microsoft.Web.WebView2.Core.dll'
$winFormsDll = Join-Path $wvRoot 'Microsoft.Web.WebView2.WinForms.dll'
$loaderDll = Join-Path $wvRoot 'WebView2Loader.dll'
if (!(Test-Path $coreDll) -or !(Test-Path $winFormsDll) -or !(Test-Path $loaderDll)) {
    Write-Host '  Fetching the WebView2 SDK...' -ForegroundColor DarkGray
    New-Item -ItemType Directory -Force $wvRoot | Out-Null
    $cache = Join-Path $build 'cache'
    New-Item -ItemType Directory -Force $cache | Out-Null
    $nupkg = Join-Path $cache "microsoft.web.webview2.$wvVersion.nupkg"
    if (!(Test-Path $nupkg)) {
        $ProgressPreference = 'SilentlyContinue'
        $url = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$wvVersion/microsoft.web.webview2.$wvVersion.nupkg"
        Invoke-WebRequest $url -OutFile $nupkg -TimeoutSec 180
    }
    $zipPath = Join-Path $cache "webview2-$wvVersion.zip"
    Copy-Item $nupkg $zipPath -Force
    $zip = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        foreach ($entryName in @('lib/net462/Microsoft.Web.WebView2.Core.dll', 'lib/net462/Microsoft.Web.WebView2.WinForms.dll', 'runtimes/win-x64/native/WebView2Loader.dll')) {
            $entry = $zip.Entries | Where-Object { $_.FullName -eq $entryName } | Select-Object -First 1
            if ($null -eq $entry) { throw "Missing $entryName in the WebView2 package." }
            $target = Join-Path $wvRoot ([System.IO.Path]::GetFileName($entryName))
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target, $true)
        }
    } finally {
        $zip.Dispose()
    }
}

# Generated build metadata
$buildInfo = @"
using System;

namespace BatHta2Exe
{
    internal static class BuildInfo
    {
        public const string AppName = $(Cs-Literal $appName);
        public const string ProductName = $(Cs-Literal $appName);
        public const string Version = $(Cs-Literal $version);
        public const string AuthorName = $(Cs-Literal $author.Name);
        public const string AuthorEmail = $(Cs-Literal $author.Email);
        public const string AuthorUrl = $(Cs-Literal $author.Url);
        public const string Description = $(Cs-Literal $description);
        public const string Copyright = $(Cs-Literal $copyright);
        public const string Homepage = $(Cs-Literal $homepage);
        public const string AppId = $(Cs-Literal $appId);
        public const string BuildStamp = $(Cs-Literal $stamp);
    }
}
"@
$utf8Bom = New-Object System.Text.UTF8Encoding($true)
[System.IO.File]::WriteAllText((Join-Path $src 'BuildInfo.cs'), $buildInfo, $utf8Bom)

$assemblyInfo = @"
using System.Reflection;

[assembly: AssemblyTitle($(Cs-Literal $appName))]
[assembly: AssemblyDescription($(Cs-Literal $description))]
[assembly: AssemblyCompany($(Cs-Literal $author.Name))]
[assembly: AssemblyProduct($(Cs-Literal $appName))]
[assembly: AssemblyCopyright($(Cs-Literal $copyright))]
[assembly: AssemblyVersion($(Cs-Literal $version4))]
[assembly: AssemblyFileVersion($(Cs-Literal $version4))]
"@
[System.IO.File]::WriteAllText((Join-Path $src 'AssemblyInfo.cs'), $assemblyInfo, $utf8Bom)

# Locate the compiler
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (!(Test-Path $csc)) { throw 'The .NET Framework C# compiler (csc.exe) was not found.' }

$outName = if ($DebugBuild) { "$appName.debug.exe" } else { "$appName.exe" }
$outPath = Join-Path $dist $outName
$iconPath = Join-Path $assets 'app.ico'
$manifestPath = Join-Path $src 'app.manifest'
$uiIndex = Join-Path $ui 'index.html'
$uiCss = Join-Path $ui 'styles.css'
$uiJs = Join-Path $ui 'app.js'

foreach ($required in @($uiIndex, $uiCss, $uiJs, $iconPath, $manifestPath)) {
    if (!(Test-Path $required)) { throw "Missing required file: $required" }
}

$sources = @(
    (Join-Path $src 'Program.cs'),
    (Join-Path $src 'MainForm.cs'),
    (Join-Path $src 'Converter.cs'),
    (Join-Path $src 'BuildInfo.cs'),
    (Join-Path $src 'AssemblyInfo.cs')
)
foreach ($source in $sources) {
    if (!(Test-Path $source)) { throw "Missing source file: $source" }
}

$argList = '/nologo /target:winexe /platform:x64 /optimize+'
if ($DebugBuild) { $argList += ' /debug:full' }
$argList += ' /out:"' + $outPath + '"'
$argList += ' /win32icon:"' + $iconPath + '"'
$argList += ' /win32manifest:"' + $manifestPath + '"'
$argList += ' /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll'
$argList += ' /reference:"' + $coreDll + '"'
$argList += ' /reference:"' + $winFormsDll + '"'
$argList += ' /resource:"' + $uiIndex + '",ui.index.html'
$argList += ' /resource:"' + $uiCss + '",ui.styles.css'
$argList += ' /resource:"' + $uiJs + '",ui.app.js'
$argList += ' /resource:"' + $coreDll + '",lib.Microsoft.Web.WebView2.Core.dll'
$argList += ' /resource:"' + $winFormsDll + '",lib.Microsoft.Web.WebView2.WinForms.dll'
$argList += ' /resource:"' + $loaderDll + '",lib.WebView2Loader.dll'
$argList += ' /resource:"' + (Join-Path $assets 'script.ico') + '",app.script.ico'
foreach ($source in $sources) {
    $argList += ' "' + $source + '"'
}

Write-Host '  Compiling...' -ForegroundColor DarkGray
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $csc
$psi.Arguments = $argList
$psi.UseShellExecute = $false
$psi.CreateNoWindow = $true
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$proc = [System.Diagnostics.Process]::Start($psi)
$stdout = $proc.StandardOutput.ReadToEnd()
$stderr = $proc.StandardError.ReadToEnd()
$proc.WaitForExit()

if ($stdout.Trim().Length -gt 0) { Write-Host $stdout }
if ($stderr.Trim().Length -gt 0) { Write-Host $stderr -ForegroundColor Red }
if ($proc.ExitCode -ne 0) { throw "Compilation failed with exit code $($proc.ExitCode)." }
if (!(Test-Path $outPath)) { throw 'Compilation finished but the executable was not created.' }

$info = Get-Item $outPath
$sizeKb = [math]::Round($info.Length / 1KB, 1)
$licensePath = Join-Path $root 'LICENSE'
if (Test-Path -LiteralPath $licensePath) {
    Copy-Item -LiteralPath $licensePath -Destination (Join-Path $dist 'LICENSE.txt') -Force
}
Write-Host ''
Write-Host "  Ready: $outPath" -ForegroundColor Green
Write-Host "  Size:  $sizeKb KB" -ForegroundColor DarkGray
Write-Host "  Author: $($author.Name)" -ForegroundColor DarkGray
Write-Host ''
