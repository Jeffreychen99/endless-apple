namespace Endless.Apple.Protocol;

public sealed record WorldInstrument(int Sample,bool Percussion)
{
    public int Columns=>Percussion?6:12;
    public int Rows=>Percussion?1:3;
    public int Note(int row,int column)=>(row*12+column+1)*(Percussion?2:1);
    public bool HasNote(int note)=>Percussion?note is >=2 and <=12 && note%2==0:note is >=1 and <=36;

    internal static int Frequency(int note)
    {
        int n=note-1;
        var (start,step)=(n/6) switch {0=>(10,16),1=>(106,24),2=>(250,32),3=>(442,48),
            4=>(730,64),5=>(1114,96),_=>(1104,96)};
        return 22000+100*(start+n%6*step);
    }
}

public sealed partial class RechargedSession
{
    internal byte[] InstrumentNote(int sample,int note)=>Packet(35,245,[..EoWire.Number(sample,1),..EoWire.Number(note,1)]);
}

public sealed partial class RechargedWorldState
{
    public Func<WorldActor,WorldInstrument?>? EquippedInstrument {get;set;}
    public WorldInstrument? Instrument {get;private set;}
    private int instrumentSkill;
    private long nextInstrumentNote;
    private readonly Queue<WorldSoundCue> instrumentSounds=[];
    public WorldSoundCue[] TakeInstrumentSounds()=>QueueSnapshot.Drain(instrumentSounds);

    private bool OpenInstrument(int id)
    {
        if(Player is not {} player || EquippedInstrument?.Invoke(player) is not {} instrument)return false;
        Instrument=instrument;instrumentSkill=id;
        return true;
    }

    public void CloseInstrument(){Instrument=null;instrumentSkill=0;}
    private bool InstrumentReady(WorldInstrument instrument)=>Instrument==instrument && CanUseSkill(instrumentSkill) &&
        Player is {} player && EquippedInstrument?.Invoke(player)==instrument;

    public bool PlayInstrument(WorldInstrument instrument,int note)
    {
        if(!InstrumentReady(instrument) || !instrument.HasNote(note) || NowMilliseconds<nextInstrumentNote)return false;
        if(!moves.Writer.TryWrite(new(CommandKind.InstrumentNote,instrument.Sample,Generation:SceneRevision,Amount:note)))return false;
        nextInstrumentNote=ActorTickDeadline(NowMilliseconds,ActorTickMilliseconds);return true;
    }

    private byte[]? DispatchInstrument(WorldCommand command,RechargedSession session)
    {
        if(command.Generation!=SceneRevision || Instrument is not {} instrument || !InstrumentReady(instrument) ||
            command.Value!=instrument.Sample || !instrument.HasNote(command.Amount) || Player is not {} player)return null;
        PresentInstrumentNote(player.Id,player.Direction,instrument.Percussion?1:0,instrument.Sample,command.Amount);
        return session.InstrumentNote(instrument.Sample,command.Amount);
    }

    private bool ReceiveInstrumentNote(ReadOnlySpan<byte> body)
    {
        if(body.Length!=6)return false;
        try
        {
            var r=new EoSpanReader(body);
            return PresentInstrumentNote(r.ReadNumber(2),r.ReadNumber(1),r.ReadNumber(1),r.ReadNumber(1),r.ReadNumber(1));
        }
        catch(InvalidDataException){return false;}
    }

    private bool PresentInstrumentNote(int id,int direction,int mode,int sample,int note)
    {
        if(mode is not (0 or 1) || sample is <1 or >8 || note is <1 or >36 || direction>3)return false;
        if(instrumentSounds.Count<32)instrumentSounds.Enqueue(new(sample,1){Bank=WorldSoundBank.Instrument,Frequency=WorldInstrument.Frequency(note)});
        if(actors.TryGetValue(id,out var actor) && !actor.Dead)
            actors[id]=mode==0?actor with {Direction=direction,AttackStartedMilliseconds=NowMilliseconds}:
                actor with {Emote=new WorldEmote(15,NowMilliseconds)};
        return true;
    }
}
