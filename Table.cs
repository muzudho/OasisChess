using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace OasisChess;

sealed class Table
{
    public const int W=1160,H=800, X=54,Y=48,S=88;
    readonly List<Position> states=[new()];
    readonly List<string> notes=[];
    readonly List<Move> moves=[];
    int ply, selected=-1;
    bool flip,confirm;
    Move[] options=[];
    Position Current=>states[ply];
    internal string Board=>Current.Board;
    Move[] legal=new Position().Legal().ToArray();
    string result="";
    public bool IsEngineMatch { get; set; }
    public bool HumanAllowed { get; set; }
    public string MatchNotice { get; set; } = "";
    public string Players { get; set; } = "";
    public string? MatchResult { get; set; }
    public Action<Move>? HumanMoved { get; set; }
    public Action? StopRequested { get; set; }
    public void ApplyEngineMove(Move move) { Seek(moves.Count); Commit(move, false); }
    int View(int square)=>flip?63-square:square;
    int FirstRow=>Math.Max(0,(ply-1)/2-10);
    public void Seek(int index)
    {
        ply=Math.Clamp(index,0,moves.Count);
        selected=-1; options=[]; confirm=false;
        legal=Current.Legal().ToArray();
        result=legal.Length==0?(Current.Check?(Current.White?"黒の勝ち":"白の勝ち"):"ステイルメイト"):
            Current.BareMaterial?"引き分け（戦力不足）":Current.Quiet>=150?"引き分け（75手）":
            states.Take(ply+1).Count(p=>p.Key==Current.Key)>=5?"引き分け（同一局面）":"";
    }
    public void Key(string key)
    {
        switch(key)
        {
            case "F": flip=!flip; break;
            case "Left": Seek(ply-1); break;
            case "Right": Seek(ply+1); break;
            case "Home": Seek(0); break;
            case "End": Seek(moves.Count); break;
            case "Escape": Seek(ply); break;
            case "N":
                if(IsEngineMatch){ if(MatchResult is not null)break; if(confirm){StopRequested?.Invoke();confirm=false;}else confirm=true;break; }
                if(confirm || moves.Count==0){states.RemoveRange(1,moves.Count);notes.Clear();moves.Clear();Seek(0);}
                else confirm=true;
                break;
        }
    }
    public void Click(int x,int y)
    {
        if(x>=814 && x<1126)
        {
            if(y>=706 && y<755){Key(x<964?"F":"N");return;}
            if(y>=630 && y<676){Key(new[]{"Home","Left","Right","End"}[(x-814)/78]);return;}
            if(y>=240 && y<600 && x>=866)
            {
                int target=(FirstRow+(y-240)/30)*2+(x<995?1:2);
                if(target<=moves.Count) Seek(target);
            }
            return;
        }
        if(confirm){Seek(ply);return;}
        if(IsEngineMatch && !HumanAllowed) return;
        if(options.Length>0)
        {
            if(x>=230 && x<582 && y>=356 && y<444) Commit(options[(x-230)/88]);
            else Seek(ply);
            return;
        }
        if(x<X || y<Y || x>=X+704 || y>=Y+704 || result!="" || ply!=moves.Count) return;
        int square=View((y-Y)/S*8+(x-X)/S);
        options=legal.Where(m=>m.From==selected && m.To==square).ToArray();
        if(options.Length==1) Commit(options[0]);
        else if(options.Length==0) selected=selected!=square && legal.Any(m=>m.From==square)?square:-1;
    }
    void Commit(Move m,bool human=true)
    {
        var next=Current.Play(m);
        notes.Add(Current.Notation(m,legal,next));moves.Add(m);states.Add(next);Seek(ply+1);
        if(human) HumanMoved?.Invoke(m);
    }

