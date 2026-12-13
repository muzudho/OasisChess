using System;
using System.Linq;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using GameOasis.Shared.LocalApplications;
using GameOasis.Shared.GameRecords;
using System.Text.Json;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using Color = Microsoft.Xna.Framework.Color;
using ButtonState = Microsoft.Xna.Framework.Input.ButtonState;

namespace OasisChess;

sealed class ChessWindow : Game
{
    readonly GraphicsDeviceManager graphics;
    readonly Table table=new();
    SpriteBatch batch=null!;
    Texture2D? texture;
    KeyboardState keys;
    MouseState mouse;
    bool dirty=true,smoke;
    LocalMatch? match;
    int displayedMoves;
    string previousNotice="";
    Task? shutdown;
    string? matchSmokeCapture;

    [STAThread]
    static void Main(string[] args)
    {
        try { Run(args); }
        catch(Exception e)
        {
            Environment.ExitCode=1;
            if(args.Contains("--headless") || args.Any(x=>x.StartsWith("--register"))) Console.Error.WriteLine(e);
            else System.Windows.Forms.MessageBox.Show(e.GetBaseException().Message,"OasisChess",System.Windows.Forms.MessageBoxButtons.OK,System.Windows.Forms.MessageBoxIcon.Error);
        }
    }
    static bool ReportLocalFolders(string? directory = null, string? root = null) =>
        RecordFolderReportWriter.TryPublish("reports/oasischess-local/record-folders.json",
            [("default", "ローカル対局", directory ?? LocalMatch.DefaultRecordRoot)], root);

    static void Run(string[] args)
    {
        string? Option(string name) {int i=Array.IndexOf(args,name);return i>=0 && i+1<args.Length?args[i+1]:null;}
        if (args is [LeagueGameRequest.Command, var leagueRequest])
        {
            Environment.ExitCode = LocalLeague.RunMatch(leagueRequest, LeagueMatchService.Play).GetAwaiter().GetResult();
            return;
        }
        if (args is ["--report-record-folders"]) { Environment.ExitCode = ReportLocalFolders() ? 0 : 1; return; }
        if(Option("--capture-room") is {} captureRoom)
        {
            System.Windows.Forms.Application.EnableVisualStyles();
            MatchSetup.Show([new EngineSpec("KifuwarabeChessBlik", "KifuwarabeChessBlik.exe")],captureRoom);return;
        }
        if(args.Contains("--register-with-game-oasis")) {Registration.Register(Option("--data-directory")??EngineSpec.DataRoot);return;}
        MatchSettings? settings=null;
        bool local=args.Contains("--local-match") || args.Contains("--game-oasis-launch");
        if(local)
        {
            List<EngineSpec> engines;
            if(Option("--game-oasis-launch") is {} request) engines=EngineSpec.FromRequest(LocalApplicationRequest.Read(request));
            else engines=EngineSpec.LoadCatalog(Option("--data-directory")??EngineSpec.DataRoot);
            if(args.Contains("--headless") || args.Contains("--match-smoke"))
            {
                settings=JsonSerializer.Deserialize<MatchSettings>(File.ReadAllText(Option("--config")??throw new ArgumentException("--config is required")),new JsonSerializerOptions(JsonSerializerDefaults.Web))??throw new FormatException("Empty match config");
                if(settings.White is null || settings.Black is null)throw new ArgumentException("Headless matches require two engines");
                ReportLocalFolders(settings.OutputDirectory, Option("--data-directory"));
                if(args.Contains("--headless")){RunHeadless(settings).GetAwaiter().GetResult();return;}
            }
            else
            {
                System.Windows.Forms.Application.EnableVisualStyles();
                ReportLocalFolders(root: Option("--data-directory"));
                settings=MatchSetup.Show(engines);if(settings is null)return;
                ReportLocalFolders(settings.OutputDirectory, Option("--data-directory"));
                if (args.Contains("--game-oasis-launch"))
                {
                    const string roomId = "local-app:io.github.muzudho.oasischess.local-match";
                    var storage = GameOasis.Shared.GameRecords.GameRecordStorage.Read(roomId, "Chess");
                    if (storage.TryUsePrimary(out var primary)) settings = settings with { OutputDirectory = primary };
                    GameOasis.Shared.GameRecords.GameRecordStorage.ReportUsedDirectory(roomId, settings.OutputDirectory ?? LocalMatch.DefaultRecordRoot);
                }
            }
        }
        if(args.Contains("--check"))
        {
            static int Count(Position p,int depth)=>depth==0?1:p.Legal().Sum(m=>Count(p.Play(m),depth-1));
            if(Count(new(),4)!=197281) throw new Exception("Initial perft");
            var test=new Position{Board="r...k..rp.ppqpb.bn..pnp....PN....p..P.....N..Q.pPPPBBPPPR...K..R"};
            if(Count(test,3)!=97862) throw new Exception("Kiwipete perft");
            var t=new Table();
            void Click(int i)=>t.Click(Table.X+i%8*88+44,Table.Y+i/8*88+44);
            Click(52);Click(36);Click(12);Click(28);
            if(t.Board[36]!='P'||t.Board[28]!='p') throw new Exception("e4 e5");
            t.Key("Home");
            if(t.Board!=new Position().Board) throw new Exception("Home");
            t.Key("End");
            if(t.Board[28]!='p') throw new Exception("End");
            t.Key("F");Click(63-62);Click(63-45);
            if(t.Board[45]!='N') throw new Exception("Flip");
            var engineTable=new Table{IsEngineMatch=true,HumanAllowed=false,Players="白: KifuwarabeChessBlik  黒: あなた",MatchNotice="黒を指してください"};
            engineTable.ApplyEngineMove(new Move(52,36));
            engineTable.Click(Table.X+4*88+44,Table.Y+88+44);engineTable.Click(Table.X+4*88+44,Table.Y+3*88+44);
            if(engineTable.Board[12]!='p')throw new Exception("Engine turn input guard");
            engineTable.Key("Home");engineTable.Key("End");
            if(engineTable.Board[36]!='P')throw new Exception("Engine record navigation");
            engineTable.MatchResult="1/2-1/2";engineTable.MatchNotice="設定手数上限  1/2-1/2";
            using(var engineBmp=engineTable.Render())engineBmp.Save("bin/match-preview.png",System.Drawing.Imaging.ImageFormat.Png);
            using var bmp=new Table().Render();
            bmp.Save("bin/preview.png",System.Drawing.Imaging.ImageFormat.Png);
            return;
        }
        using var app=new ChessWindow();
        if(settings is not null)
        {
            app.match=new(settings);app.table.IsEngineMatch=true;
            app.table.Players="白: "+app.match.Name(true)+"  黒: "+app.match.Name(false);
            app.table.HumanMoved=m=>app.match.HumanMove(m);
            app.table.StopRequested=()=>app.match.Stop();
        }
        app.smoke=args.Contains("--smoke");
        app.matchSmokeCapture=Option("--match-smoke");
        try{app.Run();}
        finally{if(app.match is not null)app.match.DisposeAsync().AsTask().GetAwaiter().GetResult();}
    }
    static async Task RunHeadless(MatchSettings settings)
    {
        await using var match=new LocalMatch(settings);
        ConsoleCancelEventHandler cancel=(_,e)=>{e.Cancel=true;match.Stop();};
        Console.CancelKeyPress+=cancel;
        try
        {
            while(match.Result is null){match.Tick();await match.WaitForWork();}
            Console.WriteLine(match.Status);Console.WriteLine(match.DirectoryPath);
            if(match.Result=="*")Environment.ExitCode=1;
        }
        finally{Console.CancelKeyPress-=cancel;}
    }

