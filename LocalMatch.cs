using System.Text;
using System.Text.Json;

namespace OasisChess;

sealed class LocalMatch : IAsyncDisposable
{
    readonly MatchSettings settings;
    readonly CancellationTokenSource cancellation = new();
    readonly UciClient?[] clients = new UciClient?[2];
    readonly List<string> san = [];
    readonly List<string> keys = [new Position().Key];
    readonly DateTimeOffset started = DateTimeOffset.Now;
    Task<string?>? pending;
    bool initialized, saved;
    Task? shutdown;
    public Position Position { get; private set; } = new();
    public List<Move> Moves { get; } = [];
    public List<string> UciMoves { get; } = [];
    public string Status { get; private set; } = "エンジン起動待ち（最大2分・停止できます）";
    public string? Result { get; private set; }
    public string? RecordStorageError { get; private set; }
    readonly bool reportRecordFailures;
    public string Termination { get; private set; } = "";
    public string DirectoryPath { get; }
    public bool EnginesStopped { get; private set; }
    public bool IsInitializing => !initialized && Result is null;
    public bool HumanTurn => initialized && Result is null && pending is null && Engine(Position.White) is null;
    EngineSpec? Engine(bool white) => white ? settings.White : settings.Black;
    public string Name(bool white) => Engine(white)?.Name ?? "あなた";
    public int? ProcessId(bool white) => clients[white ? 0 : 1]?.ProcessId;
    internal static string DefaultRecordRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OasisChess", "LocalMatch", "Records");

