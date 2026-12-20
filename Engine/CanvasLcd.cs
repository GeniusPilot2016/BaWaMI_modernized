namespace Bawami.Engine;
public sealed class CanvasLcd
{
    readonly bool[][,] pages=new bool[10][,];
    string text="";
    int page=-1;
    double expires=0,seconds=2.88;
    public void Reset(){text="";page=-1;expires=0;Array.Clear(pages);}
    public (string,bool[,]?) View(double now)=>(text,page>=0&&now<expires?pages[page]:null);
    public void Handle(byte[] bytes,double now)
    {
        int start=bytes.Length>0&&bytes[0]==0xf0?1:0;
        int end=bytes.Length>0&&bytes[^1]==0xf7?bytes.Length-1:bytes.Length;
        if(end-start<9)return;
        var b=bytes.AsSpan(start,end-start);
        if(b[0]!=0x41||b[2]!=0x45||b[3]!=0x12||b[4]!=0x10)return;
        int sum=0;for(int i=4;i<b.Length;i++)sum+=b[i];if((sum&127)!=0)return;
        int a=b[5],v=b[6];var payload=b.Slice(7,b.Length-8);
        if(a==0&&v==0){text=System.Text.Encoding.ASCII.GetString(payload).TrimStart((char)0,' ','\t','\r','\n');if(text.Length>32)text=text[..32];}
        else if(a>=1&&a<=5&&(v==0||v==0x40)&&payload.Length>=64){
            int n=(a-1)*2+(v==0x40?1:0);var bitmap=new bool[16,16];
            for(int y=0;y<16;y++)for(int x=0;x<16;x++){int block=x/5;int bit=4-x%5;bitmap[x,y]=(payload[block*16+y]&(1<<bit))!=0;}
            pages[n]=bitmap;if(n==0){page=n;expires=now+seconds;}
        }else if(a==0x20&&v==0&&payload.Length>=1){int n=payload[0];page=n>=1&&n<=10?n-1:-1;expires=now+seconds;}
        else if(a==0x20&&v==0x10&&payload.Length>=1)seconds=Math.Clamp((int)payload[0],0,15)*.48;
    }
}
