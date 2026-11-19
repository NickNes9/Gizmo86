[CmdletBinding()]
param(
    [int]$ProcessId = 0,
    [ValidateRange(1, 40)]
    [int]$Samples = 8,
    [ValidateRange(50, 2000)]
    [int]$IntervalMs = 250
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$typeName = 'GizmoResearch.FreeCameraProbe.Native'
if (-not ($typeName -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;

namespace GizmoResearch.FreeCameraProbe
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
} catch {
    throw "Could not read the main module for PID $($process.Id). Run under the same Windows account and privilege level as Pitfall. $($_.Exception.Message)"
}

$knownSha256 = '1eef7c5ce53072068f6bb6a624f1b6a4711d6dd6f703da52d5449a38c54dcb0f'
$imageHash = (Get-FileHash -LiteralPath $imagePath -Algorithm SHA256).Hash.ToLowerInvariant()
$siteRva = [long]0x49B9A
$expectedTargetRva = [long]0x2EE560
$siteAddress = [IntPtr]::new($moduleBase.ToInt64() + $siteRva)
$handle = [GizmoResearch.FreeCameraProbe.Native]::OpenProcess(0x0010, $false, $process.Id)
if ($handle -eq [IntPtr]::Zero) {
    $win32 = [Runtime.InteropServices.Marshal]::GetLastWin32Error()
    throw "OpenProcess(PROCESS_VM_READ) failed with Win32 error $win32. No memory was changed."
}

try {
    Write-Output "PID: $($process.Id)"
    Write-Output "Image: $imagePath"
    Write-Output ("Module base: 0x{0:X}" -f $moduleBase.ToInt64())
    Write-Output "On-disk SHA-256: $imageHash"
    Write-Output "Matches recorded build: $($imageHash -eq $knownSha256)"
    Write-Output ("Candidate call site: base + RVA 0x{0:X} = 0x{1:X}" -f $siteRva, $siteAddress.ToInt64())
    Write-Output "Expected bytes: E8 C1 49 2A 00"
    Write-Output ("Expected relative target: base + RVA 0x{0:X}" -f $expectedTargetRva)

    for ($sample = 1; $sample -le $Samples; $sample++) {
        $bytes = [byte[]]::new(5)
        [UIntPtr]$bytesRead = [UIntPtr]::Zero
        $ok = [GizmoResearch.FreeCameraProbe.Native]::ReadProcessMemory(
            $handle, $siteAddress, $bytes, [UIntPtr]::new([uint64]5), [ref]$bytesRead)
        if (-not $ok -or $bytesRead.ToUInt64() -ne 5) {
            $win32 = [Runtime.InteropServices.Marshal]::GetLastWin32Error()
            throw "ReadProcessMemory failed at sample $sample with Win32 error $win32. No memory was changed."
        }

        $hex = ($bytes | ForEach-Object { $_.ToString('X2') }) -join ' '
        $target = $null
        $signatureMatch = $hex -eq 'E8 C1 49 2A 00'
        if ($bytes[0] -eq 0xE8) {
            $displacement = [BitConverter]::ToInt32($bytes, 1)
            $target = $siteAddress.ToInt64() + 5 + [long]$displacement
        }
        $targetText = if ($null -eq $target) { 'not a relative CALL' } else { '0x{0:X}' -f $target }
        $targetMatch = ($null -ne $target) -and ($target -eq ($moduleBase.ToInt64() + $expectedTargetRva))
        Write-Output ("Sample {0}/{1}: {2}; signatureMatch={3}; target={4}; targetMatch={5}" -f
            $sample, $Samples, $hex, $signatureMatch, $targetText, $targetMatch)

        if ($sample -lt $Samples) {
            Start-Sleep -Milliseconds $IntervalMs
        }
    }

    Write-Output 'Limit: repeated byte reads do not prove that the call executes, measure its frequency, or identify the active camera mode.'
} finally {
    [void][GizmoResearch.FreeCameraProbe.Native]::CloseHandle($handle)
}