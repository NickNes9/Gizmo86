namespace Gizmo86.Core.GameRuntime;

public sealed record PcRuntimeSignature(uint Rva, string Hex);

/// <summary>A build-specific contract for health and canteen amounts only.</summary>
public sealed record PcLiveAmountProfile(
    uint CurrentStateRva, uint RequestedStateRva, uint PlayerPointerRva, uint PlayerVtableRva,
    uint HealthCurrentOffset, uint HealthMaximumOffset, uint CanteenPointerRva,
    uint CanteenVtableRva, uint CanteenCurrentOffset, uint CanteenMaximumOffset,
    uint? RequiredImageBase, IReadOnlyList<PcRuntimeSignature> RuntimeSignatures, bool SupportsHudRefresh)
{
    public ulong RequiredImageSize => new[]
    {
        (ulong)CurrentStateRva + 4, (ulong)RequestedStateRva + 4, (ulong)PlayerPointerRva + 4,
        (ulong)PlayerVtableRva + 4, (ulong)CanteenPointerRva + 4, (ulong)CanteenVtableRva + 4
    }.Concat(RuntimeSignatures.Select(signature => (ulong)signature.Rva + (ulong)signature.Hex.Length / 2)).Max();
}

public static class PcLiveAmountProfiles
{
    // The two previously validated retail variants differ only in the LAA header bit.
    private static readonly PcLiveAmountProfile Retail = new(
        0x51062C, 0x510630, 0x517034, 0x47D300, 0x638, 0x634,
        0x4EEC58, 0x46DCB0, 0x78, 0x7C, null, Array.Empty<PcRuntimeSignature>(), true);

    // Static crosswalk of the original file retained in the DaveUltra Ghidra database.
    // This profile does not authorize other live features or native bridge hooks.
    private static readonly PcLiveAmountProfile DaveUltra = Retail with
    {
        RequiredImageBase = 0x400000,
        RuntimeSignatures = Array.AsReadOnly<PcRuntimeSignature>(
        [
            new(0x0AEFF0, "558BEC83EC0C894DFC33C074"),
            new(0x0AF04A, "8B4D08898838060000"),
            new(0x0C1A80, "558BEC51894DFC8B45FC8B803806"),
            new(0x0C1AA0, "558BEC51894DFC8B45FC8B803406"),
            new(0x0E9D54, "8B1534709100"),
            new(0x02CD6B, "8B45F0C700B0DC8600"),
            new(0x45340F, "C70554EC8E00606D5000C70558EC8E0000000000"),
            new(0x47D4D8, "801A4C00F0EF4A00A01A4C00")
        ]),
        SupportsHudRefresh = false
    };

    private static readonly Dictionary<string, PcLiveAmountProfile> ByHash = new(StringComparer.OrdinalIgnoreCase)
    {
        ["1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F"] = Retail,
        ["0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7"] = Retail,
        ["9488B76DB09521080D5C0B7B0DBE681BD070842B9BF671B4C8FD573243C6CBEA"] = DaveUltra
    };

    public static bool TryResolve(string? sha256, out PcLiveAmountProfile? profile)
    {
        profile = null;
        return sha256 is not null && ByHash.TryGetValue(sha256, out profile);
    }
}
