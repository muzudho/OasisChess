using System;
using System.Linq;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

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

    [STAThread]
    static void Main(string[] args)
    {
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
            using var bmp=new Table().Render();
            bmp.Save("bin/preview.png",System.Drawing.Imaging.ImageFormat.Png);
            return;
        }
        using var app=new ChessWindow();
        app.smoke=args.Contains("--smoke"); app.Run();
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
    }
}


