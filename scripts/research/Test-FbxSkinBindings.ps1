[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Path,

    [ValidateRange(0.0, 0.1)]
    [double]$WeightTolerance = 0.0001,

    [ValidateRange(0.0, 0.1)]
    [double]$MatrixTolerance = 0.00001
)

$ErrorActionPreference = 'Stop'
$resolvedPath = (Resolve-Path -LiteralPath $Path).Path
$text = [System.IO.File]::ReadAllText($resolvedPath)
if (-not $text.StartsWith('; FBX 7.4.0 project file', [StringComparison]::Ordinal)) {
    throw "Expected an ASCII FBX 7.4 file: $resolvedPath"
}

$issues = [System.Collections.Generic.List[string]]::new()
$warnings = [System.Collections.Generic.List[string]]::new()
$geometryVertexCounts = @{}
$geometryPattern = '(?ms)^\s*Geometry:\s*(?<id>\d+),\s*"Geometry::[^"]+",\s*"Mesh"\s*\{.*?^\s*Vertices:\s*\*(?<components>\d+)\s*\{'
foreach ($match in [regex]::Matches($text, $geometryPattern)) {
    $components = [int]$match.Groups['components'].Value
    if (($components % 3) -ne 0) {
        $issues.Add("Geometry $($match.Groups['id'].Value) has a vertex component count not divisible by three.")
        continue
    }
    $geometryVertexCounts[[long]$match.Groups['id'].Value] = [int]($components / 3)
}

$skinPattern = '(?m)^\s*Deformer:\s*(?<id>\d+),\s*"Deformer::Skin_[^"]+",\s*"Skin"\s*\{'
$skinIds = [System.Collections.Generic.HashSet[long]]::new()
foreach ($match in [regex]::Matches($text, $skinPattern)) {
    [void]$skinIds.Add([long]$match.Groups['id'].Value)
}

$clusterPattern = '(?ms)^\s*Deformer:\s*(?<id>\d+),\s*"SubDeformer::(?<bone>[^"]+)",\s*"Cluster"\s*\{(?<body>.*?)^\s*Mode:\s*"Normalize"\s*^\s*\}'
$clusters = @{}
foreach ($match in [regex]::Matches($text, $clusterPattern)) {
    $clusters[[long]$match.Groups['id'].Value] = [pscustomobject]@{
        BoneName = $match.Groups['bone'].Value
        Body = $match.Groups['body'].Value
    }
}

function Read-FbxArray([string]$Body, [string]$Name, [bool]$IntegerValues) {
    $match = [regex]::Match($Body, "(?s)\b${Name}:\s*\*(?<declared>\d+)\s*\{\s*a:\s*(?<values>.*?)\s*\}")
    if (-not $match.Success) { throw "Cluster is missing its $Name array." }
    $pattern = if ($IntegerValues) { '-?\d+' } else { '[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?' }
    $values = @([regex]::Matches($match.Groups['values'].Value, $pattern) | ForEach-Object {
        if ($IntegerValues) { [int]$_.Value } else { [double]::Parse($_.Value, [Globalization.CultureInfo]::InvariantCulture) }
    })
    if ($values.Count -ne [int]$match.Groups['declared'].Value) {
        throw "$Name array declares $($match.Groups['declared'].Value) entries but contains $($values.Count)."
    }
    return ,$values
}

$skinToGeometry = @{}
$geometryToModel = @{}
$clusterToSkin = @{}
$clusterToBone = @{}
$clusterMatrices = @{}
$connectionPattern = '(?m)^\s*C:\s*"OO",\s*(?<from>\d+),\s*(?<to>\d+)\s*$'
foreach ($match in [regex]::Matches($text, $connectionPattern)) {
    $from = [long]$match.Groups['from'].Value
    $to = [long]$match.Groups['to'].Value
    if ($skinIds.Contains($from) -and $geometryVertexCounts.ContainsKey($to)) { $skinToGeometry[$from] = $to }
    if ($geometryVertexCounts.ContainsKey($from) -and -not $skinIds.Contains($from) -and -not $clusters.ContainsKey($from)) { $geometryToModel[$from] = $to }
    if ($clusters.ContainsKey($from) -and $skinIds.Contains($to)) { $clusterToSkin[$from] = $to }
    if ($clusters.ContainsKey($to)) { $clusterToBone[$to] = $from }
}

