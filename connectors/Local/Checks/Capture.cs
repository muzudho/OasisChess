using GameOasis.Shared.Gui.Connectors;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StationeryUI.MonoGame;
using StationeryUI.Windows;
using Color=Microsoft.Xna.Framework.Color;
using Point=Microsoft.Xna.Framework.Point;

sealed class Capture:Game
{
    readonly string output;
    readonly IConnectorGuiModule module;
    readonly Action<StationeryDrawingTools> assign;
    ScreenCanvas canvas=null!;
    StationeryDrawingTools drawing=null!;
    RenderTarget2D target=null!;
    int frame;
    Capture(string content,string output,IConnectorGuiModule module,Action<StationeryDrawingTools> assign)
    {
        this.output=output;this.module=module;this.assign=assign;Content.RootDirectory=content;
        _=new GraphicsDeviceManager(this){PreferredBackBufferWidth=1280,PreferredBackBufferHeight=720};
    }
    public static void Run(string content,string output,IConnectorGuiModule module,Action<StationeryDrawingTools> assign)
    {
        Exception? error=null;
        var thread=new Thread(()=>{try{using var app=new Capture(content,output,module,assign);app.Run();}catch(Exception e){error=e;}});
        thread.SetApartmentState(ApartmentState.STA);thread.Start();thread.Join();if(error is not null)throw new Exception("Capture failed",error);
    }
    protected override void LoadContent()
    {
        canvas=new(GraphicsDevice,Content);drawing=new(canvas,new WindowsTextRasterizer());assign(drawing);
        target=new(GraphicsDevice,1920,1080);module.Open();
    }
    protected override void Draw(GameTime time)
    {
        GraphicsDevice.SetRenderTarget(target);GraphicsDevice.Clear(Color.Black);module.Draw(Point.Zero);GraphicsDevice.SetRenderTarget(null);
        using(var file=File.Create(Path.Combine(output,frame==0?"connector.png":"observer.png")))target.SaveAsPng(file,target.Width,target.Height);
        if(frame++==0)module.OpenConnection("chess-local",true);else Exit();
    }
    protected override void Dispose(bool disposing)
    {if(disposing){drawing?.Dispose();canvas?.Dispose();target?.Dispose();}base.Dispose(disposing);}
}
