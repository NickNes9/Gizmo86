using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using Gizmo86.Core.Control;
using Gizmo86.Core.GameSettings;
using Gizmo86.Core.GameRuntime;

namespace Gizmo86.Desktop.ViewModels;

internal sealed record PcLiveHealthSnapshot(int Current, int Maximum);

internal sealed record PcLiveResourceAmounts(int HealthCurrent, int HealthMaximum,
    int CanteenCurrent, int CanteenMaximum)
{
    public bool IsValid => HealthMaximum is >= 1 and <= 10 && HealthCurrent >= 0 && HealthCurrent <= HealthMaximum &&
        CanteenMaximum is >= 1 and <= 10 && CanteenCurrent >= 0 && CanteenCurrent <= CanteenMaximum;
}

internal sealed record PcLiveResourceAmountResult(bool Success, string Message,
    PcLiveResourceAmounts? Amounts = null);

internal sealed record PcLiveInventoryItem(string Id, string Name, uint ModuleOffset, bool IsCandidate = false);
internal sealed record PcLiveInventoryResult(bool Success, string Message,
    IReadOnlyDictionary<string, bool>? OwnedItems = null,
    IReadOnlyDictionary<int, string>? EquippedSlots = null);
internal sealed record PcLiveIdolCountResult(bool Success, string Message, byte? Count = null);
internal sealed record PcLiveMoveUnlock(string Id, string Name, uint PlayerOffset, bool IsByteFlag = false);
internal sealed record PcLiveMoveUnlockResult(bool Success, string Message,
    IReadOnlyDictionary<string, bool?>? UnlockedMoves = null, bool? Unlocked = null, long? PlayerAddress = null);

/// <summary>Reads and changes the verified health/canteen values for the supported PC executable.</summary>
internal static class PcLiveResourceAmountService
{
    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint CurrentLifecycleStateRva = 0x0051062C;
    private const uint RequestedLifecycleStateRva = 0x00510630;
    private const uint InitializedLifecycleState = 0x2C;
    private const uint HealthObjectPointerRva = 0x00517034;
    private const uint HealthObjectVtableRva = 0x0047D300;
    private const uint HealthMaximumOffset = 0x634;
    private const uint HealthCurrentOffset = 0x638;
    private const uint CanteenObjectPointerRva = 0x004EEC58;
    private const uint CanteenCurrentOffset = 0x78;
    private const uint CanteenMaximumOffset = 0x7C;
    private const uint IdolCountRootPointerRva = 0x005170A0;
    private const uint IdolCountValueOffset = 0x39C;
    private static readonly uint[] IdolCountPointerOffsets = [0x5C, 0x00, 0x18];
    private const uint PlayerHotbarPointerOffset = 0x93C;

    // Derived from the preserved PC EIHarry layout. Health at +0x634 and the
    // item-hotbar pointer at +0x93C independently anchor the preceding EIPlayer size.
    public static IReadOnlyList<PcLiveMoveUnlock> MoveUnlocks { get; } =
    [
        new("rising-strike", "Rising Strike", 0x1904),
        new("super-sling", "Super Sling", 0x190C),
        new("breakdance", "Breakdance", 0x1914),
        new("heroic-dash", "Heroic Dash", 0x191C),
        new("heroic-dive", "Heroic Dive", 0x1924),
        new("smash-strike", "Smash Strike", 0x192C),
        // The retail R00B setter at 0x4C0230 writes one byte at +0x19B4;
        // native consumers at 0x4B4349 and 0x4B8E2C read that same byte.
        // Preserve the adjacent bytes, which may contain allocator fill.
        new("super-harry", "Super Harry (Power Gloves)", 0x19B4, IsByteFlag: true),
    ];

    // Eight original rows are source-mapped to the PC autosplitter; Stink Bomb is a separate
    // source-derived candidate. Keep this catalog separate from Dolphin/Wii addresses and ARC CRCs.
    public static IReadOnlyList<PcLiveInventoryItem> InventoryItems { get; } =
    [
        new("canteen", "Canteen", 0x004EEC68),
        new("sling", "Sling", 0x004EEBA4),
        new("torch", "Torch", 0x004EEBC0),
        new("shield", "Shield", 0x004EEC14),
        new("gas-mask", "Gas Mask", 0x004EEC4C),
        new("raft", "Raft", 0x004EEC30),
        new("pickaxes", "Pickaxes", 0x004EEBDC),
        new("tnt", "TNT", 0x004EEBF8),
        new("stink-bomb", "Stink Bomb", 0x004EEC84, IsCandidate: true),
    ];

    public static Task<PcLiveResourceAmountResult> ReadAsync(int processId, string expectedExecutablePath) =>
        Task.Run(() => Read(processId, expectedExecutablePath));

    public static Task<PcLiveResourceAmountResult> ApplyAsync(int processId, string expectedExecutablePath,
        string expectedShimPath, PcLiveResourceAmounts requested) =>
        Task.Run(() => Apply(processId, expectedExecutablePath, expectedShimPath, requested));

    public static Task<PcLiveInventoryResult> ReadInventoryAsync(int processId, string expectedExecutablePath) =>
        Task.Run(() => ReadInventory(processId, expectedExecutablePath));

    public static Task<PcLiveIdolCountResult> ReadIdolCountAsync(int processId, string expectedExecutablePath) =>
        Task.Run(() => ReadIdolCount(processId, expectedExecutablePath));

    public static Task<PcLiveIdolCountResult> SetIdolCountAsync(int processId, string expectedExecutablePath,
        byte count) => Task.Run(() => SetIdolCount(processId, expectedExecutablePath, count));

