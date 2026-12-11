using System.Diagnostics;
using System.Text.Json;
using GameOasis.Shared.Gui.Connectors;
using Microsoft.Xna.Framework;
using OasisChess.Connectors.Local;
using StationeryUI.MonoGame;
using StationeryUI.Platform;
using Color=Microsoft.Xna.Framework.Color;
using Point=Microsoft.Xna.Framework.Point;

if(args is ["--fake-uci",var mode])
{
    string? line;
    while((line=Console.ReadLine()) is not null)
    {
        if(line=="uci" && mode!="silent")Console.WriteLine("id name Test\nuciok");
        if(line=="isready")Console.WriteLine("readyok");
        if(line.StartsWith("go ") && mode=="crash")return;
        if(line=="quit")return;
    }
    return;
}
if(args.Length!=3)throw new ArgumentException("Expected package-directory Blik.exe host-directory");
string package=Path.GetFullPath(args[0]),engine=Path.GetFullPath(args[1]),hostRoot=Path.GetFullPath(args[2]);
string output=Path.GetFullPath(Path.Combine("artifacts","connector-check-"+Guid.NewGuid().ToString("N")));Directory.CreateDirectory(output);
void Require(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);}
async Task Until(Func<bool> condition,TimeSpan? timeout=null)
{
    var watch=Stopwatch.StartNew();
    while(!condition()){if(watch.Elapsed>(timeout??TimeSpan.FromMinutes(3)))throw new TimeoutException("Connector check timeout");await Task.Delay(20);}
}
bool Alive(int id){try{using var p=Process.GetProcessById(id);return !p.HasExited;}catch(ArgumentException){return false;}}
ChessEngine Fake(string mode)=>new("Fake",typeof(Clipboard).Assembly.Location,"--fake-uci "+mode);
using(var cancel=new LocalConnector())
{
    var settings=new ConnectorSettings{White=Fake("silent"),Black=Fake("silent"),OutputDirectory=Path.Combine(output,"cancel"),MoveMilliseconds=1,MaxPlies=4,IntervalSeconds=.1,JitterSeconds=0};
    cancel.Start(settings);await Task.Delay(150);
    using var duplicate=new LocalConnector();
    try{duplicate.Start(settings);throw new Exception("Duplicate worker accepted");}catch(IOException){Console.WriteLine("PASS output ownership prevents duplicate worker");}
    var watch=Stopwatch.StartNew();await cancel.StopAsync();
    Require(!cancel.IsRunning && watch.Elapsed<TimeSpan.FromSeconds(10),"stop while UCI initialization is pending");
    Require(cancel.Snapshot.Result=="*","interrupted game saved separately");
    var interrupted=Directory.GetFiles(settings.OutputDirectory,"game.json",SearchOption.AllDirectories).Single();
    using var record=JsonDocument.Parse(File.ReadAllText(interrupted));
    Require(record.RootElement.GetProperty("result").GetString()=="*","interruption persisted");
}
using(var failed=new LocalConnector())
{
    failed.Start(new(){White=Fake("crash"),Black=Fake("crash"),OutputDirectory=Path.Combine(output,"failure"),MoveMilliseconds=1,MaxPlies=4,IntervalSeconds=.1,JitterSeconds=0,MaxGames=1});
    await Until(()=>!failed.IsRunning);
    Require(failed.Snapshot.Phase=="Error" && failed.Snapshot.CompletedGames==0,"engine crash stops worker and does not count a game");
}
string records=Path.Combine(output,"records");
string settingsPath=Path.Combine(output,"settings.local.json");
new ConnectorSettings{WhiteId="entry:a",BlackId="entry:b",OutputDirectory=records,MoveMilliseconds=20,MaxPlies=4,MaxGames=2,IntervalSeconds=.1,JitterSeconds=0}.Save(settingsPath);
Environment.SetEnvironmentVariable("GAMEOASIS_DATA_DIRECTORY",Path.Combine(output,"lobby"));
string loadedSettings=ConnectorSettings.DefaultPath;Directory.CreateDirectory(Path.GetDirectoryName(loadedSettings)!);File.Copy(settingsPath,loadedSettings);
using var loaded=ConnectorGuiModuleLoader.LoadOwned(Path.Combine(package,"connector.json"))??throw new Exception("Missing GUI module");
var module=loaded.Module;
Func<ConnectorActivity>? activity=null;Func<Task>? stop=null;Action? dispose=null;
StationeryDrawingTools? drawing=null;
module.Initialize(new ConnectorGuiContext
{
    Drawing=()=>drawing??throw new Exception("Background worker must not draw"),DrawBackground=()=>drawing!.FillRectangle(new(0,0,1920,1080),new Color(6,20,17)),
    Clipboard=new Clipboard(),OpenFile=(_,_)=>settingsPath,
    Engines=()=>[new("blik","Blik",engine,Path.GetDirectoryName(engine),"")],
    Entries=()=>[new("a","Seat A",true,"blik",new Dictionary<string,string>{{"MaxDepth","1"}},[]),new("b","Seat B",true,"blik",new Dictionary<string,string>{{"MaxDepth","2"}},[])],
    Identities=()=>throw new Exception("Chess must not read remote credentials"),FindConnector=_=>null,
    OpenServerSelector=(_,_,_,_)=>{},ReturnToLobby=()=>{},ShowMessage=(_,_)=>{},Log=(_,_)=>{},
    RegisterConnection=(_,a,s,d)=>{activity=a;stop=s;dispose=d;},CanStart=_=>true,Started=(_,_)=>{}
});
module.Open();module.Click(new Point(200,750));module.Hide();
await Until(()=>!module.IsRunning);
Require(activity!().Phase!="Error","actual host ABI loads GUI module and runs hidden");
using(var state=JsonDocument.Parse(File.ReadAllText(Path.Combine(records,"connector-state.json"))))
    Require(state.RootElement.GetProperty("completedGames").GetInt32()==2,"two hidden UCI games complete without update or drawing calls");