if ($skinIds.Count -eq 0) { $issues.Add('No Skin deformers were found.') }
foreach ($clusterId in $clusters.Keys) {
    if (-not $clusterToSkin.ContainsKey($clusterId)) { $issues.Add("Cluster $clusterId has no Skin connection.") }
}
$totalClusters = 0
$totalWeightedVertices = 0
$totalUnweightedVertices = 0
$maximumWeightDeviation = 0.0
foreach ($skinId in $skinIds) {
    if (-not $skinToGeometry.ContainsKey($skinId)) {
        $issues.Add("Skin $skinId is not connected to a mesh geometry.")
        continue
    }
    $geometryId = [long]$skinToGeometry[$skinId]
    $vertexCount = [int]$geometryVertexCounts[$geometryId]
    $skinClusters = @($clusterToSkin.Keys | Where-Object { $clusterToSkin[$_] -eq $skinId })
    if ($skinClusters.Count -eq 0) {
        $issues.Add("Skin $skinId has no connected bone clusters.")
        continue
    }

    $weightSums = @{}
    foreach ($clusterId in $skinClusters) {
        $totalClusters++
        if (-not $clusterToBone.ContainsKey($clusterId)) {
            $issues.Add("Cluster $clusterId ($($clusters[$clusterId].BoneName)) has no bone connection.")
        }
        try {
            $indices = Read-FbxArray $clusters[$clusterId].Body 'Indexes' $true
            $weights = Read-FbxArray $clusters[$clusterId].Body 'Weights' $false
            $transform = Read-FbxArray $clusters[$clusterId].Body 'Transform' $false
            $transformLink = Read-FbxArray $clusters[$clusterId].Body 'TransformLink' $false
        } catch {
            $issues.Add("Cluster ${clusterId}: $($_.Exception.Message)")
            continue
        }
        if ($indices.Count -ne $weights.Count) {
            $issues.Add("Cluster $clusterId has $($indices.Count) indexes and $($weights.Count) weights.")
            continue
        }
        if ($transform.Count -ne 16 -or $transformLink.Count -ne 16) {
            $issues.Add("Cluster $clusterId has Transform/TransformLink arrays with $($transform.Count)/$($transformLink.Count) values instead of 16 each.")
        } elseif (@($transform + $transformLink | Where-Object { -not [double]::IsFinite([double]$_) }).Count -gt 0) {
            $issues.Add("Cluster $clusterId contains a non-finite bind matrix value.")
        } else {
            $clusterMatrices[$clusterId] = [pscustomobject]@{ Transform = $transform; TransformLink = $transformLink }
        }
        for ($i = 0; $i -lt $indices.Count; $i++) {
            $vertex = [int]$indices[$i]
            $weight = [double]$weights[$i]
            if ($vertex -lt 0 -or $vertex -ge $vertexCount) {
                $issues.Add("Cluster $clusterId references vertex $vertex outside geometry $geometryId ($vertexCount vertices).")
                continue
            }
            if (-not [double]::IsFinite($weight) -or $weight -lt 0.0 -or $weight -gt (1.0 + $WeightTolerance)) {
                $issues.Add("Cluster $clusterId has invalid weight $weight at vertex $vertex.")
                continue
            }
            if ($weightSums.ContainsKey($vertex)) { $weightSums[$vertex] = [double]$weightSums[$vertex] + $weight }
            else { $weightSums[$vertex] = $weight }
        }
    }

    $totalWeightedVertices += $weightSums.Count
    $unweighted = $vertexCount - $weightSums.Count
    $totalUnweightedVertices += $unweighted
    if ($unweighted -gt 0) { $warnings.Add("Skin $skinId / geometry $geometryId has $unweighted unweighted vertices.") }
    foreach ($vertex in $weightSums.Keys) {
        $deviation = [Math]::Abs([double]$weightSums[$vertex] - 1.0)
        if ($deviation -gt $maximumWeightDeviation) { $maximumWeightDeviation = $deviation }
        if ($deviation -gt $WeightTolerance) {
            $issues.Add("Geometry $geometryId vertex $vertex has summed influence $($weightSums[$vertex]) (tolerance $WeightTolerance).")
        }
    }
}

