[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $PackagePath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Read-PackageText([string] $Name) {
    if ($script:isArchive) {
        $entry = $script:zip.GetEntry($Name)
        if ($null -eq $entry) { throw "Package is missing $Name." }
        $stream = $entry.Open()
        try {
            $reader = [IO.StreamReader]::new($stream)
            try { return $reader.ReadToEnd() }
            finally { $reader.Dispose() }
        } finally { $stream.Dispose() }
    }
    $file = Join-Path $script:packageRoot ($Name.Replace('/', [IO.Path]::DirectorySeparatorChar))
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Package is missing $Name." }
    return [IO.File]::ReadAllText($file)
}

function Hash-PackageEntry([string] $Name) {
    if ($script:isArchive) {
        $entry = $script:zip.GetEntry($Name)
        if ($null -eq $entry) { throw "Package is missing checksum target '$Name'." }
        $stream = $entry.Open()
        $sha = [Security.Cryptography.SHA256]::Create()
        try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '').ToLowerInvariant() }
        finally { $sha.Dispose(); $stream.Dispose() }
    }
    $file = Join-Path $script:packageRoot ($Name.Replace('/', [IO.Path]::DirectorySeparatorChar))
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Package is missing checksum target '$Name'." }
    return (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-PeMachine([string] $Name) {
    if ($script:isArchive) {
        $entry = $script:zip.GetEntry($Name)
        if ($null -eq $entry) { throw "Package is missing executable '$Name'." }
        $stream = $entry.Open()
    } else {
        $file = Join-Path $script:packageRoot ($Name.Replace('/', [IO.Path]::DirectorySeparatorChar))
        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Package is missing executable '$Name'." }
        $stream = [IO.File]::OpenRead($file)
    }
    try {
        $header = New-Object byte[] 4096
        $read = $stream.Read($header, 0, $header.Length)
        if ($read -lt 64 -or $header[0] -ne 0x4d -or $header[1] -ne 0x5a) {
            throw "'$Name' is not a valid Windows executable."
        }
        $peOffset = [BitConverter]::ToInt32($header, 0x3c)
        if ($peOffset -lt 64 -or $peOffset + 6 -gt $read -or
            $header[$peOffset] -ne 0x50 -or $header[$peOffset + 1] -ne 0x45 -or
            $header[$peOffset + 2] -ne 0 -or $header[$peOffset + 3] -ne 0) {
            throw "'$Name' has an invalid PE header."
        }
        return [BitConverter]::ToUInt16($header, $peOffset + 4)
    } finally { $stream.Dispose() }
}

$resolvedPath = [IO.Path]::GetFullPath($PackagePath)
$script:isArchive = [string]::Equals([IO.Path]::GetExtension($resolvedPath), '.zip', [StringComparison]::OrdinalIgnoreCase)
$script:packageRoot = $resolvedPath
$script:zip = $null
$fileMap = @{}

try {
    if ($script:isArchive) {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $script:zip = [IO.Compression.ZipFile]::OpenRead($resolvedPath)
        foreach ($entry in $script:zip.Entries) {
            if ($entry.FullName.EndsWith('/')) { continue }
            if ($entry.FullName.Contains('\')) { throw "Archive entry '$($entry.FullName)' uses an invalid path separator." }
            if ($fileMap.ContainsKey($entry.FullName)) { throw "Archive repeats file '$($entry.FullName)'." }
            $fileMap[$entry.FullName] = $entry
        }
    } else {
        if (-not (Test-Path -LiteralPath $resolvedPath -PathType Container)) { throw "Package folder does not exist: $resolvedPath" }
        foreach ($file in Get-ChildItem -LiteralPath $resolvedPath -File -Recurse) {
            $relative = [IO.Path]::GetRelativePath($resolvedPath, $file.FullName).Replace('\', '/')
            if ($fileMap.ContainsKey($relative)) { throw "Package repeats file '$relative'." }
            $fileMap[$relative] = $file
        }
    }

    # Release payload boundary: a valid checksum must not make a copied local
    # install or player data eligible to ship. Apply equally to folders and ZIPs.
    foreach ($name in $fileMap.Keys) {
        if ($name -match '(?i)(^|/)(Game|Saves?|Profiles|Settings)(/|$)' -or
            $name -match '(?i)\.(arc|smo|bik|sav|dmp)$' -or
            $name -match '(?i)(^|/)(PITFALL The Lost Expedition\.exe|binkw32\.dll|game-install\.txt|gizmo86-runtime-experiments\.ini)$') {
            throw "Release package contains a local game, profile, or diagnostic file '$name'."
        }
    }
    foreach ($required in @('Gizmo86.exe', 'Data/Gizmo86.Desktop.exe', 'Data/gizmo86-d3d9-shim.dll',
            'README.txt', 'THIRD-PARTY-NOTICES.txt', 'release-manifest.json', 'checksums.sha256')) {
        if (-not $fileMap.ContainsKey($required)) { throw "Release package is missing required file '$required'." }
    }

    $manifest = Read-PackageText 'release-manifest.json' | ConvertFrom-Json
    if ($manifest.format -ne 'gizmo86-windows-release' -or $manifest.schemaVersion -ne 1 -or
        $manifest.runtime -ne 'win-x64' -or $manifest.selfContained -ne $true -or
        $manifest.executable -ne 'Gizmo86.exe' -or $manifest.application -ne 'Data/Gizmo86.Desktop.exe') {
        throw 'Release manifest does not describe the expected self-contained Windows x64 launcher package.'
    }

    if ($manifest.version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') {
        throw 'Missing or malformed release version.'
    }
    if ($manifest.version -match '-rc\.\d+$') {
        foreach ($check in @('PLAYTEST.md', 'PLAYTEST.html')) {
            if (-not $fileMap.ContainsKey($check)) { throw "Release candidate is missing $check." }
        }
    } elseif ($fileMap.ContainsKey('CORE-RELEASE-CHECKLIST.md') -or
              $fileMap.ContainsKey('PLAYTEST.md') -or $fileMap.ContainsKey('PLAYTEST.html')) {
        throw 'Distribution package contains internal acceptance documents.'
    }

    $listed = @{}
    foreach ($record in $manifest.files) {
        $name = [string]$record.path
        if ([string]::IsNullOrWhiteSpace($name) -or $name.Contains('\') -or $name.StartsWith('/') -or
            ($name.Split('/') -contains '..')) { throw "Release manifest contains an unsafe path '$name'." }
        if ($listed.ContainsKey($name)) { throw "Release manifest repeats '$name'." }
        $listed[$name] = $record
    }
    foreach ($name in $fileMap.Keys) {
        if ($name -notin @('release-manifest.json', 'checksums.sha256') -and -not $listed.ContainsKey($name)) {
            throw "Package contains an unlisted file '$name'."
        }
    }
    foreach ($name in $listed.Keys) {
        if (-not $fileMap.ContainsKey($name)) { throw "Release manifest lists missing file '$name'." }
        $record = $listed[$name]
        if ($script:isArchive) { $length = [long]$fileMap[$name].Length }
        else { $length = [long]$fileMap[$name].Length }
        if ($length -ne [long]$record.bytes) { throw "Size mismatch for '$name'." }
        $actualHash = Hash-PackageEntry $name
        if ($actualHash -ne ([string]$record.sha256).ToLowerInvariant()) { throw "Manifest SHA-256 mismatch for '$name'." }
    }

    $checksumMap = @{}
    $lineNumber = 0
    $checksumText = Read-PackageText 'checksums.sha256'
    foreach ($line in ($checksumText -split "`r?`n")) {
        $lineNumber++
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        $match = [regex]::Match($line, '^([0-9a-fA-F]{64})  (.+)$')
        if (-not $match.Success) { throw "Invalid checksum format on line $lineNumber." }
        $name = $match.Groups[2].Value
        if ($name -eq 'checksums.sha256' -or $checksumMap.ContainsKey($name)) { throw "Invalid or duplicate checksum path '$name'." }
        $checksumMap[$name] = $match.Groups[1].Value.ToLowerInvariant()
    }
    if ($checksumMap.Count -ne ($fileMap.Count - 1)) { throw 'The checksum list does not cover every package file except itself.' }
    foreach ($name in $checksumMap.Keys) {
        if (-not $fileMap.ContainsKey($name)) { throw "Checksum references missing file '$name'." }
        if ((Hash-PackageEntry $name) -ne $checksumMap[$name]) { throw "Checksum SHA-256 mismatch for '$name'." }
    }

    if ((Get-PeMachine 'Gizmo86.exe') -ne 0x8664) { throw 'Root Gizmo86.exe is not a Windows x64 launcher.' }
    if ((Get-PeMachine 'Data/Gizmo86.Desktop.exe') -ne 0x8664) { throw 'The managed Gizmo86 application is not a Windows x64 executable.' }
    if ((Get-PeMachine 'Data/gizmo86-d3d9-shim.dll') -ne 0x014c) { throw 'The bundled Pitfall display helper is not 32-bit x86.' }

    Write-Output ("Verified Gizmo86 {0}: {1} files, SHA-256 manifest and checksums match; launcher and app are x64, game helper is x86." -f $manifest.version, $fileMap.Count)
}
finally {
    if ($null -ne $script:zip) { $script:zip.Dispose() }
}
