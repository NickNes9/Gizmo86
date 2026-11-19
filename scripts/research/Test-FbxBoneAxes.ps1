[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Path,

    [ValidateRange(0.0, 1.0)]
    [double]$AlignmentTolerance = 0.01,

    [switch]$Detailed
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$resolvedPath = (Resolve-Path -LiteralPath $Path).Path
$text = [System.IO.File]::ReadAllText($resolvedPath)
if (-not $text.StartsWith('; FBX 7.4.0 project file', [StringComparison]::Ordinal)) {
    throw "Expected an ASCII FBX 7.4 file: $resolvedPath"
}

$models = @{}
$active = $null
$depth = 0
$numberPattern = '[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?'
foreach ($line in [System.IO.File]::ReadLines($resolvedPath)) {
    if ($null -eq $active) {
        $modelMatch = [regex]::Match($line, '^\s*Model:\s*(?<id>\d+),\s*"Model::(?<name>[^"]+)",\s*"LimbNode"\s*\{')
        if (-not $modelMatch.Success) { continue }
        $active = [ordered]@{
            Id = [long]$modelMatch.Groups['id'].Value
            Name = $modelMatch.Groups['name'].Value
            Translation = [System.Numerics.Vector3]::Zero
            RotationDegrees = [System.Numerics.Vector3]::Zero
            Scale = [System.Numerics.Vector3]::One
        }
        $depth = 1
        continue
    }

    if ($line -match 'P:\s*"Lcl Translation"') {
        $numbers = @([regex]::Matches($line, $numberPattern) | ForEach-Object { [double]::Parse($_.Value, [Globalization.CultureInfo]::InvariantCulture) })
        if ($numbers.Count -ge 3) { $active.Translation = [System.Numerics.Vector3]::new([float]$numbers[-3], [float]$numbers[-2], [float]$numbers[-1]) }
    } elseif ($line -match 'P:\s*"Lcl Rotation"') {
        $numbers = @([regex]::Matches($line, $numberPattern) | ForEach-Object { [double]::Parse($_.Value, [Globalization.CultureInfo]::InvariantCulture) })
        if ($numbers.Count -ge 3) { $active.RotationDegrees = [System.Numerics.Vector3]::new([float]$numbers[-3], [float]$numbers[-2], [float]$numbers[-1]) }
    } elseif ($line -match 'P:\s*"Lcl Scaling"') {
        $numbers = @([regex]::Matches($line, $numberPattern) | ForEach-Object { [double]::Parse($_.Value, [Globalization.CultureInfo]::InvariantCulture) })
        if ($numbers.Count -ge 3) { $active.Scale = [System.Numerics.Vector3]::new([float]$numbers[-3], [float]$numbers[-2], [float]$numbers[-1]) }
    }

    $depth += [regex]::Matches($line, '\{').Count - [regex]::Matches($line, '\}').Count
    if ($depth -eq 0) {
        $models[[long]$active.Id] = [pscustomobject]$active
        $active = $null
    }
}
if ($null -ne $active) { throw 'An FBX LimbNode model block was not closed.' }
if ($models.Count -eq 0) { throw 'No FBX LimbNode models were found.' }

$parents = @{}
foreach ($match in [regex]::Matches($text, '(?m)^\s*C:\s*"OO",\s*(?<child>\d+),\s*(?<parent>\d+)\s*$')) {
    $childId = [long]$match.Groups['child'].Value
    $parentId = [long]$match.Groups['parent'].Value
    if ($models.ContainsKey($childId) -and ($models.ContainsKey($parentId) -or $parentId -eq 1000000000)) {
        if ($parents.ContainsKey($childId)) { throw "LimbNode $childId has multiple OO parents." }
        $parents[$childId] = $parentId
    }
}
foreach ($id in $models.Keys) {
    if (-not $parents.ContainsKey([long]$id)) { throw "LimbNode $id ($($models[$id].Name)) has no parent connection." }
}

$locals = @{}
foreach ($id in $models.Keys) {
    $node = $models[$id]
    $radians = [Math]::PI / 180.0
    $rotation = [System.Numerics.Matrix4x4]::CreateRotationX($node.RotationDegrees.X * $radians) *
                [System.Numerics.Matrix4x4]::CreateRotationY($node.RotationDegrees.Y * $radians) *
                [System.Numerics.Matrix4x4]::CreateRotationZ($node.RotationDegrees.Z * $radians)
    $locals[[long]$id] = [System.Numerics.Matrix4x4]::CreateScale($node.Scale) * $rotation *
                         [System.Numerics.Matrix4x4]::CreateTranslation($node.Translation)
}

$globals = @{}
$pending = [System.Collections.Generic.List[long]]::new()
foreach ($id in $models.Keys) { $pending.Add([long]$id) }
while ($pending.Count -gt 0) {
    $progress = $false
    for ($index = $pending.Count - 1; $index -ge 0; $index--) {
        $id = $pending[$index]
        $parentId = [long]$parents[$id]
        if ($models.ContainsKey($parentId) -and -not $globals.ContainsKey($parentId)) { continue }
        $parentGlobal = if ($globals.ContainsKey($parentId)) { $globals[$parentId] } else { [System.Numerics.Matrix4x4]::Identity }
        $globals[$id] = $locals[$id] * $parentGlobal
        $pending.RemoveAt($index)
        $progress = $true
    }
    if (-not $progress) { throw 'The FBX LimbNode parent links contain a cycle or unresolved parent.' }
}

$children = @{}
foreach ($id in $models.Keys) { $children[[long]$id] = [System.Collections.Generic.List[long]]::new() }
foreach ($id in $models.Keys) {
    $parentId = [long]$parents[[long]$id]
    if ($children.ContainsKey($parentId)) { $children[$parentId].Add([long]$id) }
}

$rows = [System.Collections.Generic.List[object]]::new()
foreach ($id in $models.Keys) {
    $childIds = $children[[long]$id]
    if ($childIds.Count -eq 0) { continue }
    $matrix = [System.Numerics.Matrix4x4]$globals[[long]$id]
    $axis = [System.Numerics.Vector3]::Normalize([System.Numerics.Vector3]::TransformNormal([System.Numerics.Vector3]::UnitY, $matrix))
    $position = [System.Numerics.Vector3]::new($matrix.M41, $matrix.M42, $matrix.M43)
    $bestDot = -1.0
    $bestChild = $null
    foreach ($childId in $childIds) {
        $childMatrix = [System.Numerics.Matrix4x4]$globals[[long]$childId]
        $childPosition = [System.Numerics.Vector3]::new($childMatrix.M41, $childMatrix.M42, $childMatrix.M43)
        $direction = $childPosition - $position
        if ($direction.LengthSquared() -lt 1e-12) { continue }
        $dot = [System.Numerics.Vector3]::Dot($axis, [System.Numerics.Vector3]::Normalize($direction))
        if ($dot -gt $bestDot) { $bestDot = $dot; $bestChild = $models[[long]$childId].Name }
    }
    if ($null -eq $bestChild) { continue }
    $rows.Add([pscustomobject]@{
        Bone = $models[[long]$id].Name
        BestAlignedChild = $bestChild
        Dot = [Math]::Round($bestDot, 6)
        AngleDegrees = [Math]::Round([Math]::Acos([Math]::Clamp($bestDot, -1.0, 1.0)) * 180.0 / [Math]::PI, 3)
    })
}

$aligned = @($rows | Where-Object { $_.Dot -ge 1.0 - $AlignmentTolerance }).Count
$below = @($rows | Where-Object { $_.Dot -lt 1.0 - $AlignmentTolerance })
Write-Output "FBX bone-axis audit: $resolvedPath"
Write-Output "LimbNodes: $($models.Count); bones with non-coincident child joints: $($rows.Count)"
Write-Output "Aligned to a direct child within dot tolerance ${AlignmentTolerance}: $aligned/$($rows.Count)"
if ($below.Count -gt 0) {
    Write-Output 'Largest remaining axis/child angle differences:'
    foreach ($row in @($below | Sort-Object Dot | Select-Object -First 12)) {
        Write-Output ("  {0} -> {1}: dot {2}; {3} degrees" -f $row.Bone, $row.BestAlignedChild, $row.Dot, $row.AngleDegrees)
    }
}
if ($Detailed) {
    Write-Output 'Bone to aligned-child pairs:'
    foreach ($row in @($rows | Sort-Object Bone)) {
        Write-Output ("  {0} -> {1}: dot {2}; {3} degrees" -f $row.Bone, $row.BestAlignedChild, $row.Dot, $row.AngleDegrees)
    }
}
