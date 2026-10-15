[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $OutputPath
)

$ErrorActionPreference = 'Stop'

function Find-X64Clang {
    $onPath = Get-Command 'x86_64-w64-mingw32-clang' -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }

    $packageRoot = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages'
    if (Test-Path -LiteralPath $packageRoot) {
        $found = Get-ChildItem -LiteralPath $packageRoot -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -match '(?i)llvm.*mingw' } |
            ForEach-Object {
                Get-ChildItem -LiteralPath $_.FullName -Recurse -Filter 'x86_64-w64-mingw32-clang.exe' -ErrorAction SilentlyContinue
            } |
            Select-Object -First 1
        if ($found) { return $found.FullName }
    }
    throw 'x86_64-w64-mingw32-clang was not found. Install LLVM-MinGW to build the Windows launcher.'
}

$clang = Find-X64Clang
$toolDirectory = Split-Path -Parent $clang
$windres = Join-Path $toolDirectory 'x86_64-w64-mingw32-windres.exe'
if (-not (Test-Path -LiteralPath $windres)) {
    $windresCommand = Get-Command 'x86_64-w64-mingw32-windres' -ErrorAction SilentlyContinue
    if ($windresCommand) { $windres = $windresCommand.Source }
}
if (-not (Test-Path -LiteralPath $windres)) { throw 'x86_64-w64-mingw32-windres was not found.' }

$outputDirectory = Split-Path -Parent $OutputPath
if (-not (Test-Path -LiteralPath $outputDirectory)) {
    New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
}

$sourcePath = Join-Path $PSScriptRoot 'launcher.c'
$resourcePath = Join-Path ([IO.Path]::GetTempPath()) ('gizmo86-icon-' + [guid]::NewGuid().ToString('N') + '.res')
Push-Location $PSScriptRoot
try {
    & $windres 'launcher.rc' '-O' 'coff' '-o' $resourcePath
    if ($LASTEXITCODE -ne 0) { throw "Launcher icon resource build failed ($LASTEXITCODE)." }
    & $clang '--target=x86_64-w64-windows-gnu' '-static' '-O2' '-municode' '-mwindows' `
        '-Wl,--subsystem,windows' '-o' $OutputPath $sourcePath $resourcePath
    if ($LASTEXITCODE -ne 0) { throw "Launcher build failed ($LASTEXITCODE)." }
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $resourcePath) { Remove-Item -LiteralPath $resourcePath -Force }
}

$bytes = [System.IO.File]::ReadAllBytes($OutputPath)
$pe = [BitConverter]::ToInt32($bytes, 0x3C)
$machine = [BitConverter]::ToUInt16($bytes, $pe + 4)
if ($machine -ne 0x8664) { throw ('Launcher is not x64 (PE machine 0x{0:X}).' -f $machine) }

Get-Item -LiteralPath $OutputPath | Select-Object FullName, Length
