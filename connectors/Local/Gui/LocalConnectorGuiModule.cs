using GameOasis.Shared.Connectors;
using GameOasis.Shared.Gui.Connectors;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace OasisChess.Connectors.Local.Gui;

public sealed class LocalConnectorGuiModule : IConnectorGuiModule, IDisposable
{
    public const string ConnectorId = "io.github.muzudho.oasischess.connectors.local";
    public const string ConnectionId = "chess-local";
    readonly LocalConnector connector = new();
    readonly string settingsPath;
    ConnectorGuiContext host = null!;
    ConnectorSettings settings = new();
    sealed record Candidate(string Id, ChessEngine Engine);
    List<Candidate> candidates = [];
    string? message;
    bool watching;
    KeyboardState previous;
    static readonly Rectangle StartButton = new(170,720,410,64), StopButton = new(610,720,300,64), WatchButton = new(940,720,300,64), LobbyButton = new(1430,130,300,64), BackButton = new(1430,220,300,64);
    static readonly Rectangle WhiteButton = new(170,330,1450,64), BlackButton = new(170,420,1450,64), ImportButton = new(170,610,650,64), RefreshButton = new(860,610,500,64);
    public LocalConnectorGuiModule() : this(ConnectorSettings.DefaultPath) { }
    public LocalConnectorGuiModule(string settingsPath) => this.settingsPath = Path.GetFullPath(settingsPath);
    public string Id => ConnectorId;
    public string Title => "チェスローカル対局コネクター";
    public string Caption => "登録済み UCI エンジンの連続対局・停止・観戦";
    public bool IsOpen { get; private set; }
    public bool IsRunning => connector.IsRunning;
    public string ScreenPath => watching ? "Connectors/Chess/Watch" : "Connectors/Chess/Connection";
    public string Breadcrumb => "LOBBY > CHESS > " + (watching ? "WATCH" : "LOCAL MATCH");
    public IReadOnlyList<ConnectorProfileFile> ProfileFiles => [new(settingsPath,"ChessConnector/settings.local.json")];
    public void Initialize(ConnectorGuiContext context)
    {
        host = context;
        host.RegisterConnection(ConnectionId, Activity, connector.StopAsync, Dispose);
        try { settings = ConnectorSettings.Load(settingsPath); settings.Validate(); settings.PublishRecordFolders(); }
        catch (Exception e) when (e is not OutOfMemoryException) { message = "設定を確認してください: " + e.Message; }
    }
    ConnectorActivity Activity()
    {
        var state = connector.Snapshot;
        return new(connector.IsRunning,state.Phase,state.Status,state.MoveNumber,state.Board is not null);
    }
    void Refresh()
    {
        candidates = [];
        var engines = host.Engines();
        foreach (var entry in host.Entries().Where(e => e.IsComputer))
            if (engines.FirstOrDefault(e => e.Id == entry.EngineId) is {} e)
                candidates.Add(new("entry:" + entry.Id, new(entry.Name + " / " + e.Name,e.Executable,e.Arguments,e.Directory,new Dictionary<string,string>(entry.Options))));
        candidates.AddRange(engines.Select(e => new Candidate("engine:" + e.Id,new(e.Name,e.Executable,e.Arguments,e.Directory))));
        candidates = candidates.OrderByDescending(c => c.Engine.Name.Contains("Blik",StringComparison.OrdinalIgnoreCase) || c.Engine.Name.Contains("Chess",StringComparison.OrdinalIgnoreCase)).ToList();
        if (settings.White is {} w) candidates.Add(new("configured:white",w));
        if (settings.Black is {} b) candidates.Add(new("configured:black",b));
        string Choose(string id, string fallback) => candidates.Any(c => c.Id == id) ? id : candidates.Any(c => c.Id == fallback) ? fallback : candidates.FirstOrDefault()?.Id ?? "";
        settings = settings with { WhiteId = Choose(settings.WhiteId,"configured:white"), BlackId = Choose(settings.BlackId,"configured:black") };
    }
    Candidate? Selected(bool white) => candidates.FirstOrDefault(c => c.Id == (white ? settings.WhiteId : settings.BlackId));
    public void Open() { IsOpen = true; watching = false; Refresh(); }
    public void Hide() { IsOpen = false; watching = false; }
    public bool OpenConnection(string id, bool watch)
    { if (id != ConnectionId) return false; IsOpen = true; watching = watch; return true; }
    public void Click(Point point)
    {
        try
        {
            if (LobbyButton.Contains(point)) { Hide(); host.ReturnToLobby(); return; }
            if (watching) { if (BackButton.Contains(point)) watching = false; return; }
            if (StopButton.Contains(point)) { _ = connector.StopAsync(); return; }
            if (WatchButton.Contains(point)) { watching = connector.Snapshot.Board is not null; return; }
            if (connector.IsRunning) return;
            if (WhiteButton.Contains(point) || BlackButton.Contains(point))
            {
                if (candidates.Count == 0) { message = "UCI エンジンをゲームオアシスに登録してください。"; return; }
                bool white = WhiteButton.Contains(point);
                int i = candidates.FindIndex(c => c.Id == (white ? settings.WhiteId : settings.BlackId));
                string id = candidates[(i + 1) % candidates.Count].Id;
                settings = white ? settings with { WhiteId = id } : settings with { BlackId = id };
            }
            else if (RefreshButton.Contains(point)) { Refresh(); message = "エンジン・エントリー一覧を更新しました。"; }
            else if (ImportButton.Contains(point))
            {
                if (host.OpenFile("チェスコネクター設定",["*.json"]) is {} path)
                { var loaded = ConnectorSettings.Load(path); loaded.Validate(); settings = loaded; Refresh(); message = "設定を読み込みました。"; }
            }
            else if (StartButton.Contains(point))
            {
                if (!host.CanStart(ConnectionId)) throw new InvalidOperationException("停止処理の完了を待ってください。");
                var white = Selected(true)?.Engine ?? throw new InvalidOperationException("白の UCI エンジンを選んでください。");
                var black = Selected(false)?.Engine ?? throw new InvalidOperationException("黒の UCI エンジンを選んでください。");
                var run = settings with { White = white, Black = black };
                run.Validate(true); settings.Save(settingsPath); connector.Start(run);
                host.Started(ConnectionId,new(Title,"チェス","ローカル / UCI",white.Name + " 対 " + black.Name));
                host.Log("チェス連続対局開始","白黒別プロセス"); message = null;
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException) { message = e.Message; host.Log("チェスコネクター操作失敗",e.GetType().Name); }
    }
    public void UpdateKeyboard(KeyboardState keyboard,GameTime time,bool acceptsInput)
    {
        if (IsOpen && acceptsInput && keyboard.IsKeyDown(Keys.Escape) && previous.IsKeyUp(Keys.Escape))
        { if (watching) watching = false; else { Hide(); host.ReturnToLobby(); } }
        previous = keyboard;
    }
    public bool TryInputCharacter(char value) => false;
    public void Draw(Point physicalMouse)
    {
        var state = connector.Snapshot; var d = host.Drawing(); var mouse = d.ToVirtualPoint(physicalMouse);
        d.Begin(); host.DrawBackground(); d.FillRectangle(new(100,76,1720,932),new Color(12,30,26));
        void Text(string text,int x,int y,int width=1500,float scale=.4f) => d.DrawDynamicText(text,new(x,y,width,48),Color.White,scale);
        void Button(Rectangle r,string text,bool enabled=true)
        {
            d.FillRoundedRectangle(r,3,!enabled ? new Color(25,34,30) : r.Contains(mouse) ? new Color(70,101,75) : new Color(42,69,53));
            d.DrawRectangle(r,1,new Color(163,144,100));
            d.DrawDynamicText(text,new(r.X+18,r.Y+6,r.Width-36,r.Height-12),enabled?Color.White:Color.Gray,.36f);
        }
        Text(Title,170,130,1200,.6f); Button(LobbyButton,"ロビーへ");
        Text(state.Status,170,220,1200);
        if (watching)
        {
            Button(BackButton,"接続画面へ");
            const int left=230,top=320,step=70;
            string board=state.Board ?? new string('.',64);
            for (int i=0;i<64;i++)
            {
                int x=left+i%8*step,y=top+i/8*step;
                d.FillRectangle(new(x,y,step,step),(i%8+i/8)%2==0?new Color(231,207,165):new Color(153,101,66));
                if(board[i]!='.')
                {
                    bool white=char.IsUpper(board[i]);
                    d.DrawCircleSurface(new(x+8,y+8,54,54),white?new Color(255,247,218):new Color(29,30,26));
                    d.DrawDynamicText(char.ToUpperInvariant(board[i]).ToString(),new(x+23,y+12,40,45),white?Color.Black:Color.White,.45f);
                }
                if(i/8==7)Text(((char)('a'+i%8)).ToString(),x+24,top+step*8+6,50,.25f);
                if(i%8==0)Text((8-i/8).ToString(),left-36,y+18,50,.25f);
            }
            Text("白: "+state.White,870,350,850); Text("黒: "+state.Black,870,420,850);
            Text($"{state.MoveNumber} 手 / 完了 {state.CompletedGames} 局",870,500,850);
            Text(state.Result is null?"対局中": "対局結果: "+state.Result,870,570,850);
            Text("観戦を閉じても対局は続きます。",870,670,850,.32f);
        }
        else
        {
            Text("クリックして白黒のエンジン・エントリーを選択（開始時に UCI を確認）",170,280,1500,.32f);
            Button(WhiteButton,"白: "+(Selected(true)?.Engine.Name??"未選択"),!connector.IsRunning);
            Button(BlackButton,"黒: "+(Selected(false)?.Engine.Name??"未選択"),!connector.IsRunning);
            Text($"1手 {settings.MoveMilliseconds/1000.0:0.###} 秒 / 最大 {settings.MaxPlies} 手 / 間隔 {settings.IntervalSeconds/60:0.##} 分 ± {settings.JitterSeconds/60:0.##} 分",170,510,1500,.32f);
            Text($"白黒交換: {(settings.SwapColors?"あり":"なし")} / 完了 {state.CompletedGames} 局 / 指定局数: {(settings.MaxGames==0?"停止するまで":settings.MaxGames.ToString())}",170,560,1500,.32f);
            Button(ImportButton,"設定 JSON を読み込む",!connector.IsRunning); Button(RefreshButton,"エンジン一覧を更新",!connector.IsRunning);
            Button(StartButton,"連続対局を開始",!connector.IsRunning); Button(StopButton,"停止",connector.IsRunning); Button(WatchButton,"観戦",state.Board is not null);
            Text("ロビー・接続状況へ戻っても継続。ゲームオアシス終了時は停止。",170,815,1500,.32f);
            Text("棋譜: "+settings.OutputDirectory,170,875,1500,.28f);
            if(message is not null)Text(message,170,940,1500,.3f);
        }
        d.End();
    }
    public void Dispose() => connector.Dispose();
}
