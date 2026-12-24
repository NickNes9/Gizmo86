using System.Text;
using System.Text.Json;

namespace Gizmo86.Core.Mods;

public sealed partial class CrocProject
{
    public void AddProjectFile(string path, string? relativePath = null)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is not (".json" or ".txt" or ".md" or ".wav" or ".geb"))
            throw new InvalidDataException("Project files support JSON, text, Markdown, WAV and GEB.");
        Gizmo86.Core.GameSettings.OwnedDisplayPreparation.EnsureOrdinaryPath(path);
        using var input = File.OpenRead(path);
        if (input.Length is <= 0 or > 16 * 1024 * 1024) throw new InvalidDataException("Project file exceeds 16 MiB.");
        byte[] bytes = new byte[(int)input.Length]; input.ReadExactly(bytes);
        if (ext == ".json") using (JsonDocument.Parse(bytes)) { }
        var manifest = Manifest ?? new CrocModManifest(CrocModPackage.FormatId, 2,
            "mod-" + Guid.NewGuid().ToString("N"), "New mod", "1.0", "Local", "Project files", "pitfall-pc", 0, null, []);
        string name = string.Concat(Path.GetFileName(path).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        string relative = relativePath == null ? name : relativePath.Replace((char)92, '/');
        if (relative.Split('/').Any(p => p is "" or "." or ".." || p.Contains(':')))
            throw new InvalidDataException("Invalid project file path.");
        relative = string.Join("/", relative.Split('/').Select(p =>
            string.Concat(p.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c))));
        string file = "project/" + relative;
        if ((manifest.ProjectFiles ?? []).Contains(file, StringComparer.OrdinalIgnoreCase))
            file = $"project/{Guid.NewGuid():N}/{name}";
        var updated = manifest with { ProjectFiles = [.. manifest.ProjectFiles ?? [], file] };
        CrocModPackage.Validate(updated);
        string dest = Path.Combine(workspace, file);
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        File.WriteAllBytes(dest, bytes);
        WriteManifest(updated); projectId = updated.Id;
        rows.Add(new(file, "Project only", "Project file", null, path, true));
    }

    public string ReadReadme()
    {
        string path = Path.Combine(workspace, "README.md");
        if (!File.Exists(path)) return "";
        if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("README exceeds 1 MiB.");
        return File.ReadAllText(path);
    }

    public void UpdateReadme(string text)
    {
        if (text.Length > 1024 * 1024 || Manifest == null) throw new InvalidDataException("Invalid README.");
        string path = Path.Combine(workspace, "README.md");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temp, text, Encoding.UTF8); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public void UpdateProjectText(CrocProjectRow row, string text)
    {
        if (!row.IsProjectFile || !rows.Contains(row) || text.Length > 1024 * 1024 ||
            Path.GetExtension(row.File).ToLowerInvariant() is not (".json" or ".txt" or ".md"))
            throw new InvalidDataException("Select a supported project text file.");
        if (row.File.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) using (JsonDocument.Parse(text)) { }
        string file = Path.Combine(workspace, row.File);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temp, text, Encoding.UTF8); File.Move(temp, file, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public byte[] ReadProjectFile(CrocProjectRow row, int limit = 16 * 1024 * 1024)
    {
        if (!row.IsProjectFile || !rows.Contains(row)) throw new InvalidDataException("Not a project file.");
        using var input = File.OpenRead(Path.Combine(workspace, row.File));
        if (input.Length <= 0 || input.Length > limit) throw new InvalidDataException("File exceeds preview budget.");
        byte[] bytes = new byte[(int)input.Length]; input.ReadExactly(bytes); return bytes;
    }
}