    public static Task<PcLiveMoveUnlockResult> ReadMoveUnlocksAsync(int processId, string expectedExecutablePath) =>
        Task.Run(() => ReadMoveUnlocks(processId, expectedExecutablePath));

    public static Task<PcLiveMoveUnlockResult> SetMoveUnlockAsync(int processId, string expectedExecutablePath,
        string moveId, bool unlocked, CancellationToken cancellationToken = default) =>
        Task.Run(() => SetMoveUnlock(processId, expectedExecutablePath, moveId, unlocked, cancellationToken),
            cancellationToken);

    private static PcLiveMoveUnlockResult ReadMoveUnlocks(int processId, string expectedExecutablePath)
    {
        if (!OperatingSystem.IsWindows())
            return new(false, "Live player ability controls are supported only on Windows.");
        if (!TryOpenVerifiedGame(processId, expectedExecutablePath, out Process? process,
                out SafeProcessHandle? handle, out IntPtr moduleBase, out string error))
            return new(false, error);

        Process game = process!;
        SafeProcessHandle memory = handle!;
        using (game)
        using (memory)
        {
            if (!WaitForInitializedState(game, memory, moduleBase, TimeSpan.FromSeconds(3)))
                return new(false, game.HasExited
                    ? "Pitfall has exited."
                    : "Pitfall is not ready to read player ability flags.");
            if (!TryResolveStableAbilityPlayer(memory, moduleBase, out IntPtr player))
                return new(false, "The player object was null, unstable, or did not match the supported PC layout.");
            bool hasReadableFlags = TryReadMoveUnlocks(memory, player,
                out IReadOnlyDictionary<string, bool?>? moves, out IReadOnlyList<string> unknownMoves);
            if (!hasReadableFlags)
                return new(false,
                    $"Pitfall's player was found, but none of the ability fields contained a valid flag: {string.Join(", ", unknownMoves)}.",
                    moves);
            string message = unknownMoves.Count == 0
                ? "Player ability flags loaded from Pitfall. Changing them does not spend or refund idols."
                : $"Player ability flags partially loaded. Unknown or uninitialized fields remain disabled: {string.Join(", ", unknownMoves)}.";
            return new(true, message, moves, PlayerAddress: player.ToInt64());
        }
    }

    private static PcLiveMoveUnlockResult SetMoveUnlock(int processId, string expectedExecutablePath,
        string moveId, bool unlocked, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows())
            return new(false, "Live move unlock controls are supported only on Windows.");
        PcLiveMoveUnlock? move = MoveUnlocks.FirstOrDefault(candidate => candidate.Id == moveId);
        if (move is null)
            return new(false, "No move field was changed because this move is not in the supported PC list.");
        if (!TryOpenVerifiedGame(processId, expectedExecutablePath, out Process? process,
                out SafeProcessHandle? handle, out IntPtr moduleBase, out string error))
            return new(false, error);

        Process game = process!;
        SafeProcessHandle memory = handle!;
        using (game)
        using (memory)
        {
            if (!WaitForInitializedState(game, memory, moduleBase, TimeSpan.FromSeconds(3)))
                return new(false, game.HasExited
                    ? "Pitfall has exited; no move field was changed."
                    : "Pitfall is not ready; no move field was changed.");
            if (!TryResolveStableAbilityPlayer(memory, moduleBase, out IntPtr player))
                return new(false, "The player object was null or unstable; no move field was changed.");

            IntPtr field = AddAddress(player, move.PlayerOffset);
            if (!TryReadMoveFlag(memory, field, move, out uint previousRaw) ||
                !TryInterpretMoveFlag(move, previousRaw, out bool previousUnlocked))
                return new(false, $"No move field was changed because {move.Name}'s value was not a valid 0/1 flag.");
            uint requested = unlocked ? 1u : 0u;
            uint previous = previousUnlocked ? 1u : 0u;
            if (previous == requested)
                return new(true, $"{move.Name} is already {(unlocked ? "unlocked" : "locked")}.", Unlocked: unlocked);

            if (!TryResolveStableAbilityPlayer(memory, moduleBase, out IntPtr beforeWritePlayer) ||
                beforeWritePlayer != player ||
                !TryReadMoveFlag(memory, field, move, out uint current) || current != previousRaw)
                return new(false, "The player changed before the write. No move field was changed; read the move flags again.");
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryWriteMoveFlag(memory, field, move, requested))
                return new(false, $"Gizmo could not write {move.Name}. Read the move flags again before retrying.");

            if (TryResolveStableAbilityPlayer(memory, moduleBase, out IntPtr afterWritePlayer) &&
                afterWritePlayer == player &&
                TryReadMoveFlag(memory, field, move, out uint verified) && verified == requested)
                return new(true, $"{move.Name} flag set to {(unlocked ? "unlocked" : "locked")} and read back from Pitfall. Test the move in gameplay.",
                    Unlocked: unlocked);

            if (TryResolveStableAbilityPlayer(memory, moduleBase, out IntPtr rollbackPlayer) &&
                rollbackPlayer == player &&
                TryReadMoveFlag(memory, field, move, out uint afterFailure) && afterFailure == requested &&
                TryWriteMoveFlag(memory, field, move, previousRaw) &&
                TryReadMoveFlag(memory, field, move, out uint restored) && restored == previousRaw)
                return new(false, $"Gizmo could not verify {move.Name} and restored its previous value.", Unlocked: previous == 1);