    static Color C(string hex)=>ColorTranslator.FromHtml("#"+hex);
    public Bitmap Render()
    {
        Bitmap sheet=new(W,H);
        using var g=Graphics.FromImage(sheet);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        void Box(int x,int y,int w,int h,string color)
        {
            using var b=new SolidBrush(C(color));g.FillRectangle(b,x,y,w,h);
        }
        void Label(string text,int x,int y,int size,string color,bool center=false,string face="Yu Gothic UI",bool bold=false)
        {
            using var f=new Font(face,size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
            using var b=new SolidBrush(C(color));
            using var format=new StringFormat{Alignment=center?StringAlignment.Center:StringAlignment.Near,LineAlignment=StringAlignment.Center};
            g.DrawString(text,f,b,x,y,format);
        }
        void Piece(char p,int x,int y)
        {
            int k="KQRBNP".IndexOf(char.ToUpperInvariant(p));
            string solid=((char)(0x265A+k)).ToString();
            string outline=((char)(0x2654+k)).ToString();
            bool white=char.IsUpper(p);
            using var path=new GraphicsPath();
            using var family=new FontFamily("Segoe UI Symbol");
            path.AddString(solid,family,0,82,Point.Empty,StringFormat.GenericTypographic);
            var r=path.GetBounds();
            using var offset=new Matrix();
            offset.Translate(x-r.Left-r.Width/2,y-r.Top-r.Height/2+3);
            path.Transform(offset);
            using var shadow=new SolidBrush(Color.FromArgb(80,36,19,12));
            g.FillPath(shadow,path);
            offset.Reset();offset.Translate(0,-3);path.Transform(offset);
            using var fill=new LinearGradientBrush(new Rectangle(x-40,y-40,80,80),C(white?"FFFFF6":"51473F"),C(white?"F5DEB4":"151311"),65f);
            using var edge=new Pen(C(white?"412B1D":"16130F"),2.4f){LineJoin=LineJoin.Round};
            g.DrawPath(edge,path);g.FillPath(fill,path);
            using var lines=new GraphicsPath();
            lines.AddString(outline,family,0,82,Point.Empty,StringFormat.GenericTypographic);
            r=lines.GetBounds();offset.Reset();offset.Translate(x-r.Left-r.Width/2,y-r.Top-r.Height/2);lines.Transform(offset);
            using var ink=new SolidBrush(C(white?"382820":"181614"));g.FillPath(ink,lines);
        }
        const string gold="DCBA80",cream="F6EAD2",muted="B0BDAF",line="42574E",serif="Georgia";
        g.Clear(C("102520"));
        Box(18,12,776,776,"081914");Box(16,10,776,776,"A57E4C");
        Box(18,12,772,772,"45291E");Box(22,16,764,764,"68422B");
        Box(24,18,760,760,"4C2D20");Box(50,44,712,712,"C49757");Box(52,46,708,708,"29190F");
        var random=new Random(83);
        for(int v=0;v<64;v++)
        {
            int i=View(v),x=X+v%8*S,y=Y+v/8*S;
            bool light=(v%8+v/8)%2==0;
            Box(x,y,S,S,light?"EDD2A4":"A86943");
            for(int j=0;j<50;j++)
            {
                int yy=y+random.Next(S), xx=x+random.Next(S);
                using var pen=new Pen(Color.FromArgb(random.Next(5,21),j%2==0?Color.White:Color.Black));
                g.DrawLine(pen,xx,yy,Math.Min(xx+random.Next(10,75),x+S-1),Math.Min(yy+1,y+S-1));
            }
            if(ply>0 && (moves[ply-1].From==i || moves[ply-1].To==i)) Box(x,y,S,S,light?"F6DB76":"D7A74A");
            if(i==selected) Box(x,y,S,S,"B8BC71");
            if(Current.Check && Current.Board[i]==(Current.White?'K':'k')) Box(x,y,S,S,"CC6951");
            if(Current.Board[i]!='.') Piece(Current.Board[i],x+44,y+44);
            if(legal.Any(m=>m.From==selected && m.To==i))
            {
                using var dot=new SolidBrush(Color.FromArgb(155,30,66,46));
                using var ring=new Pen(dot,5);
                if(Current.Board[i]=='.') g.FillEllipse(dot,x+34,y+34,20,20);
                else g.DrawEllipse(ring,x+5,y+5,78,78);
            }
            if(v%8==0) Label((8-i/8).ToString(),37,y+44,17,cream,true,serif);
            if(v/8==7) Label(Move.Square(i)[..1],x+44,766,17,cream,true,serif);
        }
        if(options.Length>0)
        {
            Box(222,310,368,142,"142E27");Label("昇格する駒を選択",406,332,18,cream,true);
            for(int i=0;i<4;i++){Box(230+i*S,356,S,S,"D6B684");Piece((Current.White?"QRBN":"qrbn")[i],274+i*S,400);}
        }
        Label("G A M E   O A S I S",816,51,14,gold,false,serif);
        Label("Oasis Chess",813,95,44,cream,false,serif);
        Box(814,134,312,52,"213D33");
        if(MatchResult is null)using(var disc=new SolidBrush(C(Current.White?"FFF4DA":"101310"))) g.FillEllipse(disc,830,149,22,22);
        string? matchResultLabel=MatchResult switch{"1-0"=>"対局終了：白の勝ち","0-1"=>"対局終了：黒の勝ち","1/2-1/2"=>"対局終了：引き分け","*"=>"対局終了：中断・エラー",_=>null};
        Label(matchResultLabel??(result!=""?result:ply<moves.Count?$"棋譜を確認中   {ply} / {moves.Count}":(Current.White?"白の手番":"黒の手番")+(Current.Check?"   王手":"")),MatchResult is null?865:830,160,18,cream,false,"Yu Gothic UI",true);
        Label("棋譜",814,216,16,gold);Label("白",883,216,16,muted);Label("黒",1008,216,16,muted);
        if(IsEngineMatch) Label(Players.Length>34?Players[..33]+"…":Players,814,192,13,muted);
        for(int row=0;row<12;row++)
        {
            int n=FirstRow+row,y=240+row*30;
            Box(814,y,312,1,line);
            Label((n+1)+".",819,y+15,15,muted,false,serif);
            for(int side=0;side<2;side++)
            {
                int j=n*2+side,x=870+side*125;
                if(j>=notes.Count) continue;
                if(j==ply-1) Box(x,y+1,118,29,"355849");
                Label(notes[j],x+9,y+15,18,j==ply-1?gold:cream,false,serif);
            }
        }
        Box(814,600,312,1,line);
        for(int i=0;i<4;i++)
        {
            Box(814+i*78,630,74,46,"264438");
            Label(new[]{"|◀","◀","▶","▶|"}[i],851+i*78,653,17,cream,true,"Segoe UI Symbol");
        }
        Box(814,706,148,49,"28463C");Box(974,706,152,49,"DDBA80");
        Label("盤を反転",888,730,17,cream,true);
        Label(IsEngineMatch?(MatchResult is not null?"対局終了":confirm?"もう一度で停止":"対局を停止"):(confirm?"もう一度で開始":"新しい対局"),1050,730,17,"182B24",true,"Yu Gothic UI",true);
        if(IsEngineMatch) Label(MatchNotice.Length>26?MatchNotice[..25]+"…":MatchNotice,814,690,14,cream);
        return sheet;
    }
}

