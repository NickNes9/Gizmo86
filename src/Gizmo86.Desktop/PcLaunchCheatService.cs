using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using Gizmo86.Core.Archives;
using Gizmo86.Core.GameSettings;
using Gizmo86.Core.Models;

namespace Gizmo86.Desktop.ViewModels;

internal sealed record PcLaunchCheatSelection(
    string Character,
    string Speed,
    int SpeedPercent,
    string ObjectGravity,
    bool BottomlessCanteen,
    bool Hyperpunch,

    bool Pitfall1,
    bool Pitfall2)
{
    public int SelectedCount =>
        (Character is "None" or "Pitfall Harry" ? 0 : 1) +
        (SpeedPercent == 100 ? 0 : 1) +
        (ObjectGravity == "Normal" ? 0 : 1) +
        (BottomlessCanteen ? 1 : 0) +
        (Hyperpunch ? 1 : 0) +

        (Pitfall1 ? 1 : 0) +
        (Pitfall2 ? 1 : 0);
}

/// <summary>
/// Applies independent launch cheat flags confirmed by the 2026-10-14 PC capture. Stink Bomb ownership is managed by live inventory operations.
/// Memory Watch, which remains query/read-only. The exact executable fingerprint is required.
/// </summary>
internal static partial class PcLaunchCheatService
{
    private static readonly HashSet<string> ConfirmedExecutableSha256s = new(StringComparer.OrdinalIgnoreCase)
    {
        "1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F",
        "0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7"
    };
    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint CurrentLifecycleStateRva = 0x0051062C;
    private const uint RequestedLifecycleStateRva = 0x00510630;
    private const uint InitializedLifecycleState = 0x2C;
    // Avasam's PC LiveSplit script identifies preferred VA 0x00523735 as the
    // loading flag. Read it only for the exact fingerprints verified above.
    private const uint AutosplitterLoadingFlagRva = 0x00123735;
    private const uint SpeedMultiplierRva = 0x004F1E98;
    private const uint PlayerActorPointerRva = 0x00517034;
    private const uint PlayerActorVtableRva = 0x0047D300;
    private const uint PlayerResourceVtableRva = 0x004A5B4C;
    private const uint PlayerResourcePointerOffset = 0x1B4;
    private const uint PlayerResourceKeyOffset = 0x0C;
    private const uint PlayerWorldPointerOffset = 0x0C;
    private const uint PlayerPositionOffset = 0x320;
    // Derived from archived EICharacter layout: m_transformMatrix is asserted at +0x160,
    // placing the preceding m_rotationEuler candidate at +0x140. Live correlation is pending.
    private const uint PlayerRotationEulerOffset = 0x140;
    private const uint PlayerTransformOffset = 0x160;
    private const uint LevelResourceCrcOffset = 0x0C;
    private const uint LevelVtableRva = 0x004A5D08;
    private const uint MaxPlausibleWorldCoordinate = 1_000_000;

    private static readonly CheatFlag[] Flags =
    [
        new("Nicole", 0x0050DA18, IsNicoleSelection),
        new("Native Outfit", 0x0050DA19, selection => selection.Character == "Native Athlete"),
        new("No Gravity Objects", 0x0050DA1A, selection => selection.ObjectGravity == "No Gravity Objects"),
        new("Low Gravity Objects", 0x0050DA1B, selection => selection.ObjectGravity == "Low Gravity Objects"),
        new("Global Slow Motion", 0x0050DA1C, selection => selection.SpeedPercent == 50),
        new("Global Super Slow Motion", 0x0050DA1D, selection => selection.SpeedPercent == 33),
        new("Global Fast Motion", 0x0050DA1E, selection => selection.SpeedPercent == 150),
        new("Old School Harry", 0x0050DA1F, selection => selection.Character == "Old School Harry"),
        new("Pitfall 1 emulator", 0x0050DA20, selection => selection.Pitfall1),
        new("Pitfall 2 emulator", 0x0050DA21, selection => selection.Pitfall2),

        new("Bottomless Canteen", 0x0050DA23, selection => selection.BottomlessCanteen),
        new("Hyperpunch", 0x0050DA24, selection => selection.Hyperpunch)
    ];

    private static readonly IReadOnlyDictionary<uint, string> CharacterResourceNames = new Dictionary<uint, string>
    {
        [0xC9252A08] = "Pitfall Harry",
        [0x7BBEDDE3] = "Nicole",
        [0x182A7689] = "Native Athlete",
        [0xBF8D2C68] = "Old School Harry",
        [0xC51DB329] = "Harry Super (invisible; resource issue)",
        [0x94DB2F98] = "Harry Snow Gear",
        [0xC140A75E] = "Nicole Stage 1 (retarget test)",
        [0xFD2D7939] = "Nicole Stage 2 (retarget test)",
        [0x8A2A49AF] = "Nicole Stage 3 (retarget test)",
        [0x83C118D3] = "Nicole Stage 5 (retarget test)",
        [0xFA40BD20] = "Nicole Stage 6 (retarget test)",
        [0x68706640] = "Nicole Snow Gear (retarget test)",
        [0xE27FA508] = "Leech (retarget test)",
        [0x712CB2E9] = "Mole (retarget test)",
        [0xEA2B4CFC] = "Native Chief (retarget test)",
        [0xB6973A6F] = "Pusca (retarget test)",
        [0x46E863CA] = "Renegade Native (retarget test)",
        [0x4D0ADF40] = "Shaman (retarget test)",
        [0xBF755D88] = "Spinja (retarget test)",
        [0x57966E68] = "Henchman (retarget test)",
        [0xCE27FEF9] = "Explorer 1 (retarget test)",
        [0x7DA47CF2] = "Explorer 2 (retarget test)",
        [0x0AA34C64] = "Explorer 3 (retarget test)",
        [0x8A0B3E7A] = "Bush Ninja (retarget test)",
        [0xF849ACBA] = "Renegade Bush Ninja (retarget test)",
        [0x035980CA] = "StClaire (retarget test)",
        [0x05C04BDC] = "Generic Native (retarget test)",
        [0x8874E1AE] = "Bittenbinder (retarget test)",
        [0x7A4A9DE2] = "Graham (retarget test)",
        [0x0954D8DF] = "Micah (Nicole player path; retarget test)",
        [0xBA009D9A] = "Kevin McCallister - Dead Model (static; no rig)"
    };

    private static readonly HashSet<string> ExperimentalCharacterChoices = new(StringComparer.Ordinal)
    {
        "Nicole Stage 1 (retarget test)", "Nicole Stage 2 (retarget test)",
        "Nicole Stage 3 (retarget test)", "Nicole Stage 5 (retarget test)", "Nicole Stage 6 (retarget test)",
        "Nicole Snow Gear (retarget test)", "Leech (retarget test)", "Mole (retarget test)",
        "Native Chief (retarget test)", "Pusca (retarget test)", "Renegade Native (retarget test)",
        "Shaman (retarget test)", "Spinja (retarget test)", "Henchman (retarget test)",
        "Explorer 1 (retarget test)", "Explorer 2 (retarget test)", "Explorer 3 (retarget test)",
        "Bush Ninja (retarget test)", "Renegade Bush Ninja (retarget test)", "StClaire (retarget test)",
        "Generic Native (retarget test)", "Bittenbinder (retarget test)", "Graham (retarget test)",
        "Micah (Nicole player path; retarget test)"
    };

    private static readonly HashSet<string> CharacterChoicesAwaitingModelImport = new(StringComparer.Ordinal)
    {
        "SnowBowler (model import needed)"
    };

    private static readonly HashSet<string> CharacterChoicesBlockedForKnownIssue = new(StringComparer.Ordinal)
    {
        "Harry Super (invisible; resource issue)"
    };

    private static readonly HashSet<string> CharacterChoicesBlockedAsStaticMesh = new(StringComparer.Ordinal)
    {
        "Kevin McCallister - Dead Model (static; no rig)"
    };

    // StClair keeps its original 61-joint skin palette. The runtime bridge binds its native
    // ERCharacter rig and maps Harry's 76-joint animation pose onto it.
    private static readonly IReadOnlyDictionary<uint, (string ModelName, string Sha256)> NativeRigModelEntries =
        new Dictionary<uint, (string, string)>
        {
            [0x035980CA] = ("stClair", "1A16CEF435D7DE9A9768895B4F3650C75D6651A92A1F22261FA517418946A841")
        };

