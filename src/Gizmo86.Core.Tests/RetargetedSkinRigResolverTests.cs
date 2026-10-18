using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Tests;

public sealed class RetargetedSkinRigResolverTests
{
    [Fact]
    public void ResolvesOriginalPayloadOnlyWhenBothProfileHashesMatch()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"gizmo86-profile-{Guid.NewGuid():N}");
        string profileDirectory = Path.Combine(directory, "_Gizmo86-Humanoid-Retargeting");
        string originalsDirectory = Path.Combine(profileDirectory, "originals");
        Directory.CreateDirectory(originalsDirectory);
        byte[] payload = [1, 2, 3, 4];
        byte[] original = [9, 8, 7, 6];
        string retargetedHash = Convert.ToHexString(SHA256.HashData(payload));
        string originalHash = Convert.ToHexString(SHA256.HashData(original));
        string manifest = JsonSerializer.Serialize(new
        {
            schema = "Gizmo86.HumanoidRigRetarget.v1",
            targetRig = "Harry (player-compatible 76-joint order)",
            models = new[] { new
            {
                name = "stClair", retargetedSha256 = retargetedHash,
                beforeFile = "originals/stClair.bin", beforeSha256 = originalHash
            } }
        });

        try
        {
            File.WriteAllBytes(Path.Combine(originalsDirectory, "stClair.bin"), original);
            File.WriteAllText(Path.Combine(profileDirectory, "manifest.json"), manifest);

            Assert.Equal(original, RetargetedSkinRigResolver.ResolveOriginalModelPayload(directory, "stClair", payload));
            Assert.Null(RetargetedSkinRigResolver.ResolveOriginalModelPayload(directory, "stClair", [1, 2, 3, 5]));
            Assert.Null(RetargetedSkinRigResolver.ResolveOriginalModelPayload(directory, "Harry", payload));

            File.WriteAllBytes(Path.Combine(originalsDirectory, "stClair.bin"), [0, 0, 0, 0]);
            Assert.Null(RetargetedSkinRigResolver.ResolveOriginalModelPayload(directory, "stClair", payload));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
