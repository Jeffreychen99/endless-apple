namespace Endless.Apple.Protocol;

public sealed record WorldJukebox(int Context,int X,int Y,string Owner,bool Playing)
{
    public const int Price=25,SongCount=20;
}
public sealed record ServerMusicCue(int Track,bool Jukebox);
public sealed partial class RechargedSession
{
    internal byte[] OpenJukebox(int x,int y)=>Packet(36,245,[..EoWire.Number(x,1),..EoWire.Number(y,1)]);
    internal byte[] RequestJukeboxSong(int song)=>Packet(12,245,[..EoWire.Number(0,1),..EoWire.Number(0,1),..EoWire.Number(song,2)]);
}
public sealed partial class RechargedWorldState
{
    private readonly PendingWorldAction<WorldCommand> jukeboxRequest=new();
    public WorldJukebox? Jukebox {get;private set;}
    public ServerMusicCue? MusicCue {get;private set;}
    public bool JukeboxPending=>jukeboxRequest.Command is not null;
    private bool ChargingJukebox=>jukeboxRequest.Command?.Value>=0;
    public string? JukeboxStatus {get;private set;}
    private int JukeboxCash=>Inventory?.Entries.FirstOrDefault(i=>i.ItemId==1)?.Amount??0;
    public bool CanBuySong=>Jukebox is {Playing:false} && !JukeboxPending && TransferReady && !TradeBusy && !DropPending && JukeboxCash>=WorldJukebox.Price;
    public bool RequestJukebox(int x,int y)=>x is >=0 and <=249 && y is >=0 and <=249 && QueueJukebox(-1,x,y);
    public bool RequestSong(WorldJukebox box,int song)=>ReferenceEquals(box,Jukebox) && song is >=0 and <WorldJukebox.SongCount && CanBuySong && QueueJukebox(song,box.X,box.Y);
    private bool QueueJukebox(int song,int x,int y)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !Entered || TransitionPending || HumanVerificationRequired ||
            CutsceneInputLocked || JukeboxPending || Player is not {Hp:>0,Downed:false})return false;
        var command=new WorldCommand(CommandKind.Jukebox,song,Generation:SceneRevision,Amount:(x<<8)|y);
        if(!moves.Writer.TryWrite(command))return false;
        jukeboxRequest.Begin(command,NowMilliseconds);
        JukeboxStatus=song<0?"Opening jukebox…":"Requesting the song…";
        return true;
    }
    private byte[]? DispatchJukebox(WorldCommand command,RechargedSession session)
    {
        if(jukeboxRequest.Command!=command || jukeboxRequest.Sent)return null;
        if(command.Generation!=SceneRevision || TransitionPending || HumanVerificationRequired || CutsceneInputLocked ||
            (command.Value>=0 && (Jukebox is not {Playing:false} || InventoryUnsupported || JukeboxCash<WorldJukebox.Price)))
        {jukeboxRequest.Clear();JukeboxStatus="Jukebox selection expired.";return null;}
        jukeboxRequest.MarkSent(NowMilliseconds);
        return command.Value<0?session.OpenJukebox(command.Amount>>8,command.Amount&255):session.RequestJukeboxSong(command.Value);
    }
    public void CloseJukebox()
    {
        Jukebox=null;
        if(!ChargingJukebox || !jukeboxRequest.Sent)jukeboxRequest.Clear();
    }
    private void ResetJukebox(){CloseJukebox();jukeboxRequest.Clear();JukeboxStatus=null;MusicCue=null;}
    private bool ExpireJukebox()
    {
        if(!jukeboxRequest.IsDue(NowMilliseconds))return false;
        if(ChargingJukebox && jukeboxRequest.Sent)
        {inventoryBaselineInvalid=true;InventoryIssue="Jukebox payment unconfirmed. Refresh the inventory before spending."; }
        jukeboxRequest.Clear();JukeboxStatus="Jukebox reply delayed.";return true;
    }
    private bool ReceiveJukebox(byte action,ReadOnlySpan<byte> body)
    {
        try
        {
            if(action==35 || action==21)
            {
                bool jbox=action==35;
                if(body.Length!=(jbox?2:1))return false;
                int track=EoWire.Number(body);
                if(jbox && track is <1 or >WorldJukebox.SongCount)return false;
                MusicCue=new(track,jbox);
                if(Jukebox is {} current)Jukebox=current with {Playing=jbox,Owner=jbox?current.Owner:""};
                return true;
            }
            if(action==22)
            {
                if(body.Length<4)return false;
                int cash=EoWire.Number(body[..4]);
                if(InventoryBaselineAvailable())Inventory=Inventory!.WithEons(cash);
                jukeboxRequest.Clear();Jukebox=null;JukeboxStatus="Song requested.";return true;
            }
            if(!jukeboxRequest.Sent || jukeboxRequest.Command is not {} cmd || cmd.Generation!=SceneRevision)return false;
            if(action==36 && cmd.Value<0 && body.Length>=2)
            {
                var owner=body.Length>5?WorldChat.Text(body[2..],32):"";
                Jukebox=new(EoWire.Number(body[..2]),cmd.Amount>>8,cmd.Amount&255,owner,owner.Length>0);
                JukeboxStatus=null;
            }
            else if(action==2 && cmd.Value>=0)
            {
                JukeboxStatus="Someone else already requested a song.";
                if(Jukebox is {} box)Jukebox=box with {Playing=true};
            }
            else return false;
            jukeboxRequest.Clear();return true;
        }
        catch(InvalidDataException){return false;}
    }
}
