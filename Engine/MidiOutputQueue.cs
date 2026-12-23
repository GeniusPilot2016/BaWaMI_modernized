namespace Bawami.Engine;

// WinMM SendBuffer may block while a device transmits SysEx. Never call it
// from sample rendering. Keep order and guarantee an all-sound-off on overflow.
public sealed class MidiOutputQueue : IDisposable
{
    readonly object gate=new();
    readonly Queue<(MidiMessage? Message,int Generation)> pending=new();
    readonly AutoResetEvent wake=new(false);
    readonly Thread worker;
    readonly Action<MidiMessage?,int> send;
    bool closed;
    int generation;
    public int Generation=>Volatile.Read(ref generation);
    public MidiOutputQueue(Action<MidiMessage?,int> send){
        this.send=send;
        worker=new Thread(Run){IsBackground=true,Name="External MIDI output"};
        worker.Start();
    }
    // If the external MIDI device is hopelessly behind, clear the backlog and send all-sound-off.
    public void Submit(MidiMessage m){
        lock(gate){
            if(closed)return;
            if(pending.Count>=8192){
                pending.Clear();Interlocked.Increment(ref generation);
                pending.Enqueue((null,generation));
            }
            pending.Enqueue((m,generation));wake.Set();
        }
    }
    public void Panic(bool discard=true){
        lock(gate){
            if(closed)return;
            if(discard||pending.Count>=8192){pending.Clear();Interlocked.Increment(ref generation);}
            pending.Enqueue((null,generation));wake.Set();
        }
    }
    public void Discard(){lock(gate){pending.Clear();Interlocked.Increment(ref generation);}}
    // Do the potentially slow work here. The sound thread has enough to do already!
    void Run(){
        while(true){
            (MidiMessage? Message,int Generation) item;
            lock(gate){
                if(closed)return;
                if(pending.Count==0)item=(null,-1);else item=pending.Dequeue();
            }
            if(item.Generation==-1){wake.WaitOne();continue;}
            if(item.Generation==Generation)send(item.Message,item.Generation);
        }
    }
    public void Dispose(){
        lock(gate){closed=true;pending.Clear();Interlocked.Increment(ref generation);wake.Set();}
        worker.Join();wake.Dispose();
    }
}