    // Original mesh fingerprints from the disposable profile manifest. Managed roster entries
    // keep their native skin palettes in models.arc and use the matching rig in characte.arc.
    private static readonly IReadOnlyDictionary<uint, (string ModelName, string Sha256)> ManagedNativeRenderRigModelEntries =
        new Dictionary<uint, (string, string)>
        {
            [0xC140A75E] = ("nichole", "1BFD2669EDAFDE17A1AE1EBD3F4404EC7F44522156A25056324EDA28E9CC8FFD"),
            [0xFD2D7939] = ("nichole_stage2", "41CC051DB91D369C65F300AC9408151C2633A549C4347A023480098D89169833"),
            [0x8A2A49AF] = ("nichole_stage3", "C64F4E72443C2520EEEA556A295FAFC9DB9CC32222C6357B187F697A8AA4F900"),
            [0x83C118D3] = ("nicole_stage5", "D00FC3147B3C4B04AE942C09BA4FFF89DCC0A1363F088DF149FEFA6A27E927C2"),
            [0xFA40BD20] = ("nichole_stage6", "5D5B0977F4371A12907A150AFF48EFF53E70841FE2B7F2D2546EB35342039F57"),
            [0x68706640] = ("nichole_snowgear", "A48BBF720C4FA2FC8558B27F0FCA557147D91F7A34772755F20AFD868626DA78"),
            [0xE27FA508] = ("leechmodel", "66A50CFAC42F652D4C6D22507B6C8F267679205ED0C9E40F75946D5A5495E5F9"),
            [0x712CB2E9] = ("themole", "20880AB5A532EE74DE1E8DB65D6346F63D090B1F0CC2DD8C54EAEB4EEFAB0E88"),
            [0xEA2B4CFC] = ("chief", "21D3CABA6C1AE18077717BB28CB761BF10CBB2CC7E3785857567BD0EF675E9C3"),
            [0xB6973A6F] = ("pusca", "59B40873A56D011332794E2EED2BD27E452534A2C64F8EC0508361252D02A2A6"),
            [0x46E863CA] = ("renegadenative", "84F5DF69E17796A4082ED3D2FDD3B267CF7F2DA38697026188FE1296C9EDBC53"),
            [0x4D0ADF40] = ("ShamanModel", "B52ECC845EDD3E8B2C9ED9F2B793ECC688826113AF8736F3691B7D2332237D6F"),
            [0xBF755D88] = ("spinjamodel", "D5D184226EB575EEDA3964AD290B68CD5CC83627003E7BB2F0EEFF00ADCF8D1D"),
            [0x57966E68] = ("henchmanmodel", "57D6AB3E062A007BA740AD64A8A623CA5A02B66D46231C5D2ED523E58C93F1DC"),
            [0xCE27FEF9] = ("ExplorerModel", "A8CC68A50665FD7E837B70BD54CA6E74ED459B12F11F5DA811E0711D14301DEF"),
            [0x7DA47CF2] = ("explorermodel_type2", "1F2BC823B2C2E630DCA0A08D95792FBACD0EDC5EDF0AE706E234FBD3D8657BB1"),
            [0x0AA34C64] = ("explorermodel_type3", "2E22C136E234B1729FB34AE55AD5A6068CFA33F03E0385DC3AC91B0D7BF62E4C"),
            [0x8A0B3E7A] = ("bushninja", "498ED4E66494F47DB711527E1AFA6376E90ED3EEFC88D8580AE7A1E63576BCFF"),
            [0xF849ACBA] = ("renegadebushninja", "06775B5E28CF0758EB1D1EBDB911AF6CA5B3792AE53E00405F9A8C3D8D9A981C"),
            [0x05C04BDC] = ("genericnative", "4734953CD83BE3B4EC430F4CB20686A4A96A53364A45B3ABB3F96982007AE721"),
            [0x8874E1AE] = ("bernardmodel", "8D1DB1FA60BF8402F2150AF78648AA1A0244883AC6337C1537CB8725AE3A151E"),
            [0x0954D8DF] = ("micay", "2678ADBAB5DD38A9C7FADDD9018559F28D14504BB9B2496B972056AF821110E1"),
            [0x7A4A9DE2] = ("Pilot", "8855B78241ECE57D1518586BEDE12560DAE0C7CEFD7BB4601023F12D87B044B6")
        };

    // Exact characte.arc entry names recorded by the rig catalog for each managed model.
    private static readonly IReadOnlyDictionary<uint, string> ManagedNativeRigEntryNames =
        new Dictionary<uint, string>
        {
            [0xC140A75E] = "Nichole",
            [0xFD2D7939] = "nichole_stage2",
            [0x8A2A49AF] = "Nichole",
            [0x83C118D3] = "Nichole",
            [0xFA40BD20] = "Nichole",
            [0x68706640] = "Nichole",
            [0xE27FA508] = "LeechModel",
            [0x712CB2E9] = "themole",
            [0xEA2B4CFC] = "chief",
            [0xB6973A6F] = "Pusca",
            [0x46E863CA] = "renegadenative",
            [0x4D0ADF40] = "Shaman",
            [0xBF755D88] = "SpinjaModel",
            [0x57966E68] = "henchmanmodel",
            [0xCE27FEF9] = "Explorer",
            [0x7DA47CF2] = "explorer2",
            [0x0AA34C64] = "explorer3",
            [0x8A0B3E7A] = "bushninja",
            [0xF849ACBA] = "renegadebushninja",
            [0x05C04BDC] = "native_gen",
            [0x8874E1AE] = "bernard",
            [0x0954D8DF] = "micay",
            [0x7A4A9DE2] = "Pilot"
        };

    private static readonly IReadOnlyDictionary<string, uint> CharacterResourceKeys =
        CharacterResourceNames.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

    // The Cheats page preview reads the same resource-to-model choice used by live swaps. Keep
    // this deliberately exact: an unknown choice must show as unavailable rather than previewing
    // Harry and implying that the selected character resolved correctly.
    internal static bool TryGetPreviewModelEntryName(string character, out string modelEntryName)
    {
        modelEntryName = string.Empty;
        if (!CharacterResourceKeys.TryGetValue(character, out uint resourceKey)) return false;
        if (ManagedNativeRenderRigModelEntries.TryGetValue(resourceKey, out var managedNative))
        {
            modelEntryName = managedNative.ModelName;
            return true;
        }
        if (NativeRigModelEntries.TryGetValue(resourceKey, out var native))
        {
            modelEntryName = native.ModelName;
            return true;
        }

        modelEntryName = resourceKey switch
        {
            0xC9252A08 => "harrymodel",
            0x7BBEDDE3 => "nichole",
            0x182A7689 => "nativeathletemodel",
            0xBF8D2C68 => "harrymodel_original",
            0xC51DB329 => "harrymodel_super",
            0x94DB2F98 => "harrymodel_snowgear",
            _ => string.Empty
        };
        return modelEntryName.Length > 0;
    }

    private static readonly HashSet<uint> NicoleResourceKeys =
    [
        0x7BBEDDE3, 0xC140A75E, 0xFD2D7939, 0x8A2A49AF, 0x83C118D3, 0xFA40BD20, 0x68706640,
        0x0954D8DF // Micah looked good in the user's test and should recreate through Nicole's player path.
    ];
    private static readonly ConcurrentDictionary<string, CachedExecutableHash> ExecutableHashCache = new(StringComparer.OrdinalIgnoreCase);

    internal static IReadOnlyList<string> SelectableCharacterNames => CharacterResourceNames.Values
        .Where(name => !CharacterChoicesBlockedForKnownIssue.Contains(name) &&
            !CharacterChoicesBlockedAsStaticMesh.Contains(name) && !CharacterChoicesAwaitingModelImport.Contains(name))
        .ToArray();

    internal static Task<PcActiveCharacterSnapshot?> ReadActiveCharacterAsync(int processId,
        string expectedExecutablePath) => Task.Run(() => ReadActiveCharacter(processId, expectedExecutablePath));

    internal static Task<PcRuntimeTelemetryResult> ReadRuntimeTelemetryAsync(int processId,
        string expectedExecutablePath) => Task.Run(() => ReadRuntimeTelemetry(processId, expectedExecutablePath));

