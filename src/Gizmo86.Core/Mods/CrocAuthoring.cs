using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core.Archives;
using Gizmo86.Core.GameSettings;
using Gizmo86.Core.Models;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Mods;

/// <summary>Creates editable source folders and validates packaged assets against the selected PC installation.</summary>
public static partial class CrocAuthoring
{
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static bool CanExport(string archive) =>
        Path.GetFileName(archive) is "models.arc" or "textures.arc";

    public static string ExtensionFor(string archive) => Path.GetFileName(archive) switch
    {
        "models.arc" => ".obj",
        "textures.arc" => ".png",
        _ => throw new InvalidDataException("Select an entry in Models or Textures.")
    };

    static byte[] ReadOriginal(string archive, string entry)
    {
        if (File.Exists(archive + ".gizmo-original") || File.Exists(archive + ".gizmo-pending"))
            throw new IOException("Exit Pitfall and let Gizmo restore the original archive before exporting a mod source.");
        return ArcEntryEditor.Read(archive, entry);
    }

    static byte[] ExportBytes(byte[] original, string extension)
    {
        if (extension == ".obj")
        {
            using var output = new MemoryStream();
            ModelObjEdit.Export(original, output);
            byte[] obj = output.ToArray();
            using var input = new MemoryStream(obj);
            if (!ModelObjEdit.Import(original, input).AsSpan().SequenceEqual(original))
                throw new InvalidDataException("This model does not round-trip through the position editor.");
            return obj;
        }
        var (header, _) = TxflHeader.Parse(original);
        if (header.PixelCount > ArcEntryEditor.MaxBytes / 4)
            throw new InvalidDataException("Texture exceeds the edit budget.");
        byte[] rgba = TxflCodec.DecodeForView(original);
        _ = TxflWriteback.ReplaceDxt1(original, rgba);
        return PngWriter.Encode(header.Width, header.Height, rgba);
    }

