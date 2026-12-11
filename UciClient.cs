using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace OasisChess;

sealed class UciClient : IAsyncDisposable
{
    readonly Process process;
    readonly StreamWriter log;
    readonly Task errors;
    readonly CancellationTokenSource lifetime = new();
    readonly EngineSpec spec;
    long logged;
    public string Name { get; private set; } = "";
    public int ProcessId { get; }
    public string BinarySha256 { get; }
    public UciClient(EngineSpec spec, string logPath)
    {
        this.spec = spec;
        string path = Resolve(spec.Executable);
        string binary = Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.ChangeExtension(path, ".dll")) ? Path.ChangeExtension(path, ".dll") : path;
        using (var file = File.OpenRead(binary)) BinarySha256 = Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
        var start = new ProcessStartInfo { FileName = path, Arguments = spec.Arguments,
            WorkingDirectory = string.IsNullOrWhiteSpace(spec.WorkingDirectory) ? Path.GetDirectoryName(path) : Path.GetFullPath(spec.WorkingDirectory),
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        if (Path.GetExtension(path).Equals(".dll", StringComparison.OrdinalIgnoreCase))
        { start.FileName = "dotnet"; start.Arguments = $"\"{path}\" {spec.Arguments}"; }
        log = new StreamWriter(logPath) { AutoFlush = true };
        try { process = Process.Start(start) ?? throw new IOException("エンジンを起動できません。"); }
        catch { log.Dispose(); throw; }
        ProcessId = process.Id;
        errors = DrainErrors();
    }
    static string Resolve(string path)
    {
        if (File.Exists(path)) return Path.GetFullPath(path);
        if (Path.GetFileName(path) == path)
            foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
                foreach (string suffix in new[] { "", ".exe" })
                    if (File.Exists(Path.Combine(directory.Trim('"'), path + suffix))) return Path.GetFullPath(Path.Combine(directory.Trim('"'), path + suffix));
        throw new FileNotFoundException("エンジンが見つかりません。", path);
    }
    void Log(string line)
    {
        lock (log) if (logged < 4 * 1024 * 1024) { log.WriteLine($"{DateTimeOffset.Now:O} {line}"); logged += line.Length; }
    }
    async Task DrainErrors()
    {
        var buffer = new char[1024];
        try { int n; while ((n = await process.StandardError.ReadAsync(buffer, lifetime.Token)) > 0) Log("stderr " + new string(buffer, 0, n)); }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
    }
    async Task Send(string command, CancellationToken token)
    {
        if (command.Contains('\n') || command.Contains('\r')) throw new FormatException("UCI コマンドに改行は使えません。");
        Log("> " + command);
        await process.StandardInput.WriteLineAsync(command.AsMemory(), token).WaitAsync(token);
        await process.StandardInput.FlushAsync(token).WaitAsync(token);
    }
    async Task<string> Line(CancellationToken token)
    {
        var text = new StringBuilder(); var one = new char[1];
        while (true)
        {
            if (await process.StandardOutput.ReadAsync(one, token).AsTask().WaitAsync(token) == 0) throw new IOException("エンジンが応答前に終了しました。");
            if (one[0] == '\n') { string line = text.ToString().TrimEnd('\r'); Log("< " + line); return line; }
            if (text.Length >= 65536) throw new IOException("UCI 応答が長すぎます。");
            text.Append(one[0]);
        }
    }
    public async Task Initialize(CancellationToken cancellation)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromMinutes(2)); var token = deadline.Token;
        var options = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await Send("uci", token);
        while (true)
        {
            string line = await Line(token);
            if (line.StartsWith("id name ")) Name = line[8..];
            if (line.StartsWith("option name ") && line.IndexOf(" type ", StringComparison.Ordinal) is int end && end > 12) options.Add(line[12..end]);
            if (line == "uciok") break;
        }
        foreach (var pair in spec.Options ?? new Dictionary<string, string>())
        {
            if (!options.Contains(pair.Key)) throw new IOException("エンジンがオプションに対応していません: " + pair.Key);
            await Send($"setoption name {pair.Key} value {pair.Value}", token);
        }
        await Send("isready", token);
        while (await Line(token) != "readyok") { }
        await Send("ucinewgame", token);
        await Send("isready", token);
        while (await Line(token) != "readyok") { }
    }
    public async Task<string> Choose(IReadOnlyList<string> moves, int milliseconds, CancellationToken cancellation)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromMilliseconds(milliseconds + 5000)); var token = deadline.Token;
        await Send("position startpos" + (moves.Count > 0 ? " moves " + string.Join(' ', moves) : ""), token);
        await Send("go movetime " + milliseconds, token);
        while (true)
        {
            var parts = (await Line(token)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 0 && parts[0] == "bestmove")
                return parts.Length >= 2 ? parts[1] : throw new IOException("bestmove に着手がありません。");
        }
    }
    public async ValueTask DisposeAsync()
    {
        try
        {
            using var grace = new CancellationTokenSource(500);
            if (!process.HasExited)
            {
                await Send("stop", grace.Token); await Send("quit", grace.Token);
                await process.WaitForExitAsync(grace.Token);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or InvalidOperationException or ObjectDisposedException) { }
        finally
        {
            try { if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); } }
            finally { lifetime.Cancel(); await errors; process.Dispose(); lifetime.Dispose(); log.Dispose(); }
        }
    }
}