var games=Directory.GetFiles(records,"game.json",SearchOption.AllDirectories).OrderBy(p=>p).ToArray();Require(games.Length==2,"two independent game records");
for(int i=0;i<games.Length;i++)
{
    using var record=JsonDocument.Parse(File.ReadAllText(games[i]));var root=record.RootElement;
    string white=root.GetProperty("settings").GetProperty("White").GetProperty("Name").GetString()!;
    Require(white.StartsWith(i==0?"Seat A":"Seat B"),"white/black exchanged for game "+(i+1));
    var pids=root.GetProperty("engines").EnumerateArray().Select(e=>e.GetProperty("ProcessId").GetInt32()).ToArray();
    Require(pids.Distinct().Count()==2 && pids.All(id=>!Alive(id)),"distinct seat processes reaped for game "+(i+1));
    Require(File.ReadAllText(Path.Combine(Path.GetDirectoryName(games[i])!,"white-uci.log")).Contains("setoption name MaxDepth value "+(i==0?"1":"2")),"entry options applied to correct seat");
}
module.OpenConnection("chess-local",true);Require(module.ScreenPath.EndsWith("Watch"),"connection status can reopen observation");
Capture.Run(Path.Combine(hostRoot,"Content"),output,module,d=>drawing=d);
Console.WriteLine("PASS host drawing of connector and observation screens");
module.Hide();await stop!();Require(!module.IsRunning,"connection stop callback completes");
// Reopen a persisted future schedule; a stop must not launch a catch-up game.
using(var waiting=new LocalConnector())
{
    var s=new ConnectorSettings{White=new("A",engine),Black=new("B",engine),OutputDirectory=Path.Combine(output,"waiting"),MoveMilliseconds=10,MaxPlies=2,MaxGames=1,IntervalSeconds=60,JitterSeconds=0};
    waiting.Start(s);await Until(()=>!waiting.IsRunning);Require(waiting.Snapshot.CompletedGames==1,"first scheduled game complete");
    waiting.Start(s);await Task.Delay(300);Require(waiting.IsRunning && waiting.Snapshot.Phase=="Waiting" && waiting.Snapshot.WhitePid is null,"restart honors saved next-game time");await waiting.StopAsync();
}
dispose!();Console.WriteLine("CONNECTOR_CHECK_OUTPUT="+output);

sealed class Clipboard:IClipboardService
{
    public bool TrySetText(string value)=>false;
    public bool TryGetText(out string value){value="";return false;}
}
