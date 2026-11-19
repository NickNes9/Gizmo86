[CmdletBinding()]
param(
    [int]$ProcessId = 0,
    [ValidateRange(1, 120)]
    [int]$Samples = 20,
    [ValidateRange(50, 5000)]
    [int]$IntervalMs = 250
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$typeName = 'GizmoResearch.ItemSwitchProbe.Native'
if (-not ($typeName -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;

namespace GizmoResearch.ItemSwitchProbe
{
    public static class Native
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ReadProcessMemory(
            IntPtr process,
            IntPtr baseAddress,
            [Out] byte[] buffer,
            UIntPtr size,
            out UIntPtr bytesRead);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr handle);
    }
}
"@
}

$process = $null
if ($ProcessId -gt 0) {
    $process = Get-Process -Id $ProcessId -ErrorAction Stop
    if ($process.ProcessName -notlike 'PITFALL*') {
        throw "PID $ProcessId is '$($process.ProcessName)', not a Pitfall process."
    }
} else {
    $pitfallProcesses = @(Get-Process | Where-Object { $_.ProcessName -like 'PITFALL*' })
    if ($pitfallProcesses.Count -ne 1) {
        throw "Expected exactly one PITFALL process; found $($pitfallProcesses.Count). Close duplicates or rerun with -ProcessId."
    }
    $process = $pitfallProcesses[0]
}

try {
    $module = $process.MainModule
    $imagePath = $module.FileName
    $moduleBase = $module.BaseAddress
    $moduleSize = [long]$module.ModuleMemorySize
} catch {
    throw "Could not read the main module for PID $($process.Id). Run under the same Windows account and privilege level as Pitfall. $($_.Exception.Message)"
}

$knownSha256 = '1eef7c5ce53072068f6bb6a624f1b6a4711d6dd6f703da52d5449a38c54dcb0f'
$imageHash = (Get-FileHash -LiteralPath $imagePath -Algorithm SHA256).Hash.ToLowerInvariant()
$gateRva = [long]0x5106A2
$sourceVirtualAddress = [long]0x9106A2
if ($gateRva -ge $moduleSize) {
    throw ("Candidate RVA 0x{0:X} is outside the main module's reported memory size 0x{1:X}; refusing to read." -f $gateRva, $moduleSize)
}
$gateAddress = [IntPtr]::new($moduleBase.ToInt64() + $gateRva)
$handle = [GizmoResearch.ItemSwitchProbe.Native]::OpenProcess(0x0010, $false, $process.Id)
if ($handle -eq [IntPtr]::Zero) {
    $win32 = [Runtime.InteropServices.Marshal]::GetLastWin32Error()
    throw "OpenProcess(PROCESS_VM_READ) failed with Win32 error $win32. No memory was changed."
}

try {
    Write-Output "PID: $($process.Id)"
    Write-Output "Image: $imagePath"
    Write-Output ("Module base: 0x{0:X}; module memory size: 0x{1:X}" -f $moduleBase.ToInt64(), $moduleSize)
    Write-Output "On-disk SHA-256: $imageHash"
    Write-Output "Matches recorded supported PC executable: $($imageHash -eq $knownSha256)"
    Write-Output ("Archived source VA: 0x{0:X}; derived RVA: 0x{1:X}; live address: 0x{2:X}" -f
        $sourceVirtualAddress, $gateRva, $gateAddress.ToInt64())
    Write-Output "Source polarity lead only: 0 = item switching enabled; 1 = item switching disabled."

    for ($sample = 1; $sample -le $Samples; $sample++) {
        $value = [byte[]]::new(1)
        [UIntPtr]$bytesRead = [UIntPtr]::Zero
        $ok = [GizmoResearch.ItemSwitchProbe.Native]::ReadProcessMemory(
            $handle, $gateAddress, $value, [UIntPtr]::new([uint64]1), [ref]$bytesRead)
        if (-not $ok -or $bytesRead.ToUInt64() -ne 1) {
            $win32 = [Runtime.InteropServices.Marshal]::GetLastWin32Error()
            throw "ReadProcessMemory failed at sample $sample with Win32 error $win32. No memory was changed."
        }

        $interpretation = switch ([int]$value[0]) {
            0 { 'source suggests switching enabled' }
            1 { 'source suggests switching disabled' }
            default { 'unexpected value; not a Boolean state' }
        }
        Write-Output ("Sample {0}/{1}: raw=0x{2:X2}; {3}" -f
            $sample, $Samples, $value[0], $interpretation)

        if ($sample -lt $Samples) {
            Start-Sleep -Milliseconds $IntervalMs
        }
    }

    Write-Output 'Limit: this samples a source-derived candidate only; it does not prove the active game uses it or that changing it is safe.'
    Write-Output 'Access: PROCESS_VM_READ only. No game memory was written.'
} finally {
    [void][GizmoResearch.ItemSwitchProbe.Native]::CloseHandle($handle)
}