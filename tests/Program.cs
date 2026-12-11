using System.Diagnostics;
using System.Text.Json;
using GameOasis.Shared.LocalApplications;
using OasisChess;

if (args is ["--fake-uci", var mode])
{
    string? input;
    int ply = 0;
    while ((input = Console.ReadLine()) is not null)
    {
        if (input == "uci" && mode != "silent") Console.WriteLine("id name Test UCI\noption name MaxDepth type spin default 1 min 1 max 32\nuciok");
        if (input == "isready") Console.WriteLine("readyok");
        if (input.StartsWith("position startpos")) { var words = input.Split(' '); int start = Array.IndexOf(words,"moves"); ply = start < 0 ? 0 : words.Length - start - 1; }
        if (input.StartsWith("go "))
        {
            if (mode == "illegal") Console.WriteLine("bestmove e2e5");
            else if (mode == "missing") Console.WriteLine("bestmove");
            else if (mode == "crash") return;
            else if (mode == "valid") Console.WriteLine("bestmove e2e4");
            else if (mode == "mate") Console.WriteLine("bestmove " + new[]{"f2f3","e7e5","g2g4","d8h4"}[ply]);
            else if (mode == "repeat") Console.WriteLine("bestmove " + new[]{"g1f3","g8f6","f3g1","f6g8"}[ply%4]);
        }
        if (input == "quit") return;
    }
    return;
}

void Require(bool ok, string name) { if (!ok) throw new Exception(name); Console.WriteLine("PASS " + name); }
var scratch = Path.GetFullPath(Path.Combine("artifacts", "checks-" + Guid.NewGuid().ToString("N")));
Directory.CreateDirectory(scratch);
EngineSpec Fake(string mode) => new("Test " + mode, typeof(EngineSpec).Assembly.Location, "--fake-uci " + mode);
async Task Pump(LocalMatch m)
{
    while (m.Result is null) { m.Tick(); await m.WaitForWork(); }
}
async Task CheckFailure(string mode, string expected)
{
    var m = new LocalMatch(new(Fake(mode), Fake("valid"), 1, 4, scratch));
    await Pump(m);
    Require(m.Termination.Contains(expected), mode + " classified: " + m.Termination);
    var ids = new[] { m.ProcessId(true), m.ProcessId(false) };
    await m.DisposeAsync(); await m.DisposeAsync();
    Require(ids.Where(id => id.HasValue).All(id => !Alive(id!.Value)), mode + " engines stopped, dispose idempotent");
}
bool Alive(int id) { try { using var p = Process.GetProcessById(id); return !p.HasExited; } catch (ArgumentException) { return false; } }

await CheckFailure("illegal", "反則負け");
await CheckFailure("missing", "エラー");
await CheckFailure("crash", "エラー");
await CheckFailure("hang", "期限超過");
foreach (var (terminalMode, expected, count) in new[] { ("mate", "0-1", 4), ("repeat", "1/2-1/2", 16) })
{
    var terminal = new LocalMatch(new(Fake(terminalMode), Fake(terminalMode), 1, 64, scratch));
    await Pump(terminal); Require(terminal.Result == expected && terminal.Moves.Count == count, terminalMode + " host adjudication");
    await terminal.DisposeAsync();
}
var cancelMatch = new LocalMatch(new(Fake("silent"), Fake("valid"), 1, 4, scratch));
await Task.Delay(100); cancelMatch.Stop(); await cancelMatch.DisposeAsync();
Require(cancelMatch.Termination == "中断" && cancelMatch.EnginesStopped, "cancel during UCI initialization");
var human = new LocalMatch(new(null, Fake("valid"), 1, 4, scratch));
await human.WaitForWork(); human.Tick();
Require(human.HumanTurn, "human white turn");
human.HumanMove(human.Position.Legal().Single(m => LocalMatch.Text(m) == "e2e4"));
Require(human.UciMoves.SequenceEqual(new[] { "e2e4" }), "human move enters canonical record");
human.Stop(); await human.DisposeAsync();

var request = new LocalApplicationRequest(1, "test", [new("blik", "Blik", "engine.exe", "--arg", "folder", ["uci"]), new("go", "Go", "go.exe", "", null, ["gtp"])], [new("entry", "Depth 1", "blik", new Dictionary<string, string> { ["MaxDepth"] = "1" })]);
var candidates = EngineSpec.FromRequest(request);
Require(candidates.Count == 2 && candidates[0].Options!["MaxDepth"] == "1" && candidates[0].Arguments == "--arg", "launch contract projects UCI engines and entry options");
var basePath = AppContext.BaseDirectory;
File.WriteAllText(Path.Combine(basePath, "local-app.json"), JsonSerializer.Serialize(new LocalApplicationManifest(1, "chess-test", "Chess", "Test", Path.GetFileName(typeof(EngineSpec).Assembly.Location)), LocalApplicationRequest.Json));
var catalogPath = Path.Combine(scratch, "host", "local-applications.local.json");
Directory.CreateDirectory(Path.GetDirectoryName(catalogPath)!);
File.WriteAllText(catalogPath, "[{\"id\":\"existing\",\"title\":\"Existing\",\"caption\":\"Keep\",\"manifestPath\":\"existing.json\"}]");
Registration.Register(Path.GetDirectoryName(catalogPath)!); Registration.Register(Path.GetDirectoryName(catalogPath)!);
var registrations = new LocalApplicationCatalog(catalogPath).Load();
Require(registrations.Count == 2 && registrations[0].Id == "existing", "registration preserves other playrooms and is idempotent");

if (args.Length == 1)
{
    var engine = new EngineSpec("KifuwarabeChessBlik", Path.GetFullPath(args[0]), Options: new Dictionary<string, string> { ["MaxDepth"] = "1" });
    var real = new LocalMatch(new(engine, engine, 20, 8, scratch));
    await Pump(real);
    Require(real.Result == "1/2-1/2" && real.Moves.Count == 8, "real Blik versus Blik, 8 legal plies");
    Require(real.ProcessId(true) != real.ProcessId(false), "separate engine processes for each seat");
    await real.DisposeAsync();
    Require(File.ReadAllText(Path.Combine(real.DirectoryPath, "game.pgn")).Contains("1/2-1/2") && File.ReadAllText(Path.Combine(real.DirectoryPath, "white-uci.log")).Contains("setoption name MaxDepth value 1"), "PGN, metadata and UCI log saved");
}
Console.WriteLine("CHECK_OUTPUT=" + scratch);