    public static void ExportFile(string archive, string entry, string output)
    {
        string extension = ExtensionFor(archive);
        if (!output.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Use a {extension} output file.");
        WriteNew(output, ExportBytes(ReadOriginal(archive, entry), extension));
    }

    public static string AddAsset(string archive, string entry, string folder, string? editedFile = null)
    {
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("Choose a source folder.");
        OwnedDisplayPreparation.EnsureOrdinaryPath(folder);
        string extension = ExtensionFor(archive);
        string category = extension == ".obj" ? "models" : "textures";
        string type = extension == ".obj" ? "model-obj" : "texture-png";
        string target = Path.GetFileName(archive) + "/" + entry;
        if (entry.Contains('/') || entry.Contains((char)92))
            throw new InvalidDataException("This entry name is unsupported for direct mod authoring.");
        string manifestPath = Path.Combine(folder, "manifest.json");
        bool existing = File.Exists(manifestPath);
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)));
        if (string.IsNullOrWhiteSpace(name)) name = "New mod";
        if (name.Length > 120) name = name[..120];
        var manifest = existing ? CrocModPackage.ReadManifest(folder) :
            new CrocModManifest(CrocModPackage.FormatId, 2, "mod-" + Guid.NewGuid().ToString("N"),
                name, "1.0", "Local", "Asset edits", "pitfall-pc", 0, null, []);
        if (manifest.SchemaVersion != 2)
            throw new InvalidDataException("Choose a v2 mod source folder.");
        if (manifest.Contributions.Any(c => c.Target == target))
            throw new InvalidDataException("This mod already contains that asset. Edit its existing source file.");

        byte[] original = ReadOriginal(archive, entry);
        string safeName = string.Concat(entry.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).TrimEnd('.', ' ');
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "asset";
        string id = "asset-" + Guid.NewGuid().ToString("N");
        string file = $"{category}/{safeName}/{safeName}{extension}";
        if (File.Exists(Path.Combine(folder, file)) || manifest.Contributions.Any(c =>
            string.Equals(c.File, file, StringComparison.OrdinalIgnoreCase)))
            file = $"{category}/{safeName}-{id[6..14]}/{safeName}{extension}";
        var contribution = new CrocModContribution(type, id, target, file, null,
            Convert.ToHexString(SHA256.HashData(original)));
        var updated = manifest with { Contributions = [.. manifest.Contributions, contribution] };
        CrocModPackage.Validate(updated);
        byte[] exported;
        if (editedFile == null)
            exported = ExportBytes(original, extension);
        else
        {
            if (!editedFile.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Expected {extension} file.");
            OwnedDisplayPreparation.EnsureOrdinaryPath(editedFile);
            using var input = File.OpenRead(editedFile);
            if (input.Length is <= 0 or > ArcEntryEditor.MaxBytes)
                throw new InvalidDataException("Edited file exceeds the asset budget.");
            exported = new byte[(int)input.Length];
            input.ReadExactly(exported);
            using var copy = new MemoryStream(exported);
            if (extension == ".obj") _ = ModelObjEdit.Import(original, copy);
            else _ = TexturePngEdit.Import(original, copy);
        }
        string output = Path.Combine(folder, file);
        string readme = Path.Combine(folder, "README.md");
        string temporaryManifest = manifestPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool assetWritten = false, readmeWritten = false;
        try
        {
            OwnedDisplayPreparation.EnsureOrdinaryPath(output);
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            WriteNew(output, exported);
            assetWritten = true;
            if (!File.Exists(readme))
            {
                WriteNew(readme, System.Text.Encoding.UTF8.GetBytes("# " + name +
                    "\n\nEdit the assets in this folder, then choose Create .croc in Gizmo86.\n"));
                readmeWritten = true;
            }
            WriteNew(temporaryManifest, JsonSerializer.SerializeToUtf8Bytes(updated, JsonOptions));
            File.Move(temporaryManifest, manifestPath, overwrite: existing);
            return output;
        }
        catch
        {
            if (assetWritten) File.Delete(output);
            if (readmeWritten) File.Delete(readme);
            throw;
        }
        finally { if (File.Exists(temporaryManifest)) File.Delete(temporaryManifest); }
    }

    public static string ReplaceEditedAsset(string folder, string id, string path, string dataDirectory)
    {
        var manifest = CrocModPackage.ReadManifest(folder);
        var part = manifest.Contributions.Single(c => c.Id == id);
        if (part.Type is not ("model-obj" or "texture-png") || part.Target?.Split('/') is not [var archive, var entry])
            throw new InvalidDataException("Select an OBJ or PNG contribution to replace.");
        string originalArchive = Path.Combine(dataDirectory, archive);
        byte[] original = ReadOriginal(originalArchive, entry);
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(original)), part.OriginalSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Original entry hash does not match this project.");
        OwnedDisplayPreparation.EnsureOrdinaryPath(path);
        using var input = File.OpenRead(path);
        if (input.Length is <= 0 or > ArcEntryEditor.MaxBytes || !path.EndsWith(ExtensionFor(archive), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Edited asset type or size does not match the contribution.");
        byte[] edited = new byte[(int)input.Length];
        input.ReadExactly(edited);
        using var bytes = new MemoryStream(edited);
        if (part.Type == "model-obj") _ = ModelObjEdit.Import(original, bytes);
        else _ = TexturePngEdit.Import(original, bytes);
        string output = Path.Combine(folder, part.File!);
        string temp = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            WriteNew(temp, edited);
            File.Move(temp, output, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        return output;
    }

    public static void RemoveContribution(string folder, string id)
    {
        var manifest = CrocModPackage.ReadManifest(folder);
        var remaining = manifest.Contributions.Where(c => c.Id != id).ToArray();
        if (remaining.Length == manifest.Contributions.Count)
            throw new InvalidDataException("Contribution no longer exists.");
        if (remaining.Length == 0)
            throw new InvalidDataException("Keep at least one contribution in this source folder.");
        var updated = manifest with { Contributions = remaining };
        SaveManifest(folder, updated);
    }

    public static void UpdateMetadata(string folder, string name, string author, string description)
    {
        var manifest = CrocModPackage.ReadManifest(folder);
        SaveManifest(folder, manifest with { Name = name, Author = author, Description = description });
    }

    static void SaveManifest(string folder, CrocModManifest manifest)
    {
        OwnedDisplayPreparation.EnsureOrdinaryPath(folder);
        CrocModPackage.Validate(manifest);
        string path = Path.Combine(folder, "manifest.json");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            WriteNew(temp, JsonSerializer.SerializeToUtf8Bytes(manifest, JsonOptions));
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    static void WriteNew(string output, byte[] data)
    {
        OwnedDisplayPreparation.EnsureOrdinaryPath(output);
        string temp = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                stream.Write(data);
            File.Move(temp, output);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static void PackValidated(string folder, string output, string dataDirectory, bool replaceExisting = false)
    {
        if (!output.EndsWith(".croc", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Use a .croc output file.");
        OwnedDisplayPreparation.EnsureOrdinaryPath(output);
        byte[]? priorHash = null;
        if (File.Exists(output))
        {
            if (!replaceExisting) throw new IOException("That package already exists.");
            if (!string.Equals(CrocModPackage.ReadManifest(output).Id, CrocModPackage.ReadManifest(folder).Id,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("The existing package belongs to a different mod. Choose another name.");
            using var prior = File.OpenRead(output);
            priorHash = SHA256.HashData(prior);
        }
        string temporary = output + "." + Guid.NewGuid().ToString("N") + ".croc";
        try
        {
            CrocBundle.Pack(folder, temporary);
            var manifest = CrocModPackage.ReadManifest(temporary);
            foreach (string target in ArcModSession.Targets(manifest))
            {
                string archive = Path.Combine(dataDirectory, target);
                if (File.Exists(archive + ".gizmo-original") || File.Exists(archive + ".gizmo-pending"))
                    throw new IOException("Exit Pitfall and let Gizmo restore the original archives before creating a mod.");
                CrocArcDelta.ValidateForLaunch(archive, temporary);
            }
            if (priorHash != null)
            {
                using var current = File.OpenRead(output);
                if (!SHA256.HashData(current).AsSpan().SequenceEqual(priorHash))
                    throw new IOException("The existing package changed during validation.");
            }
            File.Move(temporary, output, overwrite: priorHash != null);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