    private static PcRuntimeTelemetryResult ReadRuntimeTelemetry(int processId, string expectedExecutablePath)
    {
        byte? observedIdolCount = null;
        bool? isLoading = null;
        bool inFrontEnd = false;
        uint mapWorldCrc = 0;
        PcRuntimeTelemetryResult Failed(string message) =>
            new(false, message, ObservedIdolCount: observedIdolCount, InFrontEnd: inFrontEnd,
                MapWorldCrc: mapWorldCrc, IsLoading: isLoading);

        if (!OperatingSystem.IsWindows())
            return Failed("Runtime telemetry is supported only on Windows.");

        try
        {
            using Process process = Process.GetProcessById(processId);
            if (process.HasExited) return Failed("Pitfall has exited.");
            process.Refresh();
            ProcessModule? module = process.MainModule;
            if (module is null || !string.Equals(Path.GetFullPath(module.FileName),
                    Path.GetFullPath(expectedExecutablePath), StringComparison.OrdinalIgnoreCase) ||
                !HasConfirmedExecutableFile(module.FileName))
                return Failed("Runtime telemetry was not read because the running process is not the selected, verified Pitfall build.");

            if (module.ModuleMemorySize <= Math.Max(PlayerActorPointerRva,
                    Math.Max(RequestedLifecycleStateRva, LevelVtableRva)))
                return Failed("Runtime telemetry was not read because the executable memory layout did not match the supported build.");

            using SafeProcessHandle handle = OpenProcess(ProcessQueryInformation | ProcessVmRead,
                false, checked((uint)processId));
            if (handle.IsInvalid)
                return Failed($"Windows denied read-only Pitfall telemetry access (error {Marshal.GetLastWin32Error()}).");

            IntPtr moduleBase = module.BaseAddress;
            // The community script uses the preferred absolute VA 0x00523735.
            // Its RVA is accepted only at the expected image base, and only a
            // canonical bool value is exposed to the timer.
            if (moduleBase.ToInt64() == 0x00400000 && module.ModuleMemorySize > AutosplitterLoadingFlagRva &&
                TryReadByte(handle, AddRva(moduleBase, AutosplitterLoadingFlagRva), out byte loadingValue) &&
                loadingValue <= 1)
                isLoading = loadingValue != 0;
            // EGame_CreateGame's owner slot and EFrontEndGame constructor vtable.
            inFrontEnd = TryReadUInt32(handle, AddRva(moduleBase, 0x510580), out uint game) &&
                IsPlausibleRuntimePointer(game) &&
                TryReadUInt32(handle, new IntPtr(game), out uint gameType) &&
                gameType == (uint)(moduleBase.ToInt64() + 0x477444);
            // The idol counter has a global pointer chain and remains useful when the
            // player actor/level telemetry is temporarily unavailable during transitions.
            observedIdolCount = PcLiveResourceAmountService.ReadIdolCountSnapshot(handle, moduleBase);
            if (!TryReadUInt32(handle, AddRva(moduleBase, CurrentLifecycleStateRva), out uint currentState) ||
                !TryReadUInt32(handle, AddRva(moduleBase, RequestedLifecycleStateRva), out uint requestedState) ||
                currentState != InitializedLifecycleState || requestedState != InitializedLifecycleState)
                return Failed("Pitfall is not in initialized gameplay; no runtime telemetry was read.");

            // The opening fight can have a loaded world without a normal
            // Harry resource. Read the same controller link as Global_GetWorld.
            IntPtr worldOwner = AddRva(moduleBase, 0x517028);
            if (TryReadUInt32(handle, AddAddress(worldOwner, 0x60), out uint ownerLevel) && ownerLevel != 0 &&
                TryReadUInt32(handle, AddAddress(worldOwner, 4), out uint controller) && IsPlausibleRuntimePointer(controller) &&
                TryReadUInt32(handle, new IntPtr(controller), out uint activeWorld) && IsPlausibleRuntimePointer(activeWorld) &&
                TryReadUInt32(handle, new IntPtr(activeWorld), out uint activeWorldType) &&
                activeWorldType == (uint)(moduleBase.ToInt64() + LevelVtableRva) &&
                TryReadUInt32(handle, AddAddress(new IntPtr(activeWorld), LevelResourceCrcOffset), out uint checkedLevel) &&
                checkedLevel == ownerLevel)
                mapWorldCrc = ownerLevel;

            if (!TryReadActiveCharacter(handle, moduleBase, out ActiveCharacter? active, out string? actorError) ||
                active is null)
                return Failed($"The guarded player actor is unavailable: {actorError ?? "no active player"}");

            IntPtr actor = new(active.ActorAddress);
            if (!TryReadUInt32(handle, AddAddress(actor, PlayerWorldPointerOffset), out uint worldAddress) ||
                !IsPlausibleRuntimePointer(worldAddress))
                return Failed("The player actor's current-world pointer was not readable or plausible.");

            IntPtr world = new(worldAddress);
            uint expectedLevelVtable = unchecked((uint)(moduleBase.ToInt64() + LevelVtableRva));
            if (!TryReadUInt32(handle, world, out uint worldVtable) || worldVtable != expectedLevelVtable ||
                !TryReadUInt32(handle, AddAddress(world, LevelResourceCrcOffset), out uint levelCrc) || levelCrc == 0)
                return Failed("The player world pointer did not match the verified ERLevel resource layout.");

            IntPtr position = AddAddress(actor, PlayerPositionOffset);
            if (!TryReadSingle(handle, position, out float x) ||
                !TryReadSingle(handle, AddAddress(position, sizeof(float)), out float y) ||
                !TryReadSingle(handle, AddAddress(position, sizeof(float) * 2), out float z) ||
                !TryReadSingle(handle, AddAddress(position, sizeof(float) * 3), out float w) ||
                !IsPlausibleWorldVector(x, y, z, w))
                return Failed("The player-position field did not contain a finite, plausible Vector4f.");

            float? rotationEulerX = null;
            float? rotationEulerY = null;
            float? rotationEulerZ = null;
            IntPtr rotationEuler = AddAddress(actor, PlayerRotationEulerOffset);
            if (TryReadSingle(handle, rotationEuler, out float rx) &&
                TryReadSingle(handle, AddAddress(rotationEuler, sizeof(float)), out float ry) &&
                TryReadSingle(handle, AddAddress(rotationEuler, sizeof(float) * 2), out float rz) &&
                float.IsFinite(rx) && float.IsFinite(ry) && float.IsFinite(rz) &&
                MathF.Abs(rx) <= 10_000.0F && MathF.Abs(ry) <= 10_000.0F && MathF.Abs(rz) <= 10_000.0F)
            {
                rotationEulerX = rx;
                rotationEulerY = ry;
                rotationEulerZ = rz;
            }

            float? headingRadians = ReadPlayerHeading(handle, actor);
            var playerState = ReadPlayerState(handle, moduleBase, actor);
            if (!TryReadActiveCharacter(handle, moduleBase, out ActiveCharacter? after, out _) ||
                after is null || after.ActorAddress != active.ActorAddress ||
                !TryReadUInt32(handle, AddAddress(actor, PlayerWorldPointerOffset), out uint worldAfter) ||
                worldAfter != worldAddress ||
                !TryReadUInt32(handle, AddRva(moduleBase, CurrentLifecycleStateRva), out currentState) ||
                !TryReadUInt32(handle, AddRva(moduleBase, RequestedLifecycleStateRva), out requestedState) ||
                currentState != InitializedLifecycleState || requestedState != InitializedLifecycleState)
                return Failed("The player or level changed while telemetry was being read; retry after the transition settles.");

            PcLiveHealthSnapshot? observedHealth = PcLiveResourceAmountService.ReadHealthSnapshot(handle, moduleBase);
            var telemetry = new PcRuntimeTelemetrySnapshot($"0x{levelCrc:X8}", levelCrc,
                x, y, z, w, active.Name, observedIdolCount, observedHealth,
                rotationEulerX, rotationEulerY, rotationEulerZ, playerState.Index, playerState.Name,
                headingRadians);
            return new(true,
                "Read-only runtime snapshot. CurrentLevel is the guarded ERLevel resource CRC; XYZ uses the preserved EIPlayer layout and still needs an in-game coordinate comparison.",
                telemetry, observedIdolCount, InFrontEnd: inFrontEnd, MapWorldCrc: levelCrc, IsLoading: isLoading);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception or
                                      IOException or UnauthorizedAccessException or System.Security.SecurityException or
                                      NotSupportedException)
        {
            return Failed($"Could not read Pitfall runtime telemetry: {error.Message}");
        }
    }

    public static Task<string> ApplyAfterLaunchAsync(Process process, string expectedExecutablePath,
        PcLaunchCheatSelection selection) =>
        Task.Run(() => ApplyAfterLaunch(process, expectedExecutablePath, selection));

    public static Task<string> ApplyLiveCheatsAsync(int processId, string expectedExecutablePath,
        string expectedShimPath, PcLaunchCheatSelection selection, int stClaireMotionPercent = 100,
        bool speedOnly = false, bool gravityOnly = false) =>
        Task.Run(() => ApplyLiveCheats(processId, expectedExecutablePath, expectedShimPath, selection,
            stClaireMotionPercent, speedOnly, gravityOnly));

    private static PcActiveCharacterSnapshot? ReadActiveCharacter(int processId, string expectedExecutablePath)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using Process process = Process.GetProcessById(processId);
            if (process.HasExited) return null;
            process.Refresh();
            ProcessModule? module = process.MainModule;
            if (module is null || !string.Equals(Path.GetFullPath(module.FileName),
                    Path.GetFullPath(expectedExecutablePath), StringComparison.OrdinalIgnoreCase) ||
                !HasConfirmedExecutableFile(module.FileName) ||
                module.ModuleMemorySize <= Math.Max(PlayerActorPointerRva, RequestedLifecycleStateRva))
                return null;

            using SafeProcessHandle handle = OpenProcess(ProcessQueryInformation | ProcessVmRead,
                false, checked((uint)processId));
            if (handle.IsInvalid) return null;

            IntPtr moduleBase = module.BaseAddress;
            if (!TryReadUInt32(handle, AddRva(moduleBase, CurrentLifecycleStateRva), out uint currentState) ||
                !TryReadUInt32(handle, AddRva(moduleBase, RequestedLifecycleStateRva), out uint requestedState) ||
                currentState != InitializedLifecycleState || requestedState != InitializedLifecycleState ||
                !TryReadActiveCharacter(handle, moduleBase, out ActiveCharacter? active, out _) || active is null)
                return null;