            return new(false, "The player changed or the move field could not be verified after writing. Gizmo did not write through a stale player pointer; read the flags again.");
        }
    }

    private static bool TryReadMoveUnlocks(SafeProcessHandle handle, IntPtr player,
        out IReadOnlyDictionary<string, bool?>? moves, out IReadOnlyList<string> unknownMoves)
    {
        var values = new Dictionary<string, bool?>(StringComparer.Ordinal);
        var unknown = new List<string>();
        int readableCount = 0;
        foreach (PcLiveMoveUnlock move in MoveUnlocks)
        {
            bool readable = TryReadMoveFlag(handle, AddAddress(player, move.PlayerOffset), move, out uint value);
            if (!readable || !TryInterpretMoveFlag(move, value, out bool unlocked))
            {
                values.Add(move.Id, null);
                unknown.Add(readable ? $"{move.Name} (0x{value:X8})" : $"{move.Name} (unreadable)");
                continue;
            }
            values.Add(move.Id, unlocked);
            readableCount++;
        }
        moves = values;
        unknownMoves = unknown;
        return readableCount > 0;
    }

    private static bool TryInterpretMoveFlag(PcLiveMoveUnlock move, uint rawValue, out bool unlocked)
    {
        if (rawValue <= 1)
        {
            unlocked = rawValue == 1;
            return true;
        }

        unlocked = false;
        return false;
    }

    private static bool TryReadMoveFlag(SafeProcessHandle handle, IntPtr address,
        PcLiveMoveUnlock move, out uint value)
    {
        if (move.IsByteFlag)
        {
            bool success = TryReadByte(handle, address, out byte byteValue);
            value = byteValue;
            return success;
        }
        return TryReadUInt32(handle, address, out value);
    }

    private static bool TryWriteMoveFlag(SafeProcessHandle handle, IntPtr address,
        PcLiveMoveUnlock move, uint value)
    {
        if (move.IsByteFlag)
            return value <= byte.MaxValue && TryWriteByte(handle, address, (byte)value);
        return TryWriteUInt32(handle, address, value);
    }

    // Learned moves belong to EIHarry. Validate the current player and its
    // health fields independently of the item chooser's hotbar initialization.
    private static bool TryResolveStableAbilityPlayer(SafeProcessHandle handle, IntPtr moduleBase,
        out IntPtr player)
    {
        player = IntPtr.Zero;
        if (!TryResolveAbilityPlayer(handle, moduleBase, out IntPtr firstPlayer)) return false;
        Thread.Sleep(100);
        if (!TryResolveAbilityPlayer(handle, moduleBase, out IntPtr secondPlayer) ||
            firstPlayer != secondPlayer) return false;
        player = secondPlayer;
        return true;
    }

    private static bool TryResolveAbilityPlayer(SafeProcessHandle handle, IntPtr moduleBase, out IntPtr player)
    {
        player = IntPtr.Zero;
        if (!TryReadUInt32(handle, AddRva(moduleBase, HealthObjectPointerRva), out uint pointer) ||
            !IsPlausibleGamePointer(pointer) ||
            !TryAddGamePointer(pointer, MoveUnlocks.Max(move => move.PlayerOffset), out _) ||
            ReadHealthSnapshot(handle, moduleBase) is null ||
            !TryReadUInt32(handle, AddRva(moduleBase, HealthObjectPointerRva), out uint after) ||
            after != pointer) return false;
        player = new IntPtr((long)pointer);
        return true;
    }

    private static bool TryResolvePlayerObject(SafeProcessHandle handle, IntPtr moduleBase,
        out IntPtr player, out IntPtr hotbar)
    {
        player = hotbar = IntPtr.Zero;
        if (!TryReadUInt32(handle, AddRva(moduleBase, HealthObjectPointerRva), out uint playerPointer) ||
            !IsPlausibleGamePointer(playerPointer) ||
            !TryReadUInt32(handle, new IntPtr((long)playerPointer), out uint vtable) ||
            vtable != unchecked((uint)(moduleBase.ToInt64() + HealthObjectVtableRva)) ||
            !TryAddGamePointer(playerPointer, PlayerHotbarPointerOffset, out IntPtr hotbarField) ||
            !TryReadUInt32(handle, hotbarField, out uint hotbarPointer) || !IsPlausibleGamePointer(hotbarPointer))
            return false;
        player = new IntPtr((long)playerPointer);
        hotbar = new IntPtr((long)hotbarPointer);
        return true;
    }

    private static PcLiveIdolCountResult ReadIdolCount(int processId, string expectedExecutablePath)
    {
        if (!OperatingSystem.IsWindows())
            return new(false, "Live idol count controls are supported only on Windows.");
        if (!TryOpenVerifiedGame(processId, expectedExecutablePath, out Process? process,
                out SafeProcessHandle? handle, out IntPtr moduleBase, out string error))
            return new(false, error);

        Process game = process!;
        SafeProcessHandle memory = handle!;
        using (game)
        using (memory)
        {
            if (!WaitForInitializedState(game, memory, moduleBase, TimeSpan.FromSeconds(3)))
                return new(false, game.HasExited
                    ? "Pitfall has exited."
                    : "Pitfall is not ready to read its idol count.");
            if (!TryResolveStableIdolCountAddress(memory, moduleBase, out IntPtr address))
                return new(false, "The PC idol-count pointer was null or changed while reading. No value was changed.");
            if (!TryReadByte(memory, address, out byte count))
                return new(false, "Gizmo could not read the idol counter through the verified PC pointer chain.");
            return new(true, "Current PC idol counter loaded. The game can change this count during cinematics, loads, death, or Shaman purchases.", count);
        }
    }

    private static PcLiveIdolCountResult SetIdolCount(int processId, string expectedExecutablePath, byte requested)
    {
        if (!OperatingSystem.IsWindows())
            return new(false, "Live idol count controls are supported only on Windows.");
        if (!TryOpenVerifiedGame(processId, expectedExecutablePath, out Process? process,
                out SafeProcessHandle? handle, out IntPtr moduleBase, out string error))
            return new(false, error);

        Process game = process!;
        SafeProcessHandle memory = handle!;
        using (game)
        using (memory)
        {
            if (!WaitForInitializedState(game, memory, moduleBase, TimeSpan.FromSeconds(3)))
                return new(false, game.HasExited
                    ? "Pitfall has exited; no idol count was changed."
                    : "Pitfall is not ready; no idol count was changed.");
            if (!TryResolveStableIdolCountAddress(memory, moduleBase, out IntPtr address) ||
                !TryReadByte(memory, address, out byte previous))
                return new(false, "The PC idol-count pointer was null, unstable, or unreadable. No idol count was changed.");
            if (previous == requested)
                return new(true, $"Idol count is already {requested}.", requested);
            if (!TryResolveStableIdolCountAddress(memory, moduleBase, out IntPtr beforeWrite) || beforeWrite != address)
                return new(false, "The idol-count pointer moved before the write. No value was changed; read it again in stable gameplay.");
            if (!TryWriteByte(memory, address, requested))
                return new(false, "Gizmo could not write the idol count. Read it again before retrying.");

            if (TryResolveStableIdolCountAddress(memory, moduleBase, out IntPtr afterWrite) && afterWrite == address &&
                TryReadByte(memory, address, out byte verified) && verified == requested)
                return new(true, $"Idol count set to {requested} and read back from Pitfall.", requested);

            if (TryResolveStableIdolCountAddress(memory, moduleBase, out IntPtr rollbackAddress) &&
                rollbackAddress == address && TryReadByte(memory, address, out byte current) && current == requested &&
                TryWriteByte(memory, address, previous) && TryReadByte(memory, address, out byte restored) && restored == previous)
                return new(false, "Gizmo could not verify the idol count and restored its previous value.", previous);

            return new(false, "The idol-count pointer moved or could not be verified after the write. Gizmo did not write back through a stale pointer; read the current count again.");
        }
    }

    private static PcLiveInventoryResult ReadInventory(int processId, string expectedExecutablePath)
    {
        if (!OperatingSystem.IsWindows())
            return new(false, "Live inventory controls are supported only on Windows.");
        if (!TryOpenVerifiedGame(processId, expectedExecutablePath, out Process? process,
                out SafeProcessHandle? handle, out IntPtr moduleBase, out string error))
            return new(false, error);

        Process game = process!;
        SafeProcessHandle memory = handle!;
        using (game)
        using (memory)
        {
            if (!WaitForInitializedState(game, memory, moduleBase, TimeSpan.FromSeconds(3)))
                return new(false, game.HasExited
                    ? "Pitfall has exited."
                    : "Pitfall is not ready to read inventory ownership yet.");
            if (!TryReadInventoryItems(memory, moduleBase, out IReadOnlyDictionary<string, bool>? items,
                    out error))
                return new(false, error);
            _ = TryReadEquippedSlots(memory, moduleBase, out IReadOnlyDictionary<int, string>? equippedSlots);
            return new(true, string.IsNullOrEmpty(error) ? "Current PC inventory ownership read." : error, items, equippedSlots);
        }
    }

    private static bool TryReadEquippedSlots(SafeProcessHandle handle, IntPtr moduleBase,
        out IReadOnlyDictionary<int, string>? slots)
    {
        slots = null;
        if (!TryResolvePlayerObject(handle, moduleBase, out IntPtr playerBefore, out IntPtr hotbarBefore))
            return false;

        var hotbar = new uint[4];
        for (int index = 0; index < hotbar.Length; index++)
            if (!TryReadUInt32(handle, AddAddress(hotbarBefore, (uint)(index * sizeof(uint))), out hotbar[index]))
                return false;

        var idByPointer = new Dictionary<uint, string>();
        var ambiguousPointers = new HashSet<uint>();
        foreach (PcLiveInventoryItem item in InventoryItems)
        {
            if (item.ModuleOffset < 0x10 ||
                !TryReadUInt32(handle, AddRva(moduleBase, item.ModuleOffset - 0x10), out uint pointer) ||
                !IsPlausibleGamePointer(pointer) ||
                !TryReadUInt32(handle, AddRva(moduleBase, item.ModuleOffset - 8), out uint hash) ||
                hash != GizmoInventoryProtocol.FindItem(item.Id)?.Hash ||
                !TryReadByte(handle, AddRva(moduleBase, item.ModuleOffset), out byte owned) || owned != 1)
                continue;

            if (!idByPointer.TryAdd(pointer, item.Id))
            {
                idByPointer.Remove(pointer);
                ambiguousPointers.Add(pointer);
            }
        }

        if (!TryResolvePlayerObject(handle, moduleBase, out IntPtr playerAfter, out IntPtr hotbarAfter) ||
            playerBefore != playerAfter || hotbarBefore != hotbarAfter)
            return false;

        var result = new Dictionary<int, string>();
        for (int index = 0; index < hotbar.Length; index++)
        {
            if (!TryReadUInt32(handle, AddAddress(hotbarAfter, (uint)(index * sizeof(uint))), out uint after) ||
                hotbar[index] != after)
                return false;
            if (hotbar[index] == 0 || ambiguousPointers.Contains(hotbar[index])) continue;
            if (idByPointer.TryGetValue(hotbar[index], out string? itemId)) result[index] = itemId;
        }

        slots = result;
        return true;
    }

    private static bool TryReadInventoryItems(SafeProcessHandle handle, IntPtr moduleBase,
        out IReadOnlyDictionary<string, bool>? items, out string error)
    {
        var values = new Dictionary<string, bool>(StringComparer.Ordinal);
        var unreadable = new List<string>();
        foreach (PcLiveInventoryItem item in InventoryItems)
        {
            if (!TryReadByte(handle, AddRva(moduleBase, item.ModuleOffset), out byte value) || value > 1)
            {
                unreadable.Add(item.Name);
                continue;
            }
            values[item.Id] = value != 0;
        }
        items = values;
        error = unreadable.Count == 0 ? "" :
            $"Ownership could not be read for: {string.Join(", ", unreadable)}.";
        return values.Count > 0;
    }

    private static PcLiveResourceAmountResult Read(int processId, string expectedExecutablePath)
    {
        if (!OperatingSystem.IsWindows())
            return new(false, "Live health and canteen controls are supported only on Windows.");
        if (!TryOpenVerifiedGame(processId, expectedExecutablePath, out Process? process,
                out SafeProcessHandle? handle, out IntPtr moduleBase, out string error, out PcLiveAmountProfile? profile))
            return new(false, error);

        Process game = process!;
        SafeProcessHandle memory = handle!;
        using (game)
        using (memory)
        {
            if (!WaitForInitializedState(game, memory, moduleBase, TimeSpan.FromSeconds(3), profile))
                return new(false, game.HasExited ? "Pitfall has exited." : "Pitfall is not ready to read gameplay amounts yet.");
            if (!TryReadAmounts(memory, moduleBase, profile!, out PcLiveResourceAmounts? amounts,
                    out _, out _, out _, out _, out error))
                return new(false, error);
            return amounts is null
                ? new(false, "Gizmo could not read the current gameplay amounts safely.")
                : new(true, "Current health and canteen values loaded from Pitfall.", amounts);
        }
    }

    private static PcLiveResourceAmountResult Apply(int processId, string expectedExecutablePath,
        string expectedShimPath, PcLiveResourceAmounts requested)
    {
        if (!OperatingSystem.IsWindows())
            return new(false, "Live health and canteen controls are supported only on Windows.");
        if (!requested.IsValid)
            return new(false, "Health maximum must be 1–10, canteen maximum 1–10, and current values must be no greater than their maximums.");
        if (!TryOpenVerifiedGame(processId, expectedExecutablePath, out Process? process,
                out SafeProcessHandle? handle, out IntPtr moduleBase, out string error, out PcLiveAmountProfile? profile))
            return new(false, error);

        Process game = process!;
        SafeProcessHandle memory = handle!;
        using (game)
        using (memory)
        {
            if (profile!.SupportsHudRefresh && !PcLaunchCheatService.TryVerifyLiveCharacterHelper(game, expectedExecutablePath,
                    expectedShimPath, out string? helperError))
                return new(false, $"No amounts were changed because the matching Gizmo helper is unavailable: {helperError}");
            if (!WaitForInitializedState(game, memory, moduleBase, TimeSpan.FromSeconds(3), profile))
                return new(false, game.HasExited ? "Pitfall has exited; no amounts were changed." : "Pitfall is not ready; no amounts were changed.");
            if (!TryReadAmounts(memory, moduleBase, profile!, out PcLiveResourceAmounts? before,
                    out IntPtr healthCurrent, out IntPtr healthMaximum,
                    out IntPtr canteenCurrent, out IntPtr canteenMaximum, out error))
                return new(false, $"No amounts were changed. {error}");

            bool healthWritten = WritePair(memory, healthCurrent, healthMaximum,
                (uint)before!.HealthCurrent, requested.HealthCurrent, requested.HealthMaximum);
            bool canteenWritten = healthWritten && WritePair(memory, canteenCurrent, canteenMaximum,
                (uint)before.CanteenCurrent, requested.CanteenCurrent, requested.CanteenMaximum);
            if (!healthWritten || !canteenWritten)
            {
                bool restored = TryRestorePreviousAmounts(memory, moduleBase, profile!, healthCurrent, healthMaximum,
                    canteenCurrent, canteenMaximum, before);
                return new(false, restored
                    ? "Gizmo could not complete the amount write and restored the previous values."
                    : "Gizmo could not complete the amount write. The player changed during the write, so it did not write back to possibly stale pointers.");
            }

            if (!TryReadAmounts(memory, moduleBase, profile!, out PcLiveResourceAmounts? verified,
                    out _, out _, out _, out _, out error) || verified is null)
                return new(false, $"Gizmo attempted the amount write, but could not verify the live player afterward. No further writes were made: {error}");

            string diagnosticError = "";
            string hudRefreshResult = profile!.SupportsHudRefresh
                ? RequestHudRefresh(game, expectedExecutablePath, out diagnosticError)
                : "REFRESH_UNAVAILABLE";
            string valueResult = verified == requested
                ? "Health and canteen amounts applied and read back."
                : $"Pitfall adjusted values; it now reads health {verified.HealthCurrent}/{verified.HealthMaximum} and canteen {verified.CanteenCurrent}/{verified.CanteenMaximum}.";
            string detail = hudRefreshResult switch
            {
                "REFRESHED" => "Pitfall's verified LifeMeter tick accepted the new maximum. Check the visible pip animation, placement, and backing-bar size in game.",
                "ALREADY_CURRENT" => "Pitfall's LifeMeter already held the applied maximum; no extra refresh tick was needed.",
                "REFRESH_FAILED" => "Gizmo requested a LifeMeter refresh, but its displayed maximum did not catch up. The values remain applied; the HUD may still be stale.",
                "REFRESH_UNAVAILABLE" => "The helper could not safely refresh the current LifeMeter. The values remain applied; the HUD may still be stale.",
                "DIAGNOSTIC_ONLY" => "This older helper only captured a read-only HUD snapshot. It did not request a native LifeMeter refresh.",
                "NO_LIFEMETER" => "No active LifeMeter was available. The values are applied and read back; the HUD may remain stale until the game rebuilds it.",
                "REJECTED" => "The in-game LifeMeter request was safely rejected. The values are applied and read back, but the visible HUD may remain stale.",
                _ => $"The in-game HUD refresh request did not answer. {diagnosticError}"
            };
            return new(true, $"{valueResult} {detail}", verified);
        }
    }

    private static bool TryOpenVerifiedGame(int processId, string expectedExecutablePath,
        out Process? process, out SafeProcessHandle? handle, out IntPtr moduleBase, out string error)
        => TryOpenVerifiedGame(processId, expectedExecutablePath, out process, out handle, out moduleBase,
            out error, false, out _);

    private static bool TryOpenVerifiedGame(int processId, string expectedExecutablePath,
        out Process? process, out SafeProcessHandle? handle, out IntPtr moduleBase, out string error,
        out PcLiveAmountProfile? profile)
        => TryOpenVerifiedGame(processId, expectedExecutablePath, out process, out handle, out moduleBase,
            out error, true, out profile);

    private static bool TryOpenVerifiedGame(int processId, string expectedExecutablePath,
        out Process? process, out SafeProcessHandle? handle, out IntPtr moduleBase, out string error,
        bool allowAmountProfiles, out PcLiveAmountProfile? profile)
    {
        process = null;
        handle = null;
        moduleBase = IntPtr.Zero;
        profile = null;
        error = "";
        Process target;
        try
        {
            target = Process.GetProcessById(processId);
            if (target.HasExited) { target.Dispose(); error = "Pitfall has exited."; return false; }
            target.Refresh();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or Win32Exception)
        {
            error = $"Gizmo could not inspect the running Pitfall process: {exception.Message}";
            return false;
        }

        ProcessModule? module;
        try { module = target.MainModule; }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            target.Dispose(); error = $"Gizmo could not inspect the game executable: {exception.Message}"; return false;
        }
        if (module is null || !string.Equals(Path.GetFullPath(module.FileName), Path.GetFullPath(expectedExecutablePath), StringComparison.OrdinalIgnoreCase))
        {
            target.Dispose(); error = "No live player values were changed because the running process is not the selected Pitfall installation."; return false;
        }

        string hash;
        try
        {
            using FileStream executable = new(module.FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            hash = Convert.ToHexString(SHA256.HashData(executable));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            target.Dispose(); error = $"Gizmo could not verify the running game build: {exception.Message}"; return false;
        }
        if (allowAmountProfiles)
            PcLiveAmountProfiles.TryResolve(hash, out profile);
        if (allowAmountProfiles ? profile is null : !PcLaunchCheatService.IsConfirmedExecutableHash(hash))
        {
            target.Dispose(); error = $"No live player values were changed because this executable build has not been verified. SHA-256: {hash}. Select a supported PC installation or report this hash for review."; return false;
        }

        ulong requiredSize = profile?.RequiredImageSize ?? Math.Max(IdolCountRootPointerRva + sizeof(uint),
            Math.Max(HealthObjectPointerRva + HealthCurrentOffset, CanteenObjectPointerRva + sizeof(uint)));
        if (module.ModuleMemorySize <= 0 || (ulong)module.ModuleMemorySize < requiredSize)
        {
            target.Dispose(); error = "No live player values were changed because the running game's memory layout did not match the verified build."; return false;
        }

        uint access = ProcessQueryInformation | ProcessVmOperation | ProcessVmRead | ProcessVmWrite;
        SafeProcessHandle opened = OpenProcess(access, false, checked((uint)target.Id));
        if (opened.IsInvalid)
        {
            int win32Error = Marshal.GetLastWin32Error(); opened.Dispose(); target.Dispose();
            error = $"Windows denied live player-state access (error {win32Error}); no values were changed.";
            return false;
        }
        if (profile is not null &&
            ((profile.RequiredImageBase is uint requiredBase && module.BaseAddress.ToInt64() != requiredBase) ||
             !HasAmountSignatures(opened, module.BaseAddress, profile)))
        {
            opened.Dispose(); target.Dispose();
            error = "No live player values were changed because the running amount-control code did not match the reviewed build.";
            return false;
        }
        process = target;
        handle = opened;
        moduleBase = module.BaseAddress;
        return true;
    }

    // Check the loaded code against the selected capability profile, including when the
    // executable on disk has the expected hash. No pattern scanning or guessed offsets.
    private static bool HasAmountSignatures(SafeProcessHandle handle, IntPtr moduleBase, PcLiveAmountProfile profile)
    {
        foreach (PcRuntimeSignature signature in profile.RuntimeSignatures)
        {
            byte[] expected = Convert.FromHexString(signature.Hex);
            byte[] actual = new byte[expected.Length];
            if (!ReadProcessMemory(handle, AddRva(moduleBase, signature.Rva), actual, new UIntPtr((uint)actual.Length), out UIntPtr read) ||
                read.ToUInt64() != (ulong)actual.Length || !actual.AsSpan().SequenceEqual(expected)) return false;
        }
        return true;
    }

    internal static byte? ReadIdolCountSnapshot(SafeProcessHandle handle, IntPtr moduleBase)
    {
        // Read through the existing verified PC chain without the editing path's blocking wait.
        if (!TryResolveIdolCountAddress(handle, moduleBase, out IntPtr before) ||
            !TryReadByte(handle, before, out byte count) ||
            !TryResolveIdolCountAddress(handle, moduleBase, out IntPtr after) || before != after)
            return null;
        return count;
    }

    internal static PcLiveHealthSnapshot? ReadHealthSnapshot(SafeProcessHandle handle, IntPtr moduleBase)
    {
        if (!TryReadUInt32(handle, AddRva(moduleBase, HealthObjectPointerRva), out uint before) ||
            !IsPlausibleGamePointer(before) ||
            !TryReadUInt32(handle, new IntPtr((long)before), out uint vtable) ||
            vtable != unchecked((uint)(moduleBase.ToInt64() + HealthObjectVtableRva)))
            return null;

        IntPtr health = new((long)before);
        if (!TryReadUInt32(handle, AddAddress(health, HealthCurrentOffset), out uint current) ||
            !TryReadUInt32(handle, AddAddress(health, HealthMaximumOffset), out uint maximum) ||
            !IsValidHealthPair(current, maximum) ||
            !TryReadUInt32(handle, AddRva(moduleBase, HealthObjectPointerRva), out uint after) || before != after)
            return null;

        return new((int)current, (int)maximum);
    }

    private static bool TryResolveStableIdolCountAddress(SafeProcessHandle handle, IntPtr moduleBase,
        out IntPtr countAddress)
    {
        countAddress = IntPtr.Zero;
        if (!TryResolveIdolCountAddress(handle, moduleBase, out IntPtr first)) return false;
        Thread.Sleep(100);
        if (!TryResolveIdolCountAddress(handle, moduleBase, out IntPtr second) || first != second) return false;
        countAddress = second;
        return true;
    }

    private static bool TryResolveIdolCountAddress(SafeProcessHandle handle, IntPtr moduleBase,
        out IntPtr countAddress)
    {
        countAddress = IntPtr.Zero;
        if (!TryReadUInt32(handle, AddRva(moduleBase, IdolCountRootPointerRva), out uint pointer)) return false;
        foreach (uint offset in IdolCountPointerOffsets)
        {
            if (!IsPlausibleGamePointer(pointer) || !TryAddGamePointer(pointer, offset, out IntPtr pointerAddress) ||
                !TryReadUInt32(handle, pointerAddress, out pointer)) return false;
        }
        return IsPlausibleGamePointer(pointer) && TryAddGamePointer(pointer, IdolCountValueOffset, out countAddress);
    }

    private static bool IsPlausibleGamePointer(uint pointer) => pointer >= 0x10000 && (pointer & 0x3) == 0;

    private static bool TryAddGamePointer(uint pointer, uint offset, out IntPtr address)
    {
        ulong sum = (ulong)pointer + offset;
        if (sum > uint.MaxValue)
        {
            address = IntPtr.Zero;
            return false;
        }
        address = new IntPtr((long)sum);
        return true;
    }
    private static bool TryReadAmounts(SafeProcessHandle handle, IntPtr moduleBase, PcLiveAmountProfile profile,
        out PcLiveResourceAmounts? amounts, out IntPtr healthCurrent, out IntPtr healthMaximum,
        out IntPtr canteenCurrent, out IntPtr canteenMaximum, out string error)
    {
        amounts = null;
        healthCurrent = healthMaximum = canteenCurrent = canteenMaximum = IntPtr.Zero;
        error = "The health or canteen pointer did not match the verified gameplay fields.";
        if (!TryReadUInt32(handle, AddRva(moduleBase, profile.PlayerPointerRva), out uint healthObject) || healthObject < 0x10000 ||
            !TryReadUInt32(handle, new IntPtr((long)healthObject), out uint healthVtable) ||
            healthVtable != unchecked((uint)(moduleBase.ToInt64() + profile.PlayerVtableRva))) return false;
        if (!TryReadUInt32(handle, AddAddress(new IntPtr((long)healthObject), profile.HealthCurrentOffset), out uint healthNow) ||
            !TryReadUInt32(handle, AddAddress(new IntPtr((long)healthObject), profile.HealthMaximumOffset), out uint healthMax)) return false;
        if (!TryReadUInt32(handle, AddRva(moduleBase, profile.CanteenPointerRva), out uint canteenObject) || canteenObject < 0x10000 ||
            !TryReadUInt32(handle, new IntPtr((long)canteenObject), out uint canteenVtable) ||
            canteenVtable != unchecked((uint)(moduleBase.ToInt64() + profile.CanteenVtableRva)) ||
            !TryReadUInt32(handle, AddAddress(new IntPtr((long)canteenObject), profile.CanteenCurrentOffset), out uint canteenNow) ||
            !TryReadUInt32(handle, AddAddress(new IntPtr((long)canteenObject), profile.CanteenMaximumOffset), out uint canteenMax)) return false;

        if (!IsValidHealthPair(healthNow, healthMax) || !IsValidCanteenPair(canteenNow, canteenMax))
        {
            error = "The live health or canteen values are outside their verified ranges, or the pointer chain is not in gameplay.";
            return false;
        }
        healthCurrent = AddAddress(new IntPtr((long)healthObject), profile.HealthCurrentOffset);
        healthMaximum = AddAddress(new IntPtr((long)healthObject), profile.HealthMaximumOffset);
        canteenCurrent = AddAddress(new IntPtr((long)canteenObject), profile.CanteenCurrentOffset);
        canteenMaximum = AddAddress(new IntPtr((long)canteenObject), profile.CanteenMaximumOffset);
        amounts = new((int)healthNow, (int)healthMax, (int)canteenNow, (int)canteenMax);
        error = "";
        return true;
    }

    private static bool IsValidHealthPair(uint current, uint maximum) => maximum is >= 1 and <= 10 && current <= maximum;

    private static bool IsValidCanteenPair(uint current, uint maximum) => maximum is >= 1 and <= 10 && current <= maximum;

    private static bool WritePair(SafeProcessHandle handle, IntPtr currentAddress, IntPtr maximumAddress,
        uint oldCurrent, int current, int maximum)
    {
        bool currentFirst = maximum < oldCurrent;
        if (currentFirst)
            return TryWriteUInt32(handle, currentAddress, (uint)current) && TryWriteUInt32(handle, maximumAddress, (uint)maximum);
        return TryWriteUInt32(handle, maximumAddress, (uint)maximum) && TryWriteUInt32(handle, currentAddress, (uint)current);
    }

    private static bool TryRestorePreviousAmounts(SafeProcessHandle handle, IntPtr moduleBase, PcLiveAmountProfile profile,
        IntPtr healthCurrent, IntPtr healthMaximum, IntPtr canteenCurrent, IntPtr canteenMaximum,
        PcLiveResourceAmounts previous)
    {
        if (!TryReadAmounts(handle, moduleBase, profile, out PcLiveResourceAmounts? current,
                out IntPtr liveHealthCurrent, out IntPtr liveHealthMaximum,
                out IntPtr liveCanteenCurrent, out IntPtr liveCanteenMaximum, out _) || current is null ||
            liveHealthCurrent != healthCurrent || liveHealthMaximum != healthMaximum ||
            liveCanteenCurrent != canteenCurrent || liveCanteenMaximum != canteenMaximum)
            return false;

        bool restored = WritePair(handle, healthCurrent, healthMaximum, (uint)current.HealthCurrent,
                previous.HealthCurrent, previous.HealthMaximum) &&
            WritePair(handle, canteenCurrent, canteenMaximum, (uint)current.CanteenCurrent,
                previous.CanteenCurrent, previous.CanteenMaximum);
        return restored && TryReadAmounts(handle, moduleBase, profile, out PcLiveResourceAmounts? verified,
            out _, out _, out _, out _, out _) && verified == previous;
    }

    private static string RequestHudRefresh(Process process, string executablePath, out string error)
    {
        error = "";
        string gameDirectory = Path.GetDirectoryName(executablePath)!;
        int processId = process.Id;
        Guid requestId = Guid.NewGuid();
        string stem = $"gizmo86-hud-diagnostic-{processId}-{requestId:N}";
        string requestPath = Path.Combine(gameDirectory, stem + ".request");
        string temporaryPath = requestPath + ".tmp";
        string resultPath = Path.Combine(gameDirectory, stem + ".result");
        string resultTemporaryPath = resultPath + ".tmp";
        try
        {
            OwnedDisplayPreparation.EnsureOrdinaryPath(requestPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(temporaryPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(resultPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(resultTemporaryPath);
            byte[] request = System.Text.Encoding.ASCII.GetBytes($"GIZMO86HUD2\n{requestId:N}\n");
            using (FileStream output = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(request);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporaryPath, requestPath);
            DateTime deadline = DateTime.UtcNow.AddSeconds(4);
            while (DateTime.UtcNow < deadline && !process.HasExited)
            {
                if (File.Exists(resultPath))
                {
                    string[] lines = File.ReadAllLines(resultPath);
                    if (lines.Length >= 3 && lines[0] == "GIZMO86HUD2" &&
                        Guid.TryParseExact(lines[1], "N", out Guid returnedId) && returnedId == requestId)
                        return lines[2];
                }
                Thread.Sleep(100);
            }
            error = process.HasExited ? "Pitfall exited while the HUD refresh was pending." : "The HUD refresh request timed out.";
            return "TIMEOUT";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           InvalidOperationException or System.Security.SecurityException)
        {
            error = $"The HUD refresh request could not be completed: {exception.Message}";
            return "TIMEOUT";
        }
        finally
        {
            TryDelete(temporaryPath);
            TryDelete(requestPath);
            TryDelete(resultPath);
            TryDelete(resultTemporaryPath);
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    private static bool WaitForInitializedState(Process process, SafeProcessHandle handle, IntPtr moduleBase, TimeSpan timeout,
        PcLiveAmountProfile? profile = null)
    {
        DateTime deadline = DateTime.UtcNow.Add(timeout);
        int stableSamples = 0;
        while (DateTime.UtcNow < deadline && !process.HasExited)
        {
            bool initialized = TryReadUInt32(handle, AddRva(moduleBase, profile?.CurrentStateRva ?? CurrentLifecycleStateRva), out uint current) &&
                TryReadUInt32(handle, AddRva(moduleBase, profile?.RequestedStateRva ?? RequestedLifecycleStateRva), out uint requested) &&
                current == InitializedLifecycleState && requested == InitializedLifecycleState;
            stableSamples = initialized ? stableSamples + 1 : 0;
            if (stableSamples >= 3) return true;
            Thread.Sleep(100);
        }
        return false;
    }

    private static IntPtr AddRva(IntPtr moduleBase, uint rva) => new(moduleBase.ToInt64() + rva);
    private static IntPtr AddAddress(IntPtr address, uint offset) => new(address.ToInt64() + offset);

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

    private static bool TryWriteUInt32(SafeProcessHandle process, IntPtr address, uint value)
    {
        byte[] buffer = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        bool success = WriteProcessMemory(process, address, buffer, new UIntPtr((uint)buffer.Length), out UIntPtr written);
        return success && written.ToUInt64() == (ulong)buffer.Length;
    }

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
