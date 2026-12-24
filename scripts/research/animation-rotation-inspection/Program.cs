using System.Numerics;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;

string data = args[0];
byte[] Load(string archiveName, string entryName)
{
    using var file = File.OpenRead(Path.Combine(data, archiveName));
    var reader = new ArcArchiveReader(file);
    var archive = reader.Read(archiveName);
    var entry = archive.Entries.Single(item => item.Name.Equals(entryName, StringComparison.OrdinalIgnoreCase));
    using var stream = reader.OpenEntry(entry);
    using var buffer = new MemoryStream();
    stream.CopyTo(buffer);
    return buffer.ToArray();
}
string F(Quaternion q) => $"({q.X,7:F3},{q.Y,7:F3},{q.Z,7:F3},{q.W,7:F3})";
var rig = CharacterRigReader.Read(Load("characte.arc", "Harry"));
var targetRig = CharacterRigReader.Read(Load("characte.arc", "StClair"));
foreach (string clipName in new[] { "HarryAnimIdle", "HarryAnimRun" })
{
    var clip = AnimationClipReader.Read(Load("animatio.arc", clipName));
    var channels = AnimationClipChannelDecoder.Decode(clip);
    Console.WriteLine($"[{clipName}]");
    int count = Math.Min(channels.Bones.Count, rig.Bones.Count);
    for (int i = 0; i < count; i++)
    {
        if (channels.Bones[i].Rotation.CompressedTrack is not AnimationQuaternionTrack track || track.Keys.Count < 2)
            continue;
        var first = track.Keys[0];
        var middle = track.Keys[track.Keys.Count / 2];
        var bind = rig.Bones[i].RestRotation;
        CharacterBone? targetBone = targetRig.Bones.FirstOrDefault(candidate =>
            string.Equals(candidate.Name.TrimStart('?'), rig.Bones[i].Name.TrimStart('?'), StringComparison.OrdinalIgnoreCase));
        string targetBind = targetBone is null ? "n/a" : F(targetBone.RestRotation);
        float bindDelta = targetBone is null ? float.NaN :
            360f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(bind),
                Quaternion.Normalize(targetBone.RestRotation))), 0f, 1f)) / MathF.PI;
        Console.WriteLine($"{i,2} {rig.Bones[i].Name,-25} keys={track.Keys.Count,3} bind={F(bind)} targetBind={targetBind} bindDelta={bindDelta,5:F1} first={F(first.Rotation)} mid={F(middle.Rotation)}");
    }
}