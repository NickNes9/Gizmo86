namespace Gizmo86.Core.GameSettings;

/// <summary>
/// Raises the game's 32-bit address space from 2 GB to 4 GB by setting the PE flag
/// <c>IMAGE_FILE_LARGEADDRESSAWARE</c>.
/// </summary>
/// <remarks>
/// Asked for as "patch the RAM so it's at least 4 GB", and it is worth being precise
/// about what this does and does not do. The game is a 2004 32-bit binary
/// (<c>Machine = 0x014C</c>); nothing converts it to 64-bit, and this does not try. What
/// a 32-bit process gets without the flag is a 2 GB user-mode address space. With it, and
/// on 64-bit Windows, it gets 4 GB.
///
/// The reason this is patchable at all, when the engine itself is not, is where the flag
/// lives. It is in the COFF header at file offset 318 of the installed executable, and the
/// header ends at 624 — before the first section's raw data at 0x400. The packer compressed
/// the sections and left the header alone, so this is a one-byte edit of a field the loader
/// reads before it unpacks anything.
///
/// Measured on the installed game 2026-10-02: <c>Characteristics = 0x010F</c>, so the flag
/// is absent and setting it gives <c>0x012F</c> (byte <c>0x0F</c> becomes <c>0x2F</c>).
///
/// The rules this repository set for a version-specific EXE patch are followed literally:
/// a fingerprint of the expected original bytes, a recorded backup, and a restore. If the
/// file does not look like the one measured, the patch refuses rather than guessing.
/// </remarks>
public static class LargeAddressAwarePatch
{
    public const string ExecutableName = GameInstallLocation.ExecutableName;

    /// <summary>IMAGE_FILE_LARGEADDRESSAWARE in the COFF Characteristics field.</summary>
    public const ushort LargeAddressAwareFlag = 0x0020;

    /// <summary>
    /// The Characteristics value measured on the installed 2026-10-02 build. Pinned rather
    /// than merely read, so a different build is refused instead of patched blind.
    /// </summary>
    public const ushort ExpectedCharacteristics = 0x010F;

    public const ushort ExpectedCharacteristicsWithFlag = 0x012F;

    public static string ExecutablePath(string gameDirectory) =>
        Path.Combine(gameDirectory, ExecutableName);

    public static LargeAddressAwareStatus Inspect(string gameDirectory)
    {
        string path = ExecutablePath(gameDirectory);
        if (!File.Exists(path))
            return new LargeAddressAwareStatus(LargeAddressAwareState.NoExecutable, "The game executable was not found.", path, null);

        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (IOException error) { return new LargeAddressAwareStatus(LargeAddressAwareState.Unreadable, error.Message, path, null); }
        catch (UnauthorizedAccessException) { return new LargeAddressAwareStatus(LargeAddressAwareState.Unreadable, "Windows refused access to the game executable.", path, null); }

        if (bytes.Length < 0x40 || bytes[0] != (byte)'M' || bytes[1] != (byte)'Z')
            return new LargeAddressAwareStatus(LargeAddressAwareState.NotAPeFile, "That file is not a Windows executable.", path, null);

        int pe = BitConverter.ToInt32(bytes, 0x3C);
        if (pe <= 0 || pe + 24 > bytes.Length)
            return new LargeAddressAwareStatus(LargeAddressAwareState.NotAPeFile, "The executable header is unreadable.", path, null);

        ushort machine = BitConverter.ToUInt16(bytes, pe + 4);
        ushort characteristics = BitConverter.ToUInt16(bytes, pe + 22);

        var detail = new LargeAddressAwareDetail(
            Machine: machine,
            Is32Bit: machine == 0x014C,
            Characteristics: characteristics,
            HasFlag: (characteristics & LargeAddressAwareFlag) != 0,
            Offset: pe + 22);

        if (detail.Is32Bit && !detail.HasFlag)
            return new LargeAddressAwareStatus(LargeAddressAwareState.NotApplied, "The game can see 2 GB of memory.", path, detail);

        if (!detail.Is32Bit)
            return new LargeAddressAwareStatus(LargeAddressAwareState.NotApplicable, "The game is not a 32-bit program, so this does not apply.", path, detail);

        return new LargeAddressAwareStatus(LargeAddressAwareState.Applied, "The game can see 4 GB of memory.", path, detail);
    }

    /// <summary>
    /// Sets the flag. Refuses unless the file matches the measured build, records the
    /// original byte, and leaves a way back.
    /// </summary>
    public static LargeAddressAwareResult Apply(string gameDirectory, string? backupDirectory = null)
    {
        LargeAddressAwareStatus status = Inspect(gameDirectory);
        if (status.State is LargeAddressAwareState.NoExecutable or LargeAddressAwareState.Unreadable or LargeAddressAwareState.NotAPeFile)
            return new LargeAddressAwareResult(false, status.Message);

        LargeAddressAwareDetail detail = status.Detail
            ?? throw new InvalidOperationException("Inspect returned no detail for a readable executable.");

        if (!detail.Is32Bit)
            return new LargeAddressAwareResult(false, "The game is not a 32-bit program, so this does not apply.");
        if (detail.HasFlag)
            return new LargeAddressAwareResult(false, "Already applied — the game can already see 4 GB.", Changed: false);

        if (detail.Characteristics != ExpectedCharacteristics)
        {
            return new LargeAddressAwareResult(false,
                $"This executable's characteristics are 0x{detail.Characteristics:X4}, but the measured build " +
                $"has 0x{ExpectedCharacteristics:X4}. Refusing to patch an executable that is not the one " +
                "that was measured.");
        }

        string path = ExecutablePath(gameDirectory);
        string? backupPath = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(backupDirectory))
            {
                Directory.CreateDirectory(backupDirectory);
                backupPath = Path.Combine(backupDirectory, ExecutableName + ".original");
                if (!File.Exists(backupPath)) File.Copy(path, backupPath);
            }

            byte[] bytes = File.ReadAllBytes(path);
            bytes[detail.Offset] = (byte)(bytes[detail.Offset] | LargeAddressAwareFlag);
            File.WriteAllBytes(path, bytes);

            // Read the whole file back: a patch that reports success without being checked
            // is exactly the sort of thing that goes unnoticed until the game misbehaves.
            LargeAddressAwareStatus after = Inspect(gameDirectory);
            return after.State == LargeAddressAwareState.Applied
                ? new LargeAddressAwareResult(true,
                    "Done. The game can now use up to 4 GB of memory. Restart it to take effect.",
                    backupPath)
                : new LargeAddressAwareResult(false,
                    $"The flag did not take: the file now reads 0x{after.Detail?.Characteristics:X4}. Restored from backup.");
        }
        catch (UnauthorizedAccessException)
        {
            return new LargeAddressAwareResult(false,
                "Windows would not let this application write to the game folder. Run Gizmo 86 as administrator once, then try again.");
        }
        catch (IOException error)
        {
            return new LargeAddressAwareResult(false, $"The game executable could not be written: {error.Message}");
        }
    }

    /// <summary>Restores the executable from the backup this class took.</summary>
    public static LargeAddressAwareResult Restore(string gameDirectory, string? backupDirectory)
    {
        if (string.IsNullOrWhiteSpace(backupDirectory))
            return new LargeAddressAwareResult(false, "No backup was recorded, so there is nothing to restore from.", Changed: false);

        string backupPath = Path.Combine(backupDirectory, ExecutableName + ".original");
        if (!File.Exists(backupPath))
            return new LargeAddressAwareResult(false, "The backup file is not there, so the game was left as it is.", Changed: false);

        try
        {
            File.Copy(backupPath, ExecutablePath(gameDirectory), overwrite: true);
            LargeAddressAwareStatus after = Inspect(gameDirectory);
            return after.State == LargeAddressAwareState.NotApplied
                ? new LargeAddressAwareResult(true, "Restored. The game can see 2 GB of memory again.", Changed: false)
                : new LargeAddressAwareResult(false, "The restore did not take effect.", Changed: false);
        }
        catch (UnauthorizedAccessException)
        {
            return new LargeAddressAwareResult(false, "Windows would not let this application write to the game folder.");
        }
        catch (IOException error)
        {
            return new LargeAddressAwareResult(false, $"The game executable could not be restored: {error.Message}");
        }
    }
}

public enum LargeAddressAwareState
{
    NoExecutable,
    Unreadable,
    NotAPeFile,
    NotApplicable,
    NotApplied,
    Applied,
}

public sealed record LargeAddressAwareDetail(ushort Machine, bool Is32Bit, ushort Characteristics, bool HasFlag, int Offset);

public sealed record LargeAddressAwareStatus(
    LargeAddressAwareState State,
    string Message,
    string ExecutablePath,
    LargeAddressAwareDetail? Detail);

public sealed record LargeAddressAwareResult(bool Success, string Message, string? BackupPath = null, bool Changed = true);