namespace GameOasis.Shared.LocalApplications;
using System.Diagnostics;
using System.Text.Json;

public sealed record LocalApplicationEngine(string Id,string Name,string Executable,string Arguments,string? WorkingDirectory,IReadOnlyList<string> ConfirmedProtocols);
public sealed record LocalApplicationEntry(string Id,string Name,string EngineId,IReadOnlyDictionary<string,string> Options);
/// <summary>Launch-only projection. No remote identities or credentials are part of this contract.</summary>
public sealed record LocalApplicationRequest(int SchemaVersion,string RequestId,IReadOnlyList<LocalApplicationEngine> Engines,IReadOnlyList<LocalApplicationEntry> Entries)
{
    public static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web){WriteIndented=true};
    public static LocalApplicationRequest Read(string path)
    {
        var value=JsonSerializer.Deserialize<LocalApplicationRequest>(File.ReadAllText(path),Json) ?? throw new FormatException("Empty application request.");
        if(value.SchemaVersion!=1 || string.IsNullOrWhiteSpace(value.RequestId) || value.Engines is null || value.Entries is null)throw new FormatException("Invalid application request.");
        if(value.Engines.Any(e=>e is null || string.IsNullOrWhiteSpace(e.Id) || e.ConfirmedProtocols is null) || value.Engines.Select(e=>e.Id).Distinct().Count()!=value.Engines.Count || value.Entries.Any(e=>e is null || e.Options is null || string.IsNullOrWhiteSpace(e.Id)) || value.Entries.Select(e=>e.Id).Distinct().Count()!=value.Entries.Count)throw new FormatException("Invalid application registrations.");
        return value;
    }
}
public sealed record LocalApplicationManifest(int SchemaVersion,string Id,string Title,string Caption,string Executable)
{
    public static LocalApplicationManifest Read(string path)
    {
        var manifest=JsonSerializer.Deserialize<LocalApplicationManifest>(File.ReadAllText(path),LocalApplicationRequest.Json) ?? throw new FormatException("Empty local application manifest.");
        if(manifest.SchemaVersion!=1 || string.IsNullOrWhiteSpace(manifest.Id) || manifest.Id.Length>200 || string.IsNullOrWhiteSpace(manifest.Title) || manifest.Caption is null || string.IsNullOrWhiteSpace(manifest.Executable))throw new FormatException("Invalid local application manifest.");
        _=manifest.ExecutablePath(path);return manifest;
    }
    public string ExecutablePath(string manifestPath)
    {
        var root=Path.GetDirectoryName(Path.GetFullPath(manifestPath))!;
        var path=Path.GetFullPath(Executable,root);
        if(Path.IsPathRooted(Executable) || !path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) || Path.GetExtension(path).ToLowerInvariant() is not (".exe" or ".dll") || !File.Exists(path))throw new FormatException("Application executable must exist inside its package.");
        return path;
    }
    public ProcessStartInfo StartInfo(string manifestPath,string requestPath)
    {
        var executable=ExecutablePath(manifestPath);var start=new ProcessStartInfo{FileName=executable,WorkingDirectory=Path.GetDirectoryName(executable),UseShellExecute=false};
        if(Path.GetExtension(executable).Equals(".dll",StringComparison.OrdinalIgnoreCase)){start.FileName="dotnet";start.ArgumentList.Add(executable);}
        start.ArgumentList.Add("--game-oasis-launch");start.ArgumentList.Add(Path.GetFullPath(requestPath));return start;
    }
}
public sealed record LocalApplicationRegistration(string Id,string Title,string Caption,string ManifestPath);
public sealed class LocalApplicationCatalog(string path)
{
    public string StoragePath {get;}=Path.GetFullPath(path);
    public IReadOnlyList<LocalApplicationRegistration> Load()
    {
        if(!File.Exists(StoragePath))return [];
        var rows=JsonSerializer.Deserialize<LocalApplicationRegistration[]>(File.ReadAllText(StoragePath),LocalApplicationRequest.Json) ?? throw new FormatException("Empty application catalog.");
        if(rows.Any(r=>r is null || string.IsNullOrWhiteSpace(r.Id) || string.IsNullOrWhiteSpace(r.ManifestPath)) || rows.Select(r=>r.Id).Distinct().Count()!=rows.Length)throw new FormatException("Invalid application catalog.");
        return rows;
    }
    public LocalApplicationRegistration Register(string manifestPath)
    {
        manifestPath=Path.GetFullPath(manifestPath);var manifest=LocalApplicationManifest.Read(manifestPath);
        var entry=new LocalApplicationRegistration(manifest.Id,manifest.Title,manifest.Caption,manifestPath);
        var rows=Load().ToList();var i=rows.FindIndex(r=>r.Id==entry.Id);if(i<0)rows.Add(entry);else rows[i]=entry;Save(rows);return entry;
    }
    public void Remove(string id)=>Save(Load().Where(r=>r.Id!=id).ToArray());
    private void Save(IReadOnlyList<LocalApplicationRegistration> rows)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);var temp=StoragePath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(temp,JsonSerializer.Serialize(rows,LocalApplicationRequest.Json));File.Move(temp,StoragePath,true);}finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