    ChessWindow()
    {
        graphics=new(this){PreferredBackBufferWidth=Table.W,PreferredBackBufferHeight=Table.H};
        Window.Title="Oasis Chess  |  ローカル対局";
        Window.AllowUserResizing=true;
        IsMouseVisible=true;
        Activated+=(_,_)=>dirty=true;
        Window.ClientSizeChanged+=(_,_)=>dirty=true;
        TargetElapsedTime=TimeSpan.FromSeconds(1.0/30);
    }
    Rectangle Area()
    {
        var v=GraphicsDevice.Viewport;
        float s=Math.Min(v.Width/(float)Table.W,v.Height/(float)Table.H);
        int w=(int)(Table.W*s),h=(int)(Table.H*s);
        return new((v.Width-w)/2,(v.Height-h)/2,w,h);
    }
    protected override void LoadContent()=>batch=new(GraphicsDevice);
    protected override void UnloadContent(){texture?.Dispose();batch.Dispose();}
    protected override void Update(GameTime time)
    {
        if(match is not null)
        {
            match.Tick();
            while(displayedMoves<match.Moves.Count){table.ApplyEngineMove(match.Moves[displayedMoves++]);dirty=true;}
            table.HumanAllowed=match.HumanTurn;
            table.MatchResult=match.Result;
            table.HumanMoved=m=>{match.HumanMove(m);displayedMoves++;table.HumanAllowed=false;};
            if(previousNotice!=match.Status){table.MatchNotice=previousNotice=match.Status;dirty=true;}
            if(match.Result is not null && shutdown is null)shutdown=match.DisposeAsync().AsTask();
            if(matchSmokeCapture is not null && match.Result is not null && shutdown?.IsCompleted==true)dirty=true;
        }
        var k=Keyboard.GetState(); var m=Mouse.GetState();
        if(IsActive)
        {
            foreach(var key in k.GetPressedKeys())
                if(keys.IsKeyUp(key)){table.Key(key.ToString());dirty=true;}
            var a=Area();
            if(m.LeftButton==ButtonState.Pressed && mouse.LeftButton==ButtonState.Released && a.Contains(m.Position))
            {
                table.Click((m.X-a.X)*Table.W/a.Width,(m.Y-a.Y)*Table.H/a.Height);dirty=true;
            }
        }
        keys=k;mouse=m;
        if(!dirty && texture!=null && lastArea==Area()) SuppressDraw();
        base.Update(time);
    }
    Rectangle lastArea;
    protected override void Draw(GameTime time)
    {
        if(dirty)
        {
            using var bmp=table.Render();
            using var stream=new MemoryStream();
            bmp.Save(stream,System.Drawing.Imaging.ImageFormat.Png);stream.Position=0;
            texture?.Dispose();texture=Texture2D.FromStream(GraphicsDevice,stream);
            dirty=false;
        }
        GraphicsDevice.Clear(new Color(16,37,32));
        batch.Begin();batch.Draw(texture!,lastArea=Area(),Color.White);batch.End();
        base.Draw(time);
        if(smoke) Exit();
        if(matchSmokeCapture is not null && match?.Result is not null && shutdown?.IsCompleted==true)
        {
            using var bmp=table.Render();bmp.Save(Path.GetFullPath(matchSmokeCapture),System.Drawing.Imaging.ImageFormat.Png);
            if(match.Result=="*")Environment.ExitCode=1;
            Exit();
        }
    }
}


