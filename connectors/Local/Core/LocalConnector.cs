using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameOasis.Shared.GameRecords;

namespace OasisChess.Connectors.Local;

public sealed record ChessEngine(string Name, string Executable, string Arguments = "", string? WorkingDirectory = null, IReadOnlyDictionary<string,string>? Options = null)
{
    internal EngineSpec Spec() => new(Name, Executable, Arguments, WorkingDirectory, Options is null ? null : new Dictionary<string,string>(Options));
}
public sealed record ConnectorSettings
{
    public int SchemaVersion { get; init; } = 1;
    public string WhiteId { get; init; } = "";
    public string BlackId { get; init; } = "";
    public ChessEngine? White { get; init; }
    public ChessEngine? Black { get; init; }
    public int MoveMilliseconds { get; init; } = 1000;
    public int MaxPlies { get; init; } = 512;
    public int MaxGames { get; init; }
    public bool SwapColors { get; init; } = true;
    public double IntervalSeconds { get; init; } = 1800;
    public double JitterSeconds { get; init; } = 120;
    public string OutputDirectory { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OasisChess", "Connector", "Records");
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public static string DefaultPath => Environment.GetEnvironmentVariable("GAMEOASIS_DATA_DIRECTORY") is {Length: > 0} root
        ? Path.Combine(Path.GetFullPath(root), "ChessConnector", "settings.local.json")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OasisChess", "Connector", "settings.local.json");
    public static ConnectorSettings Load(string path) => File.Exists(path) ? JsonSerializer.Deserialize<ConnectorSettings>(File.ReadAllText(path), Json) ?? throw new InvalidDataException("設定が空です。") : new();
    public void Validate(bool requireEngines = false)
    {
        if (SchemaVersion != 1 || MoveMilliseconds is < 1 or > 600000 || MaxPlies is < 1 or > 10000 || MaxGames < 0) throw new InvalidDataException("思考時間・最大手数・対局数を確認してください。");
        if (!double.IsFinite(IntervalSeconds) || !double.IsFinite(JitterSeconds) || JitterSeconds < 0 || IntervalSeconds <= JitterSeconds || IntervalSeconds > 31536000) throw new InvalidDataException("対局間隔はジッターより長く、1年以内にしてください。");
        if (string.IsNullOrWhiteSpace(OutputDirectory) || !Path.IsPathFullyQualified(OutputDirectory)) throw new InvalidDataException("保存先は絶対パスで指定してください。");
        if (requireEngines && (White is null || Black is null || string.IsNullOrWhiteSpace(White.Executable) || string.IsNullOrWhiteSpace(Black.Executable))) throw new InvalidDataException("白黒の UCI エンジンを選んでください。");
    }
    public bool PublishRecordFolders() => RecordFolderReportWriter.TryPublish("reports/oasischess-connector/record-folders.json",
        [("default", "連続対局", OutputDirectory)]);
    public void Save(string path) { Validate(); Atomic(path, this); }
    internal static void Atomic<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(value, Json)); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
public sealed record ConnectorSnapshot(bool IsRunning, string Phase, string Status, int CompletedGames = 0, DateTimeOffset? NextDue = null,
    string? Board = null, int MoveNumber = 0, string? White = null, string? Black = null, int? WhitePid = null, int? BlackPid = null,
    string? Result = null, string? RecordDirectory = null);
sealed record Schedule(int SchemaVersion, string Fingerprint, int CompletedGames, DateTimeOffset? NextDue);

/// <summary>Only this worker advances matches. All views consume immutable snapshots.</summary>
public sealed class LocalConnector : IDisposable
{
    readonly object gate = new();
    CancellationTokenSource? stop;
    Task? worker;
    bool disposed;
    ConnectorSnapshot snapshot = new(false, "Disconnected", "停止中");
    public ConnectorSnapshot Snapshot => Volatile.Read(ref snapshot);
    public bool IsRunning { get { lock (gate) return worker is { IsCompleted: false }; } }
    public void Start(ConnectorSettings input)
    {
        input.Validate(true);
        var settings = input with { White = input.White! with { Options = input.White.Options is null ? null : new Dictionary<string,string>(input.White.Options) }, Black = input.Black! with { Options = input.Black.Options is null ? null : new Dictionary<string,string>(input.Black.Options) } };
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (worker is {IsCompleted:false}) throw new InvalidOperationException("既に連続対局中です。");
            Directory.CreateDirectory(settings.OutputDirectory);
            // A process-wide/background worker must not share one record/schedule shelf.
            var ownership = new FileStream(Path.Combine(settings.OutputDirectory, ".connector.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            stop?.Dispose(); stop = new(); var token = stop.Token;
            Volatile.Write(ref snapshot, new(true, "Waiting", "連続対局を準備しています…"));
            worker = Task.Run(() => Run(settings, ownership, token));
        }
    }
    async Task Run(ConnectorSettings settings, FileStream ownership, CancellationToken token)
    {
        settings.PublishRecordFolders();
        LocalMatch? match = null; Exception? failure = null;
        string statePath = Path.Combine(settings.OutputDirectory, "connector-state.json");
        string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { settings.White, settings.Black, settings.SwapColors, settings.MoveMilliseconds, settings.MaxPlies }, ConnectorSettings.Json))));
        try
        {
            Schedule schedule = new(1, fingerprint, 0, null);
            if (File.Exists(statePath))
            {
                var saved = JsonSerializer.Deserialize<Schedule>(File.ReadAllText(statePath), ConnectorSettings.Json) ?? throw new InvalidDataException("次局予定が空です。");
                if (saved.SchemaVersion != 1 || saved.CompletedGames < 0) throw new InvalidDataException("次局予定の形式が不正です。");
                if (saved.Fingerprint == fingerprint) schedule = saved;
            }
            int sessionGames = 0;
            while (!token.IsCancellationRequested)
            {
                if (schedule.NextDue is {} due && DateTimeOffset.UtcNow < due)
                {
                    Volatile.Write(ref snapshot, Snapshot with { IsRunning = true, Phase = "Waiting", Status = "次局 " + due.ToLocalTime().ToString("MM/dd HH:mm:ss"), CompletedGames = schedule.CompletedGames, NextDue = due });
                    await Task.Delay(100, token); continue;
                }
                bool swap = settings.SwapColors && schedule.CompletedGames % 2 != 0;
                var white = swap ? settings.Black! : settings.White!; var black = swap ? settings.White! : settings.Black!;
                match = new(new(white.Spec(), black.Spec(), settings.MoveMilliseconds, settings.MaxPlies, settings.OutputDirectory));
                while (match.Result is null)
                {
                    token.ThrowIfCancellationRequested(); match.Tick();
                    Volatile.Write(ref snapshot, new(true, match.IsInitializing ? "Waiting" : "Playing", match.Status, schedule.CompletedGames, null, match.Position.Board, match.Moves.Count, white.Name, black.Name, match.ProcessId(true), match.ProcessId(false), match.Result, match.DirectoryPath));
                    await Task.Delay(20, token);
                }
                await match.DisposeAsync();
                if (match.Result == "*") throw new IOException(match.Termination);
                double delay = settings.IntervalSeconds + (Random.Shared.NextDouble() * 2 - 1) * settings.JitterSeconds;
                schedule = schedule with { CompletedGames = checked(schedule.CompletedGames + 1), NextDue = DateTimeOffset.UtcNow.AddSeconds(delay) };
                ConnectorSettings.Atomic(statePath, schedule);
                Volatile.Write(ref snapshot, Snapshot with { CompletedGames = schedule.CompletedGames, Result = match.Result, Status = match.Status, WhitePid = null, BlackPid = null, NextDue = schedule.NextDue });
                match = null;
                if (settings.MaxGames > 0 && ++sessionGames >= settings.MaxGames) break;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) when (e is not OutOfMemoryException) { failure = e; }
        finally
        {
            try { if (match is not null) { await match.DisposeAsync(); Volatile.Write(ref snapshot, Snapshot with { Result = match.Result, Board = match.Position.Board, MoveNumber = match.Moves.Count, RecordDirectory = match.DirectoryPath }); } }
            catch (Exception e) when (e is not OutOfMemoryException) { failure ??= e; }
            ownership.Dispose();
            Volatile.Write(ref snapshot, Snapshot with { IsRunning = false, Phase = failure is null ? "Disconnected" : "Error", Status = failure is null ? token.IsCancellationRequested ? "停止しました（エンジン停止・棋譜保存済み）" : "指定局数が完了しました" : failure.Message, WhitePid = null, BlackPid = null });
        }
    }
    public async Task StopAsync()
    {
        Task? pending;
        lock (gate)
        {
            pending = worker;
            if (pending is {IsCompleted:false}) { stop!.Cancel(); Volatile.Write(ref snapshot, Snapshot with { Phase = "Stopping", Status = "エンジンを停止・棋譜を保存しています…" }); }
        }
        if (pending is not null) await pending.ConfigureAwait(false);
    }
    public void Dispose()
    {
        lock (gate) { if (disposed) return; disposed = true; }
        StopAsync().GetAwaiter().GetResult(); stop?.Dispose();
    }
}