$poseStart = [regex]::Match($text, '(?m)^\s*Pose:\s*\d+,\s*"Pose::[^"]+",\s*"BindPose"\s*\{')
$connectionsStart = [regex]::Match($text, '(?m)^Connections:\s*\{')
$poseNodeIds = [System.Collections.Generic.HashSet[long]]::new()
$poseMatrices = @{}
$poseNodeCount = 0
$poseMatrixCount = 0
if (-not $poseStart.Success -or -not $connectionsStart.Success -or $connectionsStart.Index -le $poseStart.Index) {
    $issues.Add('A BindPose object was not found before the Connections section.')
} else {
    $pose = $text.Substring($poseStart.Index, $connectionsStart.Index - $poseStart.Index)
    $declared = [regex]::Match($pose, '(?m)^\s*NbPoseNodes:\s*(?<count>\d+)')
    $nodes = [regex]::Matches($pose, '(?m)^\s*Node:\s*(?<id>\d+)\s*$')
    $matrices = [regex]::Matches($pose, '(?ms)^\s*Matrix:\s*\*16\s*\{\s*a:\s*(?<values>.*?)^\s*\}')
    if (-not $declared.Success) { $issues.Add('BindPose has no NbPoseNodes field.') }
    elseif ([int]$declared.Groups['count'].Value -ne $nodes.Count) { $issues.Add('BindPose NbPoseNodes does not match its Node entries.') }
    $poseNodeCount = $nodes.Count
    foreach ($node in $nodes) {
        $id = [long]$node.Groups['id'].Value
        if (-not $poseNodeIds.Add($id)) { $issues.Add("BindPose repeats node $id.") }
    }
    $poseMatrixCount = $matrices.Count
    if ($poseMatrixCount -ne $nodes.Count) { $issues.Add('BindPose node and matrix counts differ.') }
    for ($i = 0; $i -lt [Math]::Min($nodes.Count, $matrices.Count); $i++) {
        $matrix = $matrices[$i]
        $values = [regex]::Matches($matrix.Groups['values'].Value, '[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?')
        if ($values.Count -ne 16) {
            $issues.Add("BindPose contains a matrix with $($values.Count) values instead of 16.")
            continue
        }
        $poseMatrices[[long]$nodes[$i].Groups['id'].Value] = @($values | ForEach-Object {
            [double]::Parse($_.Value, [Globalization.CultureInfo]::InvariantCulture)
        })
    }
    foreach ($geometryId in @($skinToGeometry.Values | Select-Object -Unique)) {
        if (-not $geometryToModel.ContainsKey($geometryId)) {
            $issues.Add("Skinned geometry $geometryId has no model-node connection.")
            continue
        }
        $modelId = [long]$geometryToModel[$geometryId]
        if (-not $poseNodeIds.Contains($modelId)) { $issues.Add("BindPose omits skinned mesh model node $modelId (geometry $geometryId).") }
    }
    foreach ($boneId in $clusterToBone.Values) {
        if (-not $poseNodeIds.Contains([long]$boneId)) { $issues.Add("BindPose omits cluster link node $boneId.") }
    }
    foreach ($clusterId in $clusterMatrices.Keys) {
        $skinId = [long]$clusterToSkin[$clusterId]
        $geometryId = [long]$skinToGeometry[$skinId]
        $meshModelId = [long]$geometryToModel[$geometryId]
        $boneModelId = [long]$clusterToBone[$clusterId]
        foreach ($pair in @(
            [pscustomobject]@{ Label = 'Transform'; Cluster = $clusterMatrices[$clusterId].Transform; Pose = $poseMatrices[$meshModelId] },
            [pscustomobject]@{ Label = 'TransformLink'; Cluster = $clusterMatrices[$clusterId].TransformLink; Pose = $poseMatrices[$boneModelId] }
        )) {
            if ($null -eq $pair.Pose) {
                $issues.Add("Cluster $clusterId $($pair.Label) has no matching BindPose matrix.")
                continue
            }
            $maxDifference = 0.0
            for ($i = 0; $i -lt 16; $i++) {
                $difference = [Math]::Abs([double]$pair.Cluster[$i] - [double]$pair.Pose[$i])
                if ($difference -gt $maxDifference) { $maxDifference = $difference }
            }
            if ($maxDifference -gt $MatrixTolerance) {
                $issues.Add("Cluster $clusterId $($pair.Label) differs from its BindPose matrix by $maxDifference (tolerance $MatrixTolerance).")
            }
        }
    }
}

Write-Output "FBX skin audit: $resolvedPath"
Write-Output "Geometries: $($geometryVertexCounts.Count); Skin deformers: $($skinIds.Count); clusters: $totalClusters; BindPose nodes/matrices: $poseNodeCount/$poseMatrixCount"
Write-Output "Weighted vertices: $totalWeightedVertices; unweighted vertices: $totalUnweightedVertices; maximum influence-sum deviation: $($maximumWeightDeviation.ToString('G8', [Globalization.CultureInfo]::InvariantCulture))"
foreach ($warning in $warnings) { Write-Warning $warning }
if ($issues.Count -gt 0) {
    foreach ($issue in $issues) { Write-Error $issue -ErrorAction Continue }
    exit 2
}
Write-Output 'Structural skin weights and bind-pose links are internally consistent.'
