namespace Bawami.Engine;

public sealed class CanvasLcd
{
    const double DefaultDuration=2.88;
    readonly bool[][,] pages=new bool[10][,];
    string text="";
    double textStart,expires,seconds=DefaultDuration;
    int page=-1;

    public void Reset()
    {
        Hide();
        seconds=DefaultDuration;
        Array.Clear(pages);
    }

    public void Hide(){text="";page=-1;}

    // There is only so much room on that little LCD. Let long messages wander past.
    public (string,bool[,]?) View(double now,SafetyOptions? safety=null)
    {
        if(safety?.Workplace==true)return ("",null);
        string visible=text;
        if(safety?.FilterText==true)
            visible=System.Text.RegularExpressions.Regex.Replace(visible,@"\b(fuck|shit|bitch|cunt|asshole)\b",
                m=>new string('*',m.Length),System.Text.RegularExpressions.RegexOptions.IgnoreCase |
                System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if(text.Length>16){
            int shift=(int)(Math.Max(0,now-textStart)/.3+1e-9)%(text.Length+4);
            visible=(visible+"    "+visible).Substring(shift,16);
        }
        return (visible,safety?.HideGraphics!=true&&page>=0&&now<expires?pages[page]:null);
    }

    // Roland display messages have their own little address space. The rest of SysEx lives elsewhere.
    public void Handle(byte[] bytes,double now)
    {
        ReadOnlySpan<byte> b=bytes;
        while(!b.IsEmpty&&b[0]==0xf0)b=b[1..];
        if(!b.IsEmpty&&b[^1]==0xf7)b=b[..^1];
        if(b.Length<9||b[0]!=0x41||b[2]!=0x45||b[3]!=0x12||b[4]!=0x10)return;
        // Rev134 ignores the device ID and the final checksum byte.
        int a=b[5],v=b[6];
        var payload=b[7..^1];
        if(a==0&&v==0){
            while(!payload.IsEmpty&&payload[0]<32)payload=payload[1..];
            payload=payload[..Math.Min(32,payload.Length)];
            Span<char> chars=stackalloc char[payload.Length];
            for(int i=0;i<payload.Length;i++)
                chars[i]=payload[i] is >=32 and <=126?(char)payload[i]:' ';
            text=new string(chars);
            textStart=now;
        }else if(a>=1&&a<=5&&(v==0||v==0x40)&&payload.Length==64){
            int n=(a-1)*2+(v==0x40?1:0);
            var bitmap=new bool[16,16];
            for(int y=0;y<16;y++)
                for(int x=0;x<16;x++)
                    bitmap[x,y]=(payload[x/5*16+y]&(1<<(4-x%5)))!=0;
            pages[n]=bitmap;
            if(n==0){page=n;expires=now+seconds;}
        }else if(a==0x20&&v==0&&payload[0]<=10){
            page=payload[0]-1;
            expires=now+seconds;
        }else if(a==0x20&&v==0x10&&payload[0]<=15){
            seconds=payload[0]*.48;
        }
    }
}
