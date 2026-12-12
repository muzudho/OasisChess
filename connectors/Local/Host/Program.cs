using System.Text.Json;
using OasisChess.Connectors.Local;

if (args is ["--connector-info"])
{
    using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "connector.json")));
    Console.WriteLine(JsonSerializer.Serialize(json.RootElement)); return 0;
}
if (args is ["--report-record-folders", "--config", var config])
{
    try
    {
        var settings = ConnectorSettings.Load(Path.GetFullPath(config));
        settings.Validate();
        return settings.PublishRecordFolders() ? 0 : 1;
    }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or JsonException or InvalidDataException)
    {
        Console.Error.WriteLine(error.Message);
        return 1;
    }
}
if (args is not ["--config", _]) { Console.Error.WriteLine("Usage: --connector-info | --config <settings.local.json>; stdin stop/EOF stops engines"); return 2; }
using var connector = new LocalConnector();
try
{
    connector.Start(ConnectorSettings.Load(Path.GetFullPath(args[1])));
    using var cancel = new CancellationTokenSource();
    Console.CancelKeyPress += (_,e) => { e.Cancel = true; cancel.Cancel(); };
    var input = Console.In.ReadLineAsync();
    while (!cancel.IsCancellationRequested && connector.IsRunning)
    {
        Console.WriteLine(JsonSerializer.Serialize(connector.Snapshot, ConnectorSettings.Json).Replace("\r", "").Replace("\n", ""));
        if (input.IsCompleted)
        {
            string? line = await input;
            if (line is null || line.Trim().Equals("stop", StringComparison.OrdinalIgnoreCase)) break;
            input = Console.In.ReadLineAsync();
        }
        await Task.Delay(100);
    }
    await connector.StopAsync();
    Console.WriteLine(JsonSerializer.Serialize(connector.Snapshot, ConnectorSettings.Json).Replace("\r", "").Replace("\n", ""));
    return connector.Snapshot.Phase == "Error" ? 1 : 0;
}
catch (Exception e) when (e is not OutOfMemoryException) { Console.Error.WriteLine(e.Message); return 1; }
