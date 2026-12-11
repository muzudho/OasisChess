using System;
using System.Collections.Generic;
using System.Linq;

namespace OasisChess;

record struct Move(int From, int To, char Promotion = ' ')
{
    public static string Square(int i) => $"{(char)('a'+i%8)}{8-i/8}";
}

sealed class Position
{
    public string Board = "rnbqkbnrpppppppp" + new string('.',32) + "PPPPPPPPRNBQKBNR";
    public bool White = true;
    public string Rights = "KQkq";
    public int Ep = -1, Quiet;
    static readonly (int,int)[] Rays = [(1,0),(-1,0),(0,1),(0,-1),(1,1),(-1,1),(1,-1),(-1,-1)];
    static readonly (int,int)[] Knights = [(1,2),(2,1),(-1,2),(-2,1),(1,-2),(2,-1),(-1,-2),(-2,-1)];
    static int At(int x,int y) => x is >=0 and <8 && y is >=0 and <8 ? y*8+x : -1;
    static char Color(char p,bool white) => white ? p : char.ToLowerInvariant(p);
    public bool Check => Attacked(Board.IndexOf(White?'K':'k'),!White);

    bool Attacked(int s,bool byWhite)
    {
        int x=s%8,y=s/8;
        foreach(var (dx,dy) in Knights)
            if(At(x+dx,y+dy) is int n && n>=0 && Board[n]==Color('N',byWhite)) return true;
        foreach(var (dx,dy) in Rays)
        for(int d=1;;d++)
        {
            int i=At(x+d*dx,y+d*dy);
            if(i<0) break;
            char p=Board[i];
            if(p=='.') continue;
            bool diagonal=dx*dy!=0;
            if(p==Color('Q',byWhite) || p==Color(diagonal?'B':'R',byWhite) ||
               d==1 && (p==Color('K',byWhite) || diagonal && dy==(byWhite?1:-1) && p==Color('P',byWhite))) return true;
            break;
        }
        return false;
    }

    IEnumerable<Move> Candidates(int s)
    {
        int x=s%8,y=s/8;
        char p=char.ToUpperInvariant(Board[s]);
        bool Enemy(int i) => Board[i]!='.' && char.IsUpper(Board[i])!=White;
        if(p=='P')
        {
            int step=White?-1:1;
            for(int dx=-1;dx<=1;dx++)
            {
                int t=At(x+dx,y+step);
                if(t<0 || (dx==0 ? Board[t]!='.' : !Enemy(t) && t!=Ep)) continue;
                if(y+step is 0 or 7)
                    foreach(char c in "QRBN") yield return new(s,t,c);
                else yield return new(s,t);
                if(dx==0 && y==(White?6:1) && Board[t+8*step]=='.') yield return new(s,t+8*step);
            }
            yield break;
        }
        foreach(var (dx,dy) in p=='N'?Knights:Rays)
        {
            if(p=='B' && dx*dy==0 || p=='R' && dx*dy!=0) continue;
            for(int d=1;;d++)
            {
                int t=At(x+d*dx,y+d*dy);
                if(t<0) break;
                if(Board[t]=='.' || Enemy(t)) yield return new(s,t);
                if(Board[t]!='.' || p is 'N' or 'K') break;
            }
        }
        if(p!='K' || s!=(White?60:4) || Check) yield break;
        foreach(int dir in new[]{1,-1})
            if(Rights.Contains(Color(dir==1?'K':'Q',White)) && Board[s+dir]=='.' && Board[s+2*dir]=='.'
                && (dir==1 || Board[s-3]=='.') && !Attacked(s+dir,!White)) yield return new(s,s+2*dir);
    }

    public IEnumerable<Move> Legal()
    {
        for(int s=0;s<64;s++)
            if(Board[s]!='.' && char.IsUpper(Board[s])==White)
                foreach(var m in Candidates(s))
                {
                    Position next=Play(m);
                    if(!next.Attacked(next.Board.IndexOf(White?'K':'k'),!White)) yield return m;
                }
    }

    public Position Play(Move m)
    {
        int a=m.From,b=m.To;
        var cells=Board.ToCharArray();
        char piece=cells[a], kind=char.ToUpperInvariant(piece);
        string rights=Rights;
        if(kind=='K')
        {
            rights=rights.Replace(Color('K',White).ToString(),"").Replace(Color('Q',White).ToString(),"");
            if(Math.Abs(a-b)==2)
            {
                int rook=b>a?a+3:a-4;
                cells[(a+b)/2]=cells[rook];
                cells[rook]='.';
            }
        }
        foreach(int i in new[]{a,b})
            if(i is 0 or 7 or 56 or 63) rights=rights.Replace(i switch{0=>"q",7=>"k",56=>"Q",_=>"K"},"");
        if(kind=='P' && b==Ep) cells[b+(White?8:-8)]='.';
        cells[b]=m.Promotion==' '?piece:Color(m.Promotion,White);
        cells[a]='.';
        return new Position{Board=new string(cells),White=!White,Rights=rights,
            Quiet=kind=='P'||Board[b]!='.'?0:Quiet+1, Ep=kind=='P' && Math.Abs(a-b)==16?(a+b)/2:-1};
    }

    public string Key => Board + White + Rights + ":" + (Ep>=0 && Legal().Any(m=>m.To==Ep && char.ToUpperInvariant(Board[m.From])=='P')?Ep:-1);
    public bool BareMaterial
    {
        get
        {
            string men=new(Board.ToUpperInvariant().Where(c=>c!='.' && c!='K').ToArray());
            return men is "" or "B" or "N" || men.All(c=>c=='B') &&
                Enumerable.Range(0,64).Where(i=>char.ToUpperInvariant(Board[i])=='B').Select(i=>(i%8+i/8)%2).Distinct().Count()==1;
        }
    }

    public string Notation(Move m,Move[] legal,Position next)
    {
        int a=m.From,b=m.To;
        char kind=char.ToUpperInvariant(Board[a]);
        string suffix=next.Check?(next.Legal().Any()?"+":"#"):"";
        if(kind=='K' && Math.Abs(a-b)==2) return (a<b?"O-O":"O-O-O")+suffix;
        bool take=Board[b]!='.' || kind=='P' && b==Ep;
        string prefix=kind=='P'?(take?Move.Square(a)[..1]:""):kind.ToString();
        var others=legal.Where(n=>n.To==b && n.From!=a && Board[n.From]==Board[a]).ToArray();
        if(kind!='P' && others.Length>0)
            prefix+=others.All(n=>n.From%8!=a%8)?Move.Square(a)[..1]:others.All(n=>n.From/8!=a/8)?Move.Square(a)[1..]:Move.Square(a);
        return prefix+(take?"x":"")+Move.Square(b)+(m.Promotion==' '?"":"="+m.Promotion)+suffix;
    }
}