    public LocalMatch(MatchSettings settings, string? leagueRecordDirectory = null)
    {
        if (settings.White is null && settings.Black is null) throw new ArgumentException("一方以上のエンジンを選んでください。");
        if (settings.MoveMilliseconds is < 1 or > 600000 || settings.MaxPlies is < 1 or > 10000) throw new ArgumentException("対局設定の範囲外です。");
        this.settings = settings;
        reportRecordFailures = leagueRecordDirectory is not null;
        DirectoryPath = leagueRecordDirectory ?? Path.Combine(settings.OutputDirectory ?? DefaultRecordRoot, started.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8]);
        try { Directory.CreateDirectory(DirectoryPath); }
        catch (Exception error) when (reportRecordFailures && (error is IOException or UnauthorizedAccessException))
        {
            RecordStorageError = error.Message;
            return;
        }
        Save();
        if (RecordStorageError is not null) return;
        pending = Task.Run(async () =>
        {
            foreach (bool white in new[] { true, false })
            {
                cancellation.Token.ThrowIfCancellationRequested();
                if (Engine(white) is { } spec)
                {
                    var client = new UciClient(spec, Path.Combine(DirectoryPath, white ? "white-uci.log" : "black-uci.log"));
                    clients[white ? 0 : 1] = client;
                    await client.Initialize(cancellation.Token);
                }
            }
            return (string?)null;
        });
    }
    public static string Text(Move m) => Move.Square(m.From) + Move.Square(m.To) + (m.Promotion == ' ' ? "" : char.ToLowerInvariant(m.Promotion));
    public void Tick()
    {
        if (Result is not null || RecordStorageError is not null) return;
        if (pending is { IsCompleted: false }) return;
        if (pending is not null)
        {
            var done = pending; pending = null;
            try
            {
                string? response = done.GetAwaiter().GetResult();
                if (!initialized) { initialized = true; Status = "対局開始"; }
                else
                {
                    var legal = Position.Legal().Where(m => Text(m) == response).ToArray();
                    if (legal.Length != 1) { Finish(Position.White ? "0-1" : "1-0", "反則負け: " + response); return; }
                    Commit(legal[0]);
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            { Finish("*", e is OperationCanceledException ? "エラー: エンジン応答期限超過" : "エラー: " + e.GetBaseException().Message); return; }
        }
        if (Result is not null) return;
        if (Position.Legal().Any() == false)
        { Finish(Position.Check ? Position.White ? "0-1" : "1-0" : "1/2-1/2", Position.Check ? "チェックメイト" : "ステイルメイト"); return; }
        if (Position.BareMaterial || Position.Quiet >= 150 || keys.Count(k => k == Position.Key) >= 5)
        { Finish("1/2-1/2", Position.BareMaterial ? "戦力不足" : Position.Quiet >= 150 ? "75手ルール" : "同一局面5回"); return; }
        if (Moves.Count >= settings.MaxPlies) { Finish("1/2-1/2", "設定手数上限"); return; }
        if (Engine(Position.White) is not null)
        {
            Status = (Position.White ? "白" : "黒") + "の思考中";
            var client = clients[Position.White ? 0 : 1]!;
            pending = client.Choose(UciMoves.ToArray(), settings.MoveMilliseconds, cancellation.Token).ContinueWith<string?>(t => t.GetAwaiter().GetResult(), TaskScheduler.Default);
        }
        else Status = (Position.White ? "白" : "黒") + "を指してください";
    }
    public void HumanMove(Move move)
    {
        if (!HumanTurn || !Position.Legal().Contains(move)) throw new InvalidOperationException("今はその手を指せません。");
        Commit(move);
    }
    void Commit(Move move)
    {
        var next = Position.Play(move);
        san.Add(Position.Notation(move, Position.Legal().ToArray(), next));
        Moves.Add(move); UciMoves.Add(Text(move)); Position = next; keys.Add(next.Key); Save();
    }
    public void Stop() { if (Result is null) Finish("*", "中断"); if (!cancellation.IsCancellationRequested) cancellation.Cancel(); }
    void Finish(string result, string reason) { Result = result; Termination = reason; Status = reason + "  " + result; Save(); }
    void Save()
    {
        try { SaveRecord(); }
        catch (Exception error) when (reportRecordFailures && (error is IOException or UnauthorizedAccessException))
        {
            RecordStorageError = error.Message;
        }
    }
    void SaveRecord()
    {
        static string Escape(string value) => value.Replace('\\', '/').Replace('"', '\'').Replace('\r', ' ').Replace('\n', ' ');
        var pgn = new StringBuilder();
        foreach (var tag in new[] { ("Event", "OasisChess Local Match"), ("Site", "Local"), ("Date", started.ToString("yyyy.MM.dd")), ("Round", "1"), ("White", Name(true)), ("Black", Name(false)), ("Result", Result ?? "*"), ("Termination", Termination) })
            pgn.AppendLine($"[{tag.Item1} \"{Escape(tag.Item2)}\"]");
        pgn.AppendLine();
        for (int i = 0; i < san.Count; i++) { if (i % 2 == 0) pgn.Append($"{i / 2 + 1}. "); pgn.Append(san[i]).Append(' '); }
        pgn.AppendLine(Result ?? "*");
        Atomic("game.pgn", pgn.ToString());
        Atomic("game.json", JsonSerializer.Serialize(new { schemaVersion = 1, startedAt = started, settings, moves = UciMoves, result = Result ?? "*", termination = Termination,
            engines = clients.Select(c => c is null ? null : new { c.Name, c.ProcessId, c.BinarySha256 }).ToArray() }, new JsonSerializerOptions { WriteIndented = true }));
        saved = true;
    }
    void Atomic(string name, string text)
    {
        string path = Path.Combine(DirectoryPath, name); File.WriteAllText(path + ".tmp", text); File.Move(path + ".tmp", path, true);
    }
    public async Task WaitForWork() { if (pending is not null) try { await pending; } catch (Exception e) when (e is not OutOfMemoryException) { } }
    public ValueTask DisposeAsync() => new(shutdown ??= Shutdown());
    async Task Shutdown()
    {
        if (RecordStorageError is null) Stop();
        else cancellation.Cancel();
        await WaitForWork();
        foreach (var client in clients) if (client is not null) await client.DisposeAsync();
        EnginesStopped = true;
        if (saved && RecordStorageError is null) Save();
        cancellation.Dispose();
    }
}
