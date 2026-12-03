<#
.SYNOPSIS
    Packs this checkout into a local NuGet folder feed, for a downstream project on this machine.

.DESCRIPTION
    Fast iteration without a release (AGENTS.md: Branches, Local feed): builds the native library and
    the solution, runs the tests and packs SharpNRI, SharpNRI.Descs, SharpNRI.Testing and
    SharpNRI.AgilitySDK for this machine's platform into -Feed. Never pushed anywhere.

    Every pack gets a new version, 192.0.0-next.N, one above the highest in the feed and in the NuGet
    cache: NuGet keeps a version once restored, so a reused number would give the consumer the old
    build. The packages name the commit they were built from; an uncommitted tree is refused unless -AllowDirty.

        pwsh tools/pack-local.ps1                      # tests: the whole suite
        pwsh tools/pack-local.ps1 -Class SwapChain*    # tests: matching classes only
        pwsh tools/pack-local.ps1 -NoTest

    The consumer names the folder in its nuget.config and takes the version the script prints:
        <add key="sharpnri-local" value="<feed>" />
#>
param(
    [string]$Feed = $(if ($env:SHARPNRI_LOCAL_FEED) { $env:SHARPNRI_LOCAL_FEED } else { Join-Path ([Environment]::GetFolderPath('UserProfile')) 'nuget-local' }),
    [string[]]$Class,
    [switch]$NoTest,
    [switch]$AllowDirty
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
function Invoke-Step([string]$what, [scriptblock]$step) {
    Write-Host "==> $what"
    & $step
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)" }
}

$dirty = @(git -C $root status --porcelain --ignore-submodules=dirty -- . ':!.idea')
if ($dirty -and -not $AllowDirty) { throw "uncommitted changes (commit them, or -AllowDirty):`n$($dirty -join "`n")" }

$nri = ([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw)).SelectSingleNode('//NriVersion').InnerText
$prefix = "$nri.0.0-next."
$cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget/packages' }
New-Item -ItemType Directory -Force $Feed | Out-Null
$used = @(Get-ChildItem $Feed -Filter "SharpNRI.$prefix*.nupkg" | ForEach-Object { $_.BaseName.Substring("SharpNRI.$prefix".Length) }) +
        @(Get-ChildItem (Join-Path $cache 'sharpnri') -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name.StartsWith($prefix) } | ForEach-Object { $_.Name.Substring($prefix.Length) })
$n = 1 + (@($used | Where-Object { $_ -match '^\d+$' } | ForEach-Object { [int]$_ }) + 0 | Measure-Object -Maximum).Maximum
$version = "$prefix$n"
$props = "-p:SharpNRIVersion=$version", "-p:SharpNRIDescsVersion=$version"
Write-Host "==> $version of $(git -C $root rev-parse --short HEAD), NRI $(git -C (Join-Path $root 'nri') rev-parse --short HEAD)"

Invoke-Step 'native library' { pwsh (Join-Path $PSScriptRoot 'build-native.ps1') }
Invoke-Step 'build' { dotnet build (Join-Path $root 'SharpNRI.slnx') -c Release } # as committed: the version tests hold the assemblies to Directory.Build.props
if (-not $NoTest) {
    $exe = Join-Path $root "tests/SharpNRI.Tests/bin/Release/net11.0/SharpNRI.Tests$(if ($IsWindows) { '.exe' })"
    $filter = @($Class | ForEach-Object { if ($_) { '-class'; "SharpNRI.Tests.$_" } })
    Invoke-Step 'tests' { & $exe @filter }
}

$out = Join-Path ([IO.Path]::GetTempPath()) "sharpnri-pack-$([guid]::NewGuid().ToString('N'))"
try {
    foreach ($project in 'descs/SharpNRI.Descs.csproj', 'dotnet/SharpNRI.csproj', 'testing/SharpNRI.Testing.csproj', 'agility/SharpNRI.AgilitySDK.csproj') {
        Invoke-Step "pack $project" { dotnet pack (Join-Path $root $project) -c Release @props "-p:PackageOutputPath=$out" -v quiet --nologo }
    }
    Copy-Item (Join-Path $out '*.nupkg') $Feed
} finally { Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue }
Write-Host "==> $version in ${Feed}:"
Get-ChildItem $Feed -Filter "*$version.nupkg" | ForEach-Object { "    $($_.Name)" }