            return new PcActiveCharacterSnapshot(processId, active.ActorAddress, active.ResourceAddress,
                active.ResourceKey, active.Name);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception or
                                      IOException or UnauthorizedAccessException or System.Security.SecurityException or
                                      NotSupportedException)
        {
            return null;
        }
    }

    private static bool HasConfirmedExecutableFile(string path)
    {
        FileInfo file = new(path);
        file.Refresh();
        if (!file.Exists) return false;
        string fullPath = Path.GetFullPath(path);
        long length = file.Length;
        long lastWriteTicks = file.LastWriteTimeUtc.Ticks;
        if (ExecutableHashCache.TryGetValue(fullPath, out CachedExecutableHash? cached) &&
            cached.Length == length && cached.LastWriteTicks == lastWriteTicks)
            return cached.IsConfirmed;

        using FileStream executable = new(fullPath, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        string hash = Convert.ToHexString(SHA256.HashData(executable));
        bool confirmed = IsConfirmedExecutableHash(hash);
        ExecutableHashCache[fullPath] = new CachedExecutableHash(length, lastWriteTicks, confirmed);
        return confirmed;
    }

    private static string ApplyLiveCheats(int processId, string expectedExecutablePath,
        string expectedShimPath, PcLaunchCheatSelection selection, int stClaireMotionPercent,
        bool speedOnly = false, bool gravityOnly = false)
    {
        if (!OperatingSystem.IsWindows())
            return "Live cheat changes are supported only on Windows.";
        if (selection.SpeedPercent is < 10 or > 700)
            return "Speed must be between 10% and 700%.";
        if (selection.ObjectGravity is not ("Normal" or "Low Gravity Objects" or "No Gravity Objects"))
            return "Object gravity must be Normal, Low Gravity Objects, or No Gravity Objects.";

        using Process process = Process.GetProcessById(processId);
        if (process.HasExited)
            return "Pitfall has exited; no cheat flags were changed.";

        ProcessModule? module;
        try
        {
            process.Refresh();
            module = process.MainModule;
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception)
        {
            return $"Gizmo could not inspect the running Pitfall process: {error.Message}";
        }

        if (module is null || !string.Equals(Path.GetFullPath(module.FileName), Path.GetFullPath(expectedExecutablePath), StringComparison.OrdinalIgnoreCase))
            return "No cheat flags were changed because the running process is not the selected Pitfall installation.";

        string hash;
        try
        {
            using FileStream executable = new(module.FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            hash = Convert.ToHexString(SHA256.HashData(executable));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return $"Gizmo could not verify the running game build: {error.Message}";
        }

        if (!IsConfirmedExecutableHash(hash))
            return "No cheat flags were changed because this executable build has not been verified.";

        string? characterChoiceError = speedOnly || gravityOnly ? null : ValidateCharacterChoice(selection.Character, expectedExecutablePath);
        if (characterChoiceError is not null) return characterChoiceError;

        uint largestRva = Math.Max(Math.Max(PlayerActorPointerRva, RequestedLifecycleStateRva), SpeedMultiplierRva);
        if (module.ModuleMemorySize <= largestRva)
            return "No cheat flags were changed because the running game's memory layout did not match the verified build.";

        uint access = ProcessQueryInformation | ProcessVmOperation | ProcessVmRead | ProcessVmWrite;
        using SafeProcessHandle handle = OpenProcess(access, false, checked((uint)process.Id));
        if (handle.IsInvalid)
            return $"Windows denied live cheat access (error {Marshal.GetLastWin32Error()}); no flags were changed.";

        IntPtr moduleBase = module.BaseAddress;
        if (!WaitForInitializedState(process, handle, moduleBase, TimeSpan.FromSeconds(15)))
            return process.HasExited
                ? "Pitfall exited before the live cheats could be applied."
                : "Pitfall did not reach a stable initialized state; no cheat flags were changed.";

        ActiveCharacter? before = null;
        if (!speedOnly && !gravityOnly && !TryReadActiveCharacter(handle, moduleBase, out before, out string? readError))
            return $"Gizmo could not verify the active player safely: {readError} No cheat flags were changed.";

        byte[] original = new byte[Flags.Length];
        for (int index = 0; index < Flags.Length; index++)
        {
            if (!TryReadByte(handle, AddRva(moduleBase, Flags[index].ModuleRva), out original[index]))
                return $"Gizmo could not read the verified {Flags[index].Name} flag. No cheat flags were changed.";
        }

        // Clear the old gravity mode before setting the other one. The game can
        // sample the bytes between writes, so never deliberately set both.
        var changed = new List<int>();
        IEnumerable<int> writeOrder = Enumerable.Range(0, Flags.Length)
            .Where(index => (!speedOnly || IsSpeedFlag(index)) && (!gravityOnly || IsGravityFlag(index)))
            .OrderBy(index => IsGravityFlag(index) && Flags[index].IsSelected(selection));
        foreach (int index in writeOrder)
        {
            byte desired = Flags[index].IsSelected(selection) ? (byte)1 : (byte)0;
            if (original[index] == desired) continue;
            if (!TryWriteByte(handle, AddRva(moduleBase, Flags[index].ModuleRva), desired))
            {
                RollBackLiveFlags(handle, moduleBase, original, changed);
                return $"Gizmo could not set the {Flags[index].Name} flag. It restored any flags it had changed.";
            }
            changed.Add(index);
        }

        if (!TryVerifyLiveFlags(handle, moduleBase, selection, out string? flagError, speedOnly, gravityOnly))
        {
            RollBackLiveFlags(handle, moduleBase, original, changed);
            return $"{flagError} Gizmo restored the flags it had changed.";
        }

        if (!gravityOnly && !TryWriteSpeedMultiplier(handle, moduleBase, selection.SpeedPercent, out string? speedError))
        {
            RollBackLiveFlags(handle, moduleBase, original, changed);
            return $"{speedError} Gizmo restored the speed flags it had changed.";
        }

        if (speedOnly)
            return $"Applied and verified game speed at {selection.SpeedPercent}% ({selection.SpeedPercent / 100.0:0.##}×).";
        if (gravityOnly)
            return $"Selected {selection.ObjectGravity} and confirmed the setting was written. The PC in-game gravity effect is still experimental.";

        string character = selection.Character;
        int selectedCount = selection.SelectedCount;
        if (!CharacterResourceKeys.TryGetValue(character, out uint requestedCharacterKey))
            return $"Live cheat flags applied and verified ({selectedCount} selected), but choose a supported character before sending a live model request.";

        if (!TryVerifyLiveCharacterHelper(process, expectedExecutablePath, expectedShimPath, out string? helperError))
            return before?.Name == character
                ? $"Live cheat flags applied and verified ({selectedCount} selected). {character} is already active, but its animation retarget helper is unavailable: {helperError}"
                : $"Live cheat flags applied and verified ({selectedCount} selected). Immediate character refresh is unavailable: {helperError} The character choice will apply when the game creates the player again.";

        byte[] retargetPacket;
        try
        {
            retargetPacket = BuildRuntimeRetargetPacket(expectedExecutablePath, requestedCharacterKey,
                stClaireMotionPercent);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                                      ArcFormatException or ArgumentException or OverflowException)
        {
            return $"Live cheat flags applied and verified ({selectedCount} selected), but no character refresh was sent: Gizmo could not build a safe animation profile for {character}. {error.Message}";
        }

        Guid requestId = Guid.NewGuid();
        string gameDirectory = Path.GetDirectoryName(expectedExecutablePath)!;
        string requestStem = $"gizmo86-live-character-{processId}-{requestId:N}";
        string requestPath = Path.Combine(gameDirectory, requestStem + ".request");
        string temporaryPath = requestPath + ".tmp";
        string profilePath = Path.Combine(gameDirectory, requestStem + ".profile");
        string profileTemporaryPath = profilePath + ".tmp";
        string resultPath = Path.Combine(gameDirectory, requestStem + ".result");
        string resultTemporaryPath = resultPath + ".tmp";
        try
        {
            OwnedDisplayPreparation.EnsureOrdinaryPath(requestPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(temporaryPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(profilePath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(profileTemporaryPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(resultPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(resultTemporaryPath);
            byte[] request = System.Text.Encoding.ASCII.GetBytes(
                $"GIZMO86LIVE1\n{requestId:N}\n{CharacterResourceKeys[character]:X8}\n");
            using (FileStream output = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(request);
                output.Flush(flushToDisk: true);
            }
            using (FileStream output = new(profileTemporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(retargetPacket);
                output.Flush(flushToDisk: true);
            }
            File.Move(profileTemporaryPath, profilePath);
            File.Move(temporaryPath, requestPath);

            string? helperResult = null;
            DateTime deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline && !process.HasExited)
            {
                if (File.Exists(resultPath))
                {
                    string[] result = File.ReadAllLines(resultPath);
                    if (result.Length >= 3 && result[0] == "GIZMO86LIVE1" &&
                        Guid.TryParseExact(result[1], "N", out Guid returnedId) && returnedId == requestId)
                    {
                        helperResult = result[2];
                        break;
                    }
                }
                Thread.Sleep(100);
            }

            if (helperResult == "DEFERRED")
                return $"Live cheat flags applied and verified ({selectedCount} selected). No gameplay actor is active, so {character} will apply when one is created.";
            if (helperResult == "PROFILE_REJECTED")
                return $"Live cheat flags applied and verified ({selectedCount} selected), but the game helper rejected the animation profile. The character was not refreshed.";
            if (helperResult == "PROFILE_PENDING")
                return $"Live cheat flags applied and verified ({selectedCount} selected). The animation profile was accepted for {character}; the helper is waiting for the matching live rig. Check the Gizmo game log for an “animation retarget attached to player” entry.";
            if (helperResult != "APPLIED")
                return helperResult is null
                    ? $"Live cheat flags applied and verified ({selectedCount} selected), but the character refresh did not answer in time. The character choice will apply when the game creates the player again."
                    : $"Live cheat flags applied and verified ({selectedCount} selected), but the character refresh safely rejected the active actor. The character choice will apply when the game creates the player again.";

            ActiveCharacter? after = before;
            deadline = DateTime.UtcNow.AddSeconds(3);
            while (DateTime.UtcNow < deadline && !process.HasExited)
            {
                if (!TryReadActiveCharacter(handle, moduleBase, out ActiveCharacter? current, out readError))
                    return $"The game ran its character refresh, but Gizmo could not verify the active resource: {readError}";
                if (!TryVerifyLiveFlags(handle, moduleBase, selection, out flagError))
                    return $"The game ran its character refresh, but {flagError}";
                if (current is not null)
                {
                    after = current;
                    if (current.Name == character)
                        return $"Live cheat flags applied and verified ({selectedCount} selected). The active player resource switched to {character} and is verified.";
                }
                Thread.Sleep(100);
            }

            string afterName = after?.Name ?? "unavailable";
            return $"Live cheat flags applied and verified ({selectedCount} selected). The game accepted the character refresh, but the active resource still reads {afterName}.";
        }
        finally
        {
            TryDeleteFile(temporaryPath);
            TryDeleteFile(profileTemporaryPath);
            TryDeleteFile(profilePath);
            TryDeleteFile(requestPath);
            TryDeleteFile(resultPath);
            TryDeleteFile(resultTemporaryPath);
        }
    }

    internal static string? ValidateCharacterChoice(string character, string expectedExecutablePath)
    {
        if (CharacterChoicesBlockedForKnownIssue.Contains(character))
            return "Harry Super remains disabled: its joint indices already match Harry, so rig remapping cannot fix the invisible model.";
        if (CharacterChoicesBlockedAsStaticMesh.Contains(character))
            return "Kevin McCallister's dead model has no skin-joint references, so it cannot be retargeted as a playable character.";
        if (CharacterChoicesAwaitingModelImport.Contains(character))
            return $"{character.Replace(" (model import needed)", "", StringComparison.Ordinal)} is listed as a humanoid candidate, but its model is not packaged in the PC game data yet.";
        if (!CharacterResourceKeys.TryGetValue(character, out uint resourceKey))
            return "Choose one of the supported character models.";

        if (NativeRigModelEntries.TryGetValue(resourceKey,
                out (string ModelName, string Sha256) nativeModel))
        {
            string? nativeMismatch = VerifyModelEntry(expectedExecutablePath, resourceKey,
                nativeModel.ModelName, nativeModel.Sha256, "original StClair skin palette");
            return nativeMismatch is null ? null :
                $"StClaire needs the original model and skin palette to switch live. {nativeMismatch}";
        }

        if (ManagedNativeRenderRigModelEntries.TryGetValue(resourceKey,
                out (string ModelName, string Sha256) managedNativeModel))
        {
            string? managedMismatch = VerifyModelEntry(expectedExecutablePath, resourceKey,
                managedNativeModel.ModelName, managedNativeModel.Sha256, "original native skin palette");
            return managedMismatch is null ? null :
                $"Live native-rig retargeting for {character} needs its original model and skin palette. {managedMismatch}";
        }

        return ExperimentalCharacterChoices.Contains(character)
            ? $"Live native-rig retargeting for {character} is unavailable because it has no verified original model and rig association."
            : null;
    }

    private static string? VerifyModelEntry(string expectedExecutablePath, uint resourceKey,
        string expectedName, string expectedSha256, string expectedState)
    {
        try
        {
            string gameDirectory = Path.GetDirectoryName(Path.GetFullPath(expectedExecutablePath))!;
            string archivePath = Path.Combine(gameDirectory, "data", "models.arc");
            if (!File.Exists(archivePath)) return "The selected install has no data\\models.arc archive.";

            using FileStream archiveFile = new(archivePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var reader = new ArcArchiveReader(archiveFile);
            ArcArchive archive = reader.Read("models.arc");
            ArcEntry? entry = archive.Entries.FirstOrDefault(candidate => candidate.StoredCrc == resourceKey);
            if (entry is null || !string.Equals(entry.Name, expectedName, StringComparison.OrdinalIgnoreCase))
                return $"The selected install does not contain the expected {expectedName} model entry.";

            using Stream payload = reader.OpenEntry(entry);
            string actualSha256 = Convert.ToHexString(SHA256.HashData(payload));
            if (!string.Equals(actualSha256, expectedSha256, StringComparison.OrdinalIgnoreCase))
                return $"The selected install's {expectedName} model is not in the expected {expectedState} state.";
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or OverflowException or ArcFormatException)
        {
            return $"Gizmo could not verify the {expectedName} model payload in the selected install: {error.Message}";
        }
    }

    private static byte[] BuildRuntimeRetargetPacket(string expectedExecutablePath, uint resourceKey,
        int stClaireMotionPercent)
    {
        if (!ExperimentalCharacterChoices.Contains(CharacterResourceNames.GetValueOrDefault(resourceKey, "")))
            return AnimationRuntimeRetargetPacketBuilder.CreateDisabled(resourceKey);

        string dataDirectory = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(expectedExecutablePath))!, "data");
        string modelArchivePath = Path.Combine(dataDirectory, "models.arc");
        string characterArchivePath = Path.Combine(dataDirectory, "characte.arc");
        if (!File.Exists(modelArchivePath) || !File.Exists(characterArchivePath))
            throw new FileNotFoundException("The selected install needs both models.arc and characte.arc to build an in-game rig profile.");

        bool useLegacyStClairePath = NativeRigModelEntries.TryGetValue(resourceKey,
            out (string ModelName, string Sha256) expectedModel);
        if (!useLegacyStClairePath && !ManagedNativeRenderRigModelEntries.TryGetValue(resourceKey, out expectedModel))
            throw new InvalidDataException("This experimental character has no verified original model-entry association.");

        string? modelMismatch = VerifyModelEntry(expectedExecutablePath, resourceKey,
            expectedModel.ModelName, expectedModel.Sha256,
            useLegacyStClairePath ? "original StClair skin palette" : "original native skin palette");
        if (modelMismatch is not null)
            throw new InvalidDataException(modelMismatch);

        using FileStream modelStream = new(modelArchivePath, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        var modelReader = new ArcArchiveReader(modelStream);
        ArcArchive modelArchive = modelReader.Read("models.arc");
        ArcEntry[] modelEntries = modelArchive.Entries
            .Where(entry => entry.StoredCrc == resourceKey &&
                string.Equals(entry.Name, expectedModel.ModelName, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (modelEntries.Length != 1)
            throw new InvalidDataException($"The selected install does not contain one unique {expectedModel.ModelName} model entry for this character.");

        List<CharacterRigResource> rigResources = ReadCharacterRigs(characterArchivePath);
        List<CharacterRig> rigs = rigResources.Select(resource => resource.Rig).ToList();
        // Nicole variants and Micah are built against Nicole's Harry-compatible player rig.
        // The game may keep Harry's 76-channel pose component active for these live appearance
        // swaps; the native helper accepts that compatible carrier without changing the model rig.
        string sourceName = NicoleResourceKeys.Contains(resourceKey) ? "nichole_AS_HARRY" : "Harry";
        CharacterRig? sourceRig = FindUniqueRig(rigs, sourceName);
        if (sourceRig is null)
            throw new InvalidDataException($"The selected install does not contain one unique {sourceName} animation rig.");

        CharacterRig? targetRig = null;
        CharacterRigResource? managedTargetResource = null;
        if (useLegacyStClairePath)
        {
            CharacterRigAssociation? targetAssociation = CharacterRigAssociationResolver.Resolve(modelEntries[0].Name, rigs);
            if (targetAssociation is null)
                throw new InvalidDataException($"No unique character rig is associated with model entry '{modelEntries[0].Name}'.");
            targetRig = targetAssociation.Rig;
        }
        else
        {
            if (!ManagedNativeRigEntryNames.TryGetValue(resourceKey, out string? rigEntryName))
                throw new InvalidDataException("This managed model has no exact characte.arc rig-entry association.");
            CharacterRigResource[] exactRigEntries = rigResources
                .Where(resource => string.Equals(resource.EntryName, rigEntryName, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (exactRigEntries.Length != 1)
                throw new InvalidDataException($"The selected install does not contain one unique characte.arc '{rigEntryName}' resource for this model.");
            managedTargetResource = exactRigEntries[0];
            targetRig = managedTargetResource.Rig;
        }

        CharacterRig resolvedTargetRig = targetRig ?? throw new InvalidDataException(
            "The selected install does not contain a resolved character rig for this model.");

        if (useLegacyStClairePath)
        {
            if (!string.Equals(sourceRig.Name, "Harry", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(resolvedTargetRig.Name, "StClair", StringComparison.OrdinalIgnoreCase) ||
                sourceRig.Bones.Count != 76 || resolvedTargetRig.Bones.Count != 64)
                throw new InvalidDataException("StClaire native-rig retarget needs the 76-bone Harry animation rig and the verified 64-bone StClair rig.");

            ArcEntry[] sourceModelEntries = modelArchive.Entries.Where(entry =>
                string.Equals(entry.Name, "harrymodel", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (sourceModelEntries.Length != 1)
                throw new InvalidDataException("The selected install must contain one unique harrymodel mesh for the StClair ground-contact reference.");
            ModelSurface sourceModel = ReadModelSurface(modelReader, sourceModelEntries[0]);
            ModelSurface targetModel = ReadModelSurface(modelReader, modelEntries[0]);
            float stClaireGroundContactOffsetZ = AnimationRuntimeRetargetPacketBuilder.CalculateGroundContactOffsetZ(
                sourceModel, sourceRig, targetModel, resolvedTargetRig);

            string animationArchivePath = Path.Combine(dataDirectory, "animatio.arc");
            if (!File.Exists(animationArchivePath))
                throw new FileNotFoundException("The selected install needs animatio.arc to derive Harry's neutral root-motion pose.", animationArchivePath);
            AnimationRootMotionReference rootMotionReference = ReadRootMotionReference(animationArchivePath, sourceRig);
            return AnimationRuntimeRetargetPacketBuilder.BuildForNativeRenderRig(resourceKey, sourceRig,
                resolvedTargetRig, stClaireMotionPercent, rootMotionReference, stClaireGroundContactOffsetZ,
                sourceModel, targetModel);
        }

        if (sourceRig.Bones.Count != 76)
            throw new InvalidDataException($"The selected {sourceName} animation rig has {sourceRig.Bones.Count} bones; the managed native-render route requires its verified 76-channel source rig.");

        CharacterRigResource targetResource = managedTargetResource ?? throw new InvalidDataException(
            "The selected install does not have an exact native character rig resource key.");

        ModelSurface nativeTargetModel = ReadModelSurface(modelReader, modelEntries[0]);
        int? missingPaletteBone = ModelSkinning.FindMissingPaletteBone(nativeTargetModel.Parts,
            resolvedTargetRig);
        if (missingPaletteBone is int invalidBone)
            throw new InvalidDataException($"The original {expectedModel.ModelName} mesh skin palette references joint {invalidBone}, outside the associated '{resolvedTargetRig.Name}' rig.");

        // Measure the source soles on the mesh that matches the live animation rig.
        string sourceGroundModelName = string.Equals(sourceName, "nichole_AS_HARRY", StringComparison.OrdinalIgnoreCase)
            ? "nichole" : "harrymodel";
        ArcEntry[] sourceGroundModels = modelArchive.Entries.Where(entry =>
            string.Equals(entry.Name, sourceGroundModelName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (sourceGroundModels.Length != 1)
            throw new InvalidDataException($"The selected install must contain one unique {sourceGroundModelName} mesh for {sourceName} ground-contact alignment.");
        ModelSurface sourceGroundModel = ReadModelSurface(modelReader, sourceGroundModels[0]);
        float groundContactOffsetZ = AnimationRuntimeRetargetPacketBuilder.CalculateGroundContactOffsetZ(
            sourceGroundModel, sourceRig, nativeTargetModel, resolvedTargetRig);
        CharacterBone[] sourceFaceBones = sourceRig.Bones.Where(bone =>
            string.Equals(bone.Name.Replace("?", string.Empty, StringComparison.Ordinal).Trim(),
                "Bip01 Head", StringComparison.OrdinalIgnoreCase)).ToArray();
        ushort? sourceFaceBoneIndex = sourceFaceBones.Length == 1
            ? checked((ushort)sourceFaceBones[0].Index) : null;

        return AnimationRuntimeRetargetPacketBuilder.BuildForNativeRenderRig(resourceKey, sourceRig,
            resolvedTargetRig, groundContactOffsetZ: groundContactOffsetZ,
            sourceContactModel: sourceGroundModel, targetContactModel: nativeTargetModel,
            targetRigResourceKey: targetResource.StoredCrc,
            sourceFaceBoneIndex: sourceFaceBoneIndex);
    }

    private static ModelSurface ReadModelSurface(ArcArchiveReader reader, ArcEntry entry)
    {
        if (entry.Size <= 0 || entry.Size > int.MaxValue)
            throw new InvalidDataException($"Model entry '{entry.Name}' has an invalid size for ground-contact measurement.");
        using Stream entryStream = reader.OpenEntry(entry);
        using var output = new MemoryStream(checked((int)entry.Size));
        entryStream.CopyTo(output);
        if (output.Length != entry.Size)
            throw new InvalidDataException($"Model entry '{entry.Name}' was truncated during ground-contact measurement.");
        return ModelSurfaceReader.Read(output.ToArray());
    }

    private static AnimationRootMotionReference ReadRootMotionReference(string archivePath, CharacterRig sourceRig)
    {
        using FileStream stream = new(archivePath, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        var reader = new ArcArchiveReader(stream);
        ArcArchive archive = reader.Read("animatio.arc");
        ArcEntry[] entries = archive.Entries.Where(entry =>
            string.Equals(entry.Name, "HarryAnimIdle", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (entries.Length != 1 || entries[0].Size > int.MaxValue)
            throw new InvalidDataException("animatio.arc must contain one bounded HarryAnimIdle clip to derive the root-motion reference.");

        byte[] bytes;
        using (Stream entryStream = reader.OpenEntry(entries[0]))
        using (var output = new MemoryStream())
        {
            entryStream.CopyTo(output);
            bytes = output.ToArray();
        }

        AnimationClip clip = AnimationClipReader.Read(bytes);
        AnimationClipChannelData channels = AnimationClipChannelDecoder.Decode(clip);
        CharacterBone[] roots = sourceRig.Bones.Where(bone => bone.ParentIndex < 0 &&
            string.Equals(bone.Name.Trim().TrimStart('?'), "Bip01", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (roots.Length != 1 || roots[0].Index >= channels.Bones.Count)
            throw new InvalidDataException($"Rig '{sourceRig.Name}' needs one Bip01 root channel in HarryAnimIdle.");

        AnimationBoneChannelValues root = channels.Bones[roots[0].Index];
        Quaternion neutralRotation;
        if (root.Rotation.StaticValue is Vector4 staticRotation)
            neutralRotation = new(staticRotation.X, staticRotation.Y, staticRotation.Z, staticRotation.W);
        else if (root.Rotation.CompressedTrack is AnimationQuaternionTrack rotationTrack && rotationTrack.Keys.Count > 0)
            neutralRotation = MeanRotation(rotationTrack);
        else
            throw new InvalidDataException("HarryAnimIdle has no usable root rotation reference.");

        Vector3 neutralTranslation = root.Translation.StaticValue ??
            (root.Translation.CompressedTrack is AnimationVectorTrack translationTrack
                ? MeanTranslation(translationTrack)
                : Vector3.Zero);
        if (!IsFinite(neutralRotation) || neutralRotation.LengthSquared() <= 1e-12f ||
            !IsFinite(neutralTranslation))
            throw new InvalidDataException("HarryAnimIdle produced an invalid root-motion reference.");

        return new(Quaternion.Normalize(neutralRotation), neutralTranslation);
    }

    private static Quaternion MeanRotation(AnimationQuaternionTrack track)
    {
        Quaternion reference = Quaternion.Normalize(track.Keys[0].Rotation);
        Vector4 weighted = Vector4.Zero;
        double totalWeight = 0;
        for (int index = 0; index < track.Keys.Count; index++)
        {
            AnimationQuaternionKey key = track.Keys[index];
            double weight = index + 1 < track.Keys.Count
                ? Math.Max(0, track.Keys[index + 1].TimeTicks - key.TimeTicks)
                : 0;
            if (weight == 0 && track.Keys.Count == 1) weight = 1;
            Quaternion value = Quaternion.Normalize(key.Rotation);
            if (Quaternion.Dot(value, reference) < 0)
                value = new(-value.X, -value.Y, -value.Z, -value.W);
            weighted += new Vector4(value.X, value.Y, value.Z, value.W) * (float)weight;
            totalWeight += weight;
        }
        if (totalWeight <= 0) return reference;
        Vector4 average = weighted / (float)totalWeight;
        return Quaternion.Normalize(new(average.X, average.Y, average.Z, average.W));
    }

    private static Vector3 MeanTranslation(AnimationVectorTrack track)
    {
        if (track.Keys.Count == 0) return Vector3.Zero;
        if (track.Keys.Count == 1) return track.Keys[0].Value;
        Vector3 weighted = Vector3.Zero;
        double totalWeight = 0;
        for (int index = 0; index + 1 < track.Keys.Count; index++)
        {
            AnimationVectorKey current = track.Keys[index];
            AnimationVectorKey next = track.Keys[index + 1];
            double weight = Math.Max(0, next.TimeTicks - current.TimeTicks);
            weighted += (current.Value + next.Value) * (float)(weight * 0.5d);
            totalWeight += weight;
        }
        return totalWeight > 0 ? weighted / (float)totalWeight : track.Keys[0].Value;
    }

    private static bool IsFinite(Quaternion value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) &&
        float.IsFinite(value.Z) && float.IsFinite(value.W);

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private sealed record CharacterRigResource(string EntryName, uint StoredCrc, CharacterRig Rig);

    private static List<CharacterRigResource> ReadCharacterRigs(string archivePath)
    {
        using FileStream stream = new(archivePath, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        var reader = new ArcArchiveReader(stream);
        ArcArchive archive = reader.Read("characte.arc");
        var rigs = new List<CharacterRigResource>(archive.Entries.Count);
        foreach (ArcEntry entry in archive.Entries)
        {
            if (entry.Size > int.MaxValue) continue;
            try
            {
                using Stream payload = reader.OpenEntry(entry);
                using var bytes = new MemoryStream(checked((int)entry.Size));
                payload.CopyTo(bytes);
                rigs.Add(new(entry.Name, entry.StoredCrc, CharacterRigReader.Read(bytes.ToArray())));
            }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException or OverflowException)
            {
                // The character archive contains non-rig records; keep the valid rigs only.
            }
        }
        return rigs;
    }

    private static CharacterRig? FindUniqueRig(IReadOnlyList<CharacterRig> rigs, string name)
    {
        string key = NormalizeRigName(name);
        CharacterRig[] matches = rigs.Where(rig => NormalizeRigName(rig.Name) == key).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private static string NormalizeRigName(string name) =>
        new string(name.Where(char.IsLetterOrDigit).ToArray())
            .ToLowerInvariant()
            .Replace("model", "", StringComparison.Ordinal);

    private static bool IsNicoleSelection(PcLaunchCheatSelection selection) =>
        CharacterResourceKeys.TryGetValue(selection.Character, out uint key) && NicoleResourceKeys.Contains(key);

    internal static bool TryVerifyLiveCharacterHelper(Process process, string expectedExecutablePath,
        string expectedShimPath, out string? error)
    {
        error = null;
        string gameDirectory = Path.GetDirectoryName(expectedExecutablePath)!;
        string configPath = DisplayShim.ConfigPath(gameDirectory);
        try
        {
            OwnedDisplayPreparation.EnsureOrdinaryPath(configPath);
            if (!File.Exists(configPath) || !File.ReadLines(configPath).Any(line =>
                    string.Equals(line.Trim(), "engine_display=1", StringComparison.OrdinalIgnoreCase)))
            {
                error = "the selected game settings do not have the verified engine bridge enabled.";
                return false;
            }

            // Both the system D3D runtime and the local proxy can have the same basename.
            string expectedProxy = Path.GetFullPath(DisplayShim.ShimPath(gameDirectory));
            ProcessModule? loadedProxy = process.Modules.Cast<ProcessModule>().FirstOrDefault(module =>
                string.Equals(module.ModuleName, DisplayShim.ShimFileName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetFullPath(module.FileName), expectedProxy, StringComparison.OrdinalIgnoreCase));
            if (loadedProxy is null)
            {
                error = "the running game did not load Gizmo's display helper from the selected folder. Restart it after applying Gizmo settings.";
                return false;
            }

            OwnedDisplayPreparation.EnsureOrdinaryPath(expectedShimPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(loadedProxy.FileName);
            using FileStream packaged = new(expectedShimPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using FileStream installed = new(loadedProxy.FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            byte[] expectedHash = SHA256.HashData(packaged);
            byte[] installedHash = SHA256.HashData(installed);
            if (!CryptographicOperations.FixedTimeEquals(expectedHash, installedHash))
            {
                error = "the loaded display helper differs from this Gizmo build. Restart Pitfall through this copy of Gizmo.";
                return false;
            }
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           Win32Exception or InvalidOperationException or System.Security.SecurityException)
        {
            error = $"Gizmo could not verify its in-game display helper ({exception.Message}).";
            return false;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    private static bool TryReadActiveCharacter(SafeProcessHandle handle, IntPtr moduleBase,
        out ActiveCharacter? character, out string? error)
    {
        character = null;
        error = null;
        if (!TryReadUInt32(handle, AddRva(moduleBase, PlayerActorPointerRva), out uint actorAddress))
        {
            error = "the player pointer could not be read.";
            return false;
        }
        if (actorAddress == 0)
            return true;

        IntPtr actor = new(actorAddress);
        if (!TryReadUInt32(handle, actor, out uint actorVtable) ||
            actorVtable != unchecked((uint)(moduleBase.ToInt64() + PlayerActorVtableRva)))
        {
            error = "the player pointer did not identify the verified player actor.";
            return false;
        }
        if (!TryReadUInt32(handle, AddAddress(actor, PlayerResourcePointerOffset), out uint resourceAddress))
        {
            error = "the player resource pointer could not be read.";
            return false;
        }
        if (resourceAddress == 0)
            return true;

        IntPtr resource = new(resourceAddress);
        if (!TryReadUInt32(handle, resource, out uint resourceVtable) ||
            resourceVtable != unchecked((uint)(moduleBase.ToInt64() + PlayerResourceVtableRva)))
        {
            error = "the player resource did not match the verified resource type.";
            return false;
        }
        if (!TryReadUInt32(handle, AddAddress(resource, PlayerResourceKeyOffset), out uint resourceKey))
        {
            error = "the active player resource key could not be read.";
            return false;
        }

        string name = CharacterResourceNames.TryGetValue(resourceKey, out string? knownName)
            ? knownName
            : $"unknown resource 0x{resourceKey:X8}";
        character = new ActiveCharacter(name, resourceKey, actorAddress, resourceAddress);
        return true;
    }

    private static void RollBackLiveFlags(SafeProcessHandle handle, IntPtr moduleBase,
        byte[] original, List<int> changed)
    {
        for (int step = changed.Count - 1; step >= 0; step--)
        {
            int index = changed[step];
            TryWriteByte(handle, AddRva(moduleBase, Flags[index].ModuleRva), original[index]);
        }
    }

    private static bool TryVerifyLiveFlags(SafeProcessHandle handle, IntPtr moduleBase,
        PcLaunchCheatSelection selection, out string? error, bool speedOnly = false, bool gravityOnly = false)
    {
        error = null;
        for (int index = 0; index < Flags.Length; index++)
        {
            if (speedOnly && !IsSpeedFlag(index)) continue;
            if (gravityOnly && !IsGravityFlag(index)) continue;
            if (!TryReadByte(handle, AddRva(moduleBase, Flags[index].ModuleRva), out byte actual))
            {
                error = $"Gizmo could not verify the {Flags[index].Name} flag.";
                return false;
            }

            byte expected = Flags[index].IsSelected(selection) ? (byte)1 : (byte)0;
            if (actual != expected)
            {
                error = $"The {Flags[index].Name} flag did not retain its requested value.";
                return false;
            }
        }
        return true;
    }

    private static bool IsSpeedFlag(int index) => Flags[index].ModuleRva is 0x0050DA1C or 0x0050DA1D or 0x0050DA1E;
    private static bool IsGravityFlag(int index) => Flags[index].ModuleRva is 0x0050DA1A or 0x0050DA1B;

    internal static bool IsConfirmedExecutableHash(string hash) => ConfirmedExecutableSha256s.Contains(hash);

    private static IntPtr AddAddress(IntPtr address, uint offset) => new(address.ToInt64() + offset);

    private static bool IsPlausibleRuntimePointer(uint pointer) => pointer >= 0x10000 && (pointer & 0x3) == 0;

    private static bool IsPlausibleWorldVector(float x, float y, float z, float w) =>
        float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z) && float.IsFinite(w) &&
        MathF.Abs(x) <= MaxPlausibleWorldCoordinate && MathF.Abs(y) <= MaxPlausibleWorldCoordinate &&
        MathF.Abs(z) <= MaxPlausibleWorldCoordinate;

    private static string ApplyAfterLaunch(Process process, string expectedExecutablePath,
        PcLaunchCheatSelection selection)
    {
        using (process)
        {
            if (selection.SelectedCount == 0)
                return "Pitfall launched. No launch cheats are selected.";
            if (!OperatingSystem.IsWindows())
                return "Pitfall launched, but launch cheats are supported only on Windows.";

            ProcessModule? module = null;
            DateTime deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    if (process.HasExited)
                        return "Pitfall exited before its launch cheats could be applied.";
                    process.Refresh();
                    module = process.MainModule;
                    if (module is not null &&
                        (process.MainWindowHandle != IntPtr.Zero || process.WaitForInputIdle(100)))
                        break;
                }
                catch (InvalidOperationException)
                {
                    return "Pitfall exited before its launch cheats could be applied.";
                }
                catch (Win32Exception)
                {
                    // The process can briefly deny module access while the loader is starting.
                }

                Thread.Sleep(100);
            }

            if (module is null || DateTime.UtcNow >= deadline)
                return "Pitfall launched, but Gizmo could not reach its startup screen to apply cheats.";

            string actualPath = module.FileName;
            if (!string.Equals(Path.GetFullPath(actualPath), Path.GetFullPath(expectedExecutablePath), StringComparison.OrdinalIgnoreCase))
                return "Pitfall launched, but cheats were not applied because the running executable path changed.";

            string hash;
            using (FileStream executable = new(actualPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                hash = Convert.ToHexString(SHA256.HashData(executable));
            if (!IsConfirmedExecutableHash(hash))
                return "Pitfall launched, but cheats were not applied because this executable build has not been verified.";

            string? characterChoiceError = ValidateCharacterChoice(selection.Character, expectedExecutablePath);
            if (characterChoiceError is not null) return $"Pitfall launched, but {characterChoiceError}";

            uint largestRva = Math.Max(Flags.Max(flag => flag.ModuleRva), SpeedMultiplierRva);
            if (module.ModuleMemorySize <= Math.Max(largestRva, RequestedLifecycleStateRva))
                return "Pitfall launched, but cheats were not applied because its memory layout did not match the verified build.";

            uint access = ProcessQueryInformation | ProcessVmOperation | ProcessVmRead | ProcessVmWrite;
            using SafeProcessHandle handle = OpenProcess(access, false, checked((uint)process.Id));
            if (handle.IsInvalid)
                return $"Pitfall launched, but Windows denied access to apply launch cheats (error {Marshal.GetLastWin32Error()}).";

            IntPtr moduleBase = module.BaseAddress;
            // EPitfall::Init clears these flags after the process window is created. Wait until
            // both observed lifecycle values are stable at 0x2C, which is also true on the
            // Press ESC title screen before a gameplay actor exists, then write the selections
            // so normal player creation consumes the character flag. Do not call the live actor
            // refresh routine during a launch transition: the last run left that request stuck
            // in the game-thread bridge while the level was loading.
            if (!WaitForInitializedState(process, handle, moduleBase, TimeSpan.FromSeconds(30)))
                return process.HasExited
                    ? "Pitfall exited before reaching the verified title-screen state; no launch cheats were changed."
                    : "Pitfall did not reach the verified title-screen state; no launch cheats were changed.";

            var original = new byte[Flags.Length];
            for (int index = 0; index < Flags.Length; index++)
            {
                IntPtr address = AddRva(moduleBase, Flags[index].ModuleRva);
                if (!TryReadByte(handle, address, out original[index]))
                    return $"Pitfall launched, but Gizmo could not read the verified {Flags[index].Name} state. No cheat flags were changed.";
            }

            int writtenCount = 0;
            for (int index = 0; index < Flags.Length; index++)
            {
                byte desired = Flags[index].IsSelected(selection) ? (byte)1 : (byte)0;
                if (!TryWriteByte(handle, AddRva(moduleBase, Flags[index].ModuleRva), desired))
                {
                    RollBack(handle, moduleBase, original, writtenCount);
                    return $"Pitfall launched, but Gizmo could not set {Flags[index].Name}. It restored the flags it had changed.";
                }
                writtenCount++;
            }

            for (int index = 0; index < Flags.Length; index++)
            {
                if (!TryReadByte(handle, AddRva(moduleBase, Flags[index].ModuleRva), out byte actual) ||
                    actual != (Flags[index].IsSelected(selection) ? 1 : 0))
                {
                    RollBack(handle, moduleBase, original, writtenCount);
                    return "Pitfall launched, but cheat state did not verify. Gizmo restored the flags it had changed.";
                }
            }

            if (!TryWriteSpeedMultiplier(handle, moduleBase, selection.SpeedPercent, out string? speedError))
            {
                RollBack(handle, moduleBase, original, writtenCount);
                return $"Pitfall launched, but {speedError} Gizmo restored the flags it had changed.";
            }

            if (ExperimentalCharacterChoices.Contains(selection.Character))
                return $"Startup cheat flags are applied to the verified PC build. Gizmo will switch to {selection.Character} after the player is created.";

            if (CharacterChoicesAwaitingModelImport.Contains(selection.Character))
                return $"Pitfall launched. {selection.Character.Replace(" (model import needed)", "", StringComparison.Ordinal)} is listed as a humanoid candidate, but its model is not packaged in the PC game data, so Gizmo cannot switch to it yet.";

            return $"Applied {selection.SelectedCount} selected cheat{(selection.SelectedCount == 1 ? "" : "s")} to the verified PC build after startup initialization.";
        }
    }

    private static bool WaitForInitializedState(Process process, SafeProcessHandle handle, IntPtr moduleBase, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow.Add(timeout);
        int stableSamples = 0;
        while (DateTime.UtcNow < deadline)
        {
            if (process.HasExited) return false;
            bool initialized = TryReadUInt32(handle, AddRva(moduleBase, CurrentLifecycleStateRva), out uint currentState) &&
                TryReadUInt32(handle, AddRva(moduleBase, RequestedLifecycleStateRva), out uint requestedState) &&
                currentState == InitializedLifecycleState && requestedState == InitializedLifecycleState;
            stableSamples = initialized ? stableSamples + 1 : 0;
            if (stableSamples >= 4) return true;
            Thread.Sleep(250);
        }
        return false;
    }
    private static void RollBack(SafeProcessHandle handle, IntPtr moduleBase, byte[] original, int writtenCount)
    {
        for (int index = writtenCount - 1; index >= 0; index--)
            TryWriteByte(handle, AddRva(moduleBase, Flags[index].ModuleRva), original[index]);
    }

    private static IntPtr AddRva(IntPtr moduleBase, uint rva) => new(moduleBase.ToInt64() + rva);

    private static bool TryWriteSpeedMultiplier(SafeProcessHandle process, IntPtr moduleBase,
        int speedPercent, out string? error)
    {
        error = null;
        if (speedPercent is < 10 or > 700)
        {
            error = "Speed must be between 10% and 700%.";
            return false;
        }

        IntPtr address = AddRva(moduleBase, SpeedMultiplierRva);
        if (!TryReadSingle(process, address, out float previous) || !float.IsFinite(previous) || previous is < 0 or > 10)
        {
            error = "Gizmo could not read a plausible game speed multiplier.";
            return false;
        }

        float desired = speedPercent == 33 ? 1.0f / 3.0f : speedPercent / 100.0f;
        if (!TryWriteSingle(process, address, desired) ||
            !TryReadSingle(process, address, out float actual) || MathF.Abs(actual - desired) > 0.0001f)
        {
            TryWriteSingle(process, address, previous);
            error = "Gizmo could not set and verify the requested game speed.";
            return false;
        }
        return true;
    }

    // Observe the signed native state and its game-owned name; never invoke its getter.
    private static (int? Index, string? Name) ReadPlayerState(SafeProcessHandle process, IntPtr moduleBase, IntPtr actor)
    {
        byte[]? Read(IntPtr address, int length)
        {
            var buffer = new byte[length];
            return ReadProcessMemory(process, address, buffer, new UIntPtr((uint)length), out UIntPtr read) &&
                read.ToUInt64() == (ulong)length ? buffer : null;
        }
        byte[] expected = Convert.FromHexString("558BEC51894DFC8B45FC0FBF80DC0300008BE55DC3");
        if (!TryReadUInt32(process, AddRva(moduleBase, 0x47d4a4), out uint target) ||
            target != unchecked((uint)(moduleBase.ToInt64() + 0xc1220)) ||
            Read(new IntPtr((long)target), expected.Length) is not byte[] getter ||
            !getter.AsSpan().SequenceEqual(expected) ||
            Read(AddAddress(actor, 0x3dc), 2) is not byte[] state) return (null, null);
        int index = BinaryPrimitives.ReadInt16LittleEndian(state);
        if (index is < 0 or >= 146) return (index, null);
        IntPtr row = AddRva(moduleBase, (uint)(0x4eab38 + index * 48));
        if (!TryReadUInt32(process, row, out uint rowIndex) || rowIndex != (uint)index ||
            !TryReadUInt32(process, AddAddress(row, 4), out uint namePointer) ||
            namePointer < moduleBase.ToInt64() || namePointer > moduleBase.ToInt64() + 0x569000 - 64 ||
            Read(new IntPtr((long)namePointer), 64) is not byte[] text) return (index, null);
        int length = Array.IndexOf(text, (byte)0);
        if (length is < 1 or > 63 || text.Take(length).Any(value => value is < 32 or > 126)) return (index, null);
        if (Read(AddAddress(actor, 0x3dc), 2) is not byte[] after ||
            !after.AsSpan().SequenceEqual(state)) return (null, null);
        return (index, System.Text.Encoding.ASCII.GetString(text, 0, length));
    }

    private static float? ReadPlayerHeading(SafeProcessHandle process, IntPtr actor)
    {
        byte[] matrix = new byte[64];
        if (!ReadProcessMemory(process, AddAddress(actor, PlayerTransformOffset), matrix,
            new UIntPtr((uint)matrix.Length), out UIntPtr read) || read.ToUInt64() != (ulong)matrix.Length)
            return null;

        float At(int index) => BinaryPrimitives.ReadSingleLittleEndian(matrix.AsSpan(index * sizeof(float)));
        var right = new Vector3(At(0), At(1), At(2));
        var forward = new Vector3(At(4), At(5), At(6));
        var up = new Vector3(At(8), At(9), At(10));
        if (!IsUnitBasis(right) || !IsUnitBasis(forward) || !IsUnitBasis(up) ||
            MathF.Abs(Vector3.Dot(right, forward)) > .1f || Vector3.Cross(right, forward).Z * up.Z < .01f ||
            MathF.Abs(At(15) - 1) > .01f || !float.IsFinite(At(15)) ||
            forward.X * forward.X + forward.Y * forward.Y < .05f)
            return null;
        // In the row-vector transform, the second basis row is local +Y in world space.
        return MathF.Atan2(forward.Y, forward.X);

        static bool IsUnitBasis(Vector3 axis) => axis.LengthSquared() is >= .8f and <= 1.2f;
    }

    private static bool TryReadSingle(SafeProcessHandle process, IntPtr address, out float value)
    {
        byte[] buffer = new byte[sizeof(float)];
        bool success = ReadProcessMemory(process, address, buffer, new UIntPtr((uint)buffer.Length), out UIntPtr read);
        value = BinaryPrimitives.ReadSingleLittleEndian(buffer);
        return success && read.ToUInt64() == (ulong)buffer.Length;
    }

    private static bool TryWriteSingle(SafeProcessHandle process, IntPtr address, float value)
    {
        byte[] buffer = new byte[sizeof(float)];
        BinaryPrimitives.WriteSingleLittleEndian(buffer, value);
        bool success = WriteProcessMemory(process, address, buffer, new UIntPtr((uint)buffer.Length), out UIntPtr written);
        return success && written.ToUInt64() == (ulong)buffer.Length;
    }

    private static bool TryReadUInt32(SafeProcessHandle process, IntPtr address, out uint value)
    {
        byte[] buffer = new byte[sizeof(uint)];
        bool success = ReadProcessMemory(process, address, buffer, new UIntPtr((uint)buffer.Length), out UIntPtr read);
        value = BinaryPrimitives.ReadUInt32LittleEndian(buffer);
        return success && read.ToUInt64() == (ulong)buffer.Length;
    }
    private static bool TryReadByte(SafeProcessHandle process, IntPtr address, out byte value)
    {
        byte[] buffer = new byte[1];
        bool success = ReadProcessMemory(process, address, buffer, new UIntPtr(1), out UIntPtr read);
        value = buffer[0];
        return success && read.ToUInt64() == 1;
    }

    private static bool TryWriteByte(SafeProcessHandle process, IntPtr address, byte value)
    {
        byte[] buffer = [value];
        bool success = WriteProcessMemory(process, address, buffer, new UIntPtr(1), out UIntPtr written);
        return success && written.ToUInt64() == 1;
    }

    private sealed record CheatFlag(string Name, uint ModuleRva, Func<PcLaunchCheatSelection, bool> IsSelected);
    private sealed record ActiveCharacter(string Name, uint ResourceKey, uint ActorAddress, uint ResourceAddress);
    private sealed record CachedExecutableHash(long Length, long LastWriteTicks, bool IsConfirmed);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint desiredAccess, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(SafeProcessHandle process, IntPtr address,
        [Out] byte[] buffer, UIntPtr size, out UIntPtr bytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WriteProcessMemory(SafeProcessHandle process, IntPtr address,
        byte[] buffer, UIntPtr size, out UIntPtr bytesWritten);
}

internal sealed record PcActiveCharacterSnapshot(int ProcessId, uint ActorAddress, uint ResourceAddress,
    uint ResourceKey, string Name);

internal sealed record PcRuntimeTelemetrySnapshot(string CurrentLevel, uint CurrentLevelCrc,
    float HarryX, float HarryY, float HarryZ, float PositionW, string ActiveCharacter,
    byte? IdolCount = null, PcLiveHealthSnapshot? Health = null,
    float? RotationEulerX = null, float? RotationEulerY = null, float? RotationEulerZ = null,
    int? PlayerStateIndex = null, string? PlayerStateName = null, float? HeadingRadians = null);

internal sealed record PcRuntimeTelemetryResult(bool Success, string Message,
    PcRuntimeTelemetrySnapshot? Telemetry = null, byte? ObservedIdolCount = null,
    bool InFrontEnd = false, uint MapWorldCrc = 0, bool? IsLoading = null);
