using System.Text.Json;

sealed record NumberedEntrance(int Number, string Id, string Description, string Evidence,
    ManualLevelRoute? Route = null, string? Name = null)
{
    public override string ToString() => $"#{Number}  {Name ?? Description}";
}

sealed class EntranceChecker
{
    static readonly string NamesPath = GizmoUserDataPaths.NextFile("entrance-names.json");
    readonly Dictionary<string, string> names = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> results = new(StringComparer.Ordinal);

    internal EntranceChecker()
    {
        try
        {
            if (File.Exists(NamesPath) &&
                JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(NamesPath)) is { } saved)
                names = saved;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
    }

    internal NumberedEntrance[] Read(LevelMapNode node, MapData map)
    {
        var entries = new List<NumberedEntrance>();
        var routes = ManualLevelRoute.All.Where(route => route.Destination == node.Crc)
            .OrderByDescending(route => route.IsDefault).ThenBy(route => route.Source).ThenBy(route => route.Selector);
        foreach (var route in routes)
        {
            string id = $"load:{route.Source:X8}:{route.Destination:X8}:{route.Selector:X8}";
            string evidence = route.IsDefault
                ? (route.Selector == 0 ? "startup fallback" : "default selector candidate")
                : route.Experimental ? "experimental load option" : "observed doorway";
            if (route.IsDefault && node.Survey is { } survey) evidence = survey.Describe();
            Add(id, route.ToString(), $"selector 0x{route.Selector:X8} · {evidence}", route);
        }

        // Script-pair guesses and a level's own start markers are useful research
        // evidence, but they are not entrances a player can select. Keep them in
        // MapData for diagnostics; don't expose them as numbered renameable entries.
        foreach (var candidate in map.Entrances.Where(item => item.Destination == node.Crc &&
                     !item.Id.StartsWith("special:", StringComparison.Ordinal) &&
                     !item.Id.StartsWith("start:", StringComparison.Ordinal))
                     .OrderBy(item => item.Id, StringComparer.Ordinal))
            Add(candidate.Id, candidate.ToString(), candidate.Evidence);

        return entries.ToArray();

        void Add(string id, string description, string evidence, ManualLevelRoute? route = null) =>
            entries.Add(new(entries.Count + 1, id, description, evidence, route, names.GetValueOrDefault(id)));
    }

    internal NumberedEntrance Rename(NumberedEntrance entrance, string name)
    {
        var updated = new Dictionary<string, string>(names, StringComparer.Ordinal);
        if (name.Length == 0) updated.Remove(entrance.Id);
        else updated[entrance.Id] = name;
        Directory.CreateDirectory(Path.GetDirectoryName(NamesPath)!);
        string temporary = NamesPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(updated));
            File.Move(temporary, NamesPath, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        if (name.Length == 0) names.Remove(entrance.Id);
        else names[entrance.Id] = name;
        return entrance with { Name = updated.GetValueOrDefault(entrance.Id) };
    }

    internal void Record(NumberedEntrance entrance, string source, string result) =>
        results[entrance.Id] = $"Tried from {source}. {result}";

    internal string Report(LevelMapNode node, IEnumerable<NumberedEntrance> entries, string version) =>
        string.Join(Environment.NewLine, new[] { version, $"{node.Name} ({node.Id}, 0x{node.Crc:X8})" }
            .Concat(entries.Select(entry =>
            {
                string label = entry.Name is null ? entry.Description : $"{entry.Name} — {entry.Description}";
                string observed = results.TryGetValue(entry.Id, out string? result) ? $" · {result}" : "";
                return $"#{entry.Number} {label} · {entry.Evidence}{observed} [{entry.Id}]";
            })));
}
