[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string]$Label,

    [string]$OutputPath = (Join-Path $PSScriptRoot '..\..\artifacts\research\cheat-candidate-observations.csv')
)

$ErrorActionPreference = 'Stop'
$expectedPath = [System.IO.Path]::GetFullPath(
    'D:\Games\Pitfall - TLE - disposable\Game\PITFALL The Lost Expedition.exe')
$expectedSha256 = '0cd03152b19d72a9d68430e7be40d501dc511a29b1423288a5c7729bcfa0eaf7'

$processMatches = @()
foreach ($candidate in Get-Process) {
    try {
        $candidatePath = [System.IO.Path]::GetFullPath($candidate.MainModule.FileName)
        if ($candidatePath -ieq $expectedPath) {
            $processMatches += $candidate
        }
    }
    catch {
        # Other processes may deny path inspection. They are not candidates.
    }
}

if ($processMatches.Count -ne 1) {
    throw "Expected exactly one running disposable Pitfall process at '$expectedPath'; found $($processMatches.Count)."
}

$gameProcess = $processMatches[0]
$actualSha256 = (Get-FileHash -LiteralPath $expectedPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actualSha256 -ne $expectedSha256) {
    throw "Executable fingerprint mismatch. Expected $expectedSha256; found $actualSha256."
}

$typeName = 'Gizmo86CheatReadOnlyMemoryReader'
if (-not ($typeName -as [type])) {
    $typeDefinition = @(
        'using System;',
        'using System.Runtime.InteropServices;',
        'public static class Gizmo86CheatReadOnlyMemoryReader {',
        '  [DllImport("kernel32.dll", SetLastError = true)]',
        '  public static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);',
        '  [DllImport("kernel32.dll", SetLastError = true)]',
        '  [return: MarshalAs(UnmanagedType.Bool)]',
        '  public static extern bool ReadProcessMemory(IntPtr process, IntPtr baseAddress, [Out] byte[] buffer, int size, out IntPtr bytesRead);',
        '  [DllImport("kernel32.dll", SetLastError = true)]',
        '  [return: MarshalAs(UnmanagedType.Bool)]',
        '  public static extern bool CloseHandle(IntPtr handle);',
        '}'
    ) -join [Environment]::NewLine
    Add-Type -TypeDefinition $typeDefinition
}

function Read-ProcessBytes {
    param(
        [IntPtr]$Handle,
        [Int64]$Address,
        [int]$Count
    )

    $buffer = New-Object byte[] $Count
    $bytesRead = [IntPtr]::Zero
    $ok = [Gizmo86CheatReadOnlyMemoryReader]::ReadProcessMemory(
        $Handle, [IntPtr]::new($Address), $buffer, $Count, [ref]$bytesRead)
    if (-not $ok -or $bytesRead.ToInt64() -ne $Count) {
        return $null
    }

    return ,$buffer
}

$moduleBase = $gameProcess.MainModule.BaseAddress.ToInt64()
$candidateAddress = $moduleBase + 0x517034
$handle = [Gizmo86CheatReadOnlyMemoryReader]::OpenProcess(
    0x0410, $false, $gameProcess.Id) # PROCESS_QUERY_INFORMATION | PROCESS_VM_READ

if ($handle -eq [IntPtr]::Zero) {
    $win32Error = [Runtime.InteropServices.Marshal]::GetLastWin32Error()
    throw "Could not open the disposable process for read-only inspection (Win32 $win32Error)."
}

try {
    $rootBytes = Read-ProcessBytes -Handle $handle -Address $candidateAddress -Count 4
    $rootDwordHex = $null
    $pointerTargetAddress = $null
    $pointerByteHex = $null
    $readStatus = 'root address unreadable'

    if ($null -ne $rootBytes) {
        [uint32]$rootPointer = [BitConverter]::ToUInt32($rootBytes, 0)
        $rootDwordHex = '0x{0:X8}' -f $rootPointer
        $readStatus = 'root dword read'

        if ($rootPointer -ne 0) {
            [uint64]$target = [uint64]$rootPointer + 0x638
            $pointerTargetAddress = '0x{0:X8}' -f $target
            $valueBytes = Read-ProcessBytes -Handle $handle -Address ([int64]$target) -Count 1
            if ($null -ne $valueBytes) {
                $pointerByteHex = '0x{0:X2}' -f $valueBytes[0]
                $readStatus = 'root dword and pointer byte read'
            }
            else {
                $readStatus = 'root dword read; pointer byte unreadable'
            }
        }
    }

    $record = [pscustomobject]@{
        TimestampUtc         = [DateTime]::UtcNow.ToString('o')
        Label                = $Label
        ProcessId            = $gameProcess.Id
        ExecutablePath       = $expectedPath
        ExecutableSha256     = $actualSha256
        ModuleBase           = '0x{0:X8}' -f $moduleBase
        CandidateAddress     = '0x{0:X8}' -f $candidateAddress
        CandidateRootDword   = $rootDwordHex
        ResolvedByteAddress  = $pointerTargetAddress
        ResolvedPointerByte  = $pointerByteHex
        ReadStatus           = $readStatus
        Access               = 'read-only'
    }

    $resolvedOutputPath = [System.IO.Path]::GetFullPath($OutputPath)
    $outputDirectory = [System.IO.Path]::GetDirectoryName($resolvedOutputPath)
    [System.IO.Directory]::CreateDirectory($outputDirectory) | Out-Null
    if ([System.IO.File]::Exists($resolvedOutputPath)) {
        $record | Export-Csv -LiteralPath $resolvedOutputPath -NoTypeInformation -Append -Encoding utf8
    }
    else {
        $record | Export-Csv -LiteralPath $resolvedOutputPath -NoTypeInformation -Encoding utf8
    }

    $record | Format-List
    Write-Host "Observation appended to $resolvedOutputPath"
}
finally {
    [void][Gizmo86CheatReadOnlyMemoryReader]::CloseHandle($handle)
}
