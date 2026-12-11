using System.Text.Json;
using System.Text.Json.Nodes;
#if !CHESS_CONNECTOR
using GameOasis.Shared.LocalApplications;
#endif

namespace OasisChess;

sealed record EngineSpec(string Name, string Executable, string Arguments = "", string? WorkingDirectory = null, IReadOnlyDictionary<string, string>? Options = null)
{
    public override string ToString() => Name;
    public static string DataRoot => Environment.GetEnvironmentVariable("GAMEOASIS_DATA_DIRECTORY") is { Length: > 0 } root
        ? Path.GetFullPath(root) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KifuwarabeGo2026");
#if !CHESS_CONNECTOR
    public static List<EngineSpec> FromRequest(LocalApplicationRequest request)
    {
        // Unconfirmed engines can be selected; the UCI handshake is the authority.
        var compatible = request.Engines.Where(e => e.ConfirmedProtocols.Count == 0 || e.ConfirmedProtocols.Contains("uci", StringComparer.OrdinalIgnoreCase)).ToArray();
        var result = new List<EngineSpec>();
        foreach (var entry in request.Entries)
            if (compatible.FirstOrDefault(e => e.Id == entry.EngineId) is { } engine)
                result.Add(new(entry.Name + " / " + engine.Name, engine.Executable, engine.Arguments, engine.WorkingDirectory, entry.Options));
        result.AddRange(compatible.Select(e => new EngineSpec(e.Name, e.Executable, e.Arguments, e.WorkingDirectory)));
        return result;
    }
#endif
    public static List<EngineSpec> LoadCatalog(string root)
    {
        string path = Path.Combine(root, "GtpEngines", "gtp-engine-list.json");
        if (!File.Exists(path)) return [];
        var node = JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? throw new FormatException("エンジン一覧を読み込めません。");
        var rows = node["engines"] as JsonArray ?? node["gtpEngines"] as JsonArray ?? throw new FormatException("エンジン一覧の形式が不明です。");
        string Resolve(string value) => Path.IsPathRooted(value) || Path.GetFileName(value) == value ? value : Path.GetFullPath(value, Path.GetDirectoryName(path)!);
        return rows.OfType<JsonObject>().Where(r => !string.IsNullOrWhiteSpace(r["executablePath"]?.GetValue<string>())).Select(r => new EngineSpec(
            r["displayName"]?.GetValue<string>() ?? "Engine", Resolve(r["executablePath"]!.GetValue<string>()),
            r["arguments"]?.GetValue<string>() ?? "", r["workingDirectory"]?.GetValue<string>() is { Length: > 0 } wd ? Resolve(wd) : null)).ToList();
    }
}

sealed record MatchSettings(EngineSpec? White, EngineSpec? Black, int MoveMilliseconds = 1000, int MaxPlies = 512, string? OutputDirectory = null);

#if !CHESS_CONNECTOR
static class Registration
{
    public static void Register(string root) => new LocalApplicationCatalog(Path.Combine(root, "local-applications.local.json"))
        .Register(Path.Combine(AppContext.BaseDirectory, "local-app.json"));
}
#endif
