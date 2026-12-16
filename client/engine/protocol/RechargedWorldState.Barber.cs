namespace Endless.Apple.Protocol;

public sealed record BarberOffer(int Ticket,int Styles,int BaseCost,int CostPerLevel)
{
    internal const byte Family=243;
    internal static BarberOffer Parse(ReadOnlySpan<byte> body)
    {
        if(body.Length is not (6 or 10))throw new InvalidDataException("Invalid barber offer.");
        var read=new EoSpanReader(body);
        int ticket=read.ReadNumber(4),styles=read.ReadNumber(2);
        int baseCost=body.Length==10?read.ReadNumber(2):0;
        int perLevel=body.Length==10?read.ReadNumber(2):20;
        return new(ticket,Math.Min(252,Math.Max(20,styles)),baseCost,perLevel);
    }
    public long? Price(int? level)=>CostPerLevel==0?BaseCost:level is >0?(long)BaseCost+(long)CostPerLevel*level:null;
    public bool Allows(int style,int color)=>style>=0 && style<=Styles && color is >=0 and <12;
}

public sealed partial class RechargedSession
{
    internal byte[] OpenBarber(int npc)=>Packet(36,BarberOffer.Family,EoWire.Number(npc,2));
    internal byte[] BuyHaircut(BarberOffer offer,int style,int color)=>offer.Allows(style,color)
        ?Packet(34,BarberOffer.Family,[..EoWire.Number(style,1),..EoWire.Number(color,1),..EoWire.Number(offer.Ticket,4)])
        :throw new ArgumentOutOfRangeException(nameof(style));
}

public sealed partial class RechargedWorldState
{
    private sealed record BarberVisit(int Actor,int Definition,int Scene,int X,int Y);
    private BarberVisit? barberVisit;
    private WorldCommand? barberRequest;
    private bool barberSent,barberTimedOut;
    private long barberDeadline;
    public Func<int,bool>? IsBarber {private get;set;}
    public BarberOffer? HaircutOffer {get;private set;}
    public string? BarberStatus {get;private set;}
    public bool HaircutPending=>barberRequest?.Kind==CommandKind.BuyHaircut;
    private bool BarberContext=>barberVisit is {} v && !HumanVerificationRequired && !TransitionPending && v.Scene==SceneRevision &&
        Player is {Hp:>0,Downed:false,Sitting:false} p && p.X==v.X && p.Y==v.Y &&
        npcs.TryGetValue(v.Actor,out var n) && n.DefinitionId==v.Definition && n.DiedMilliseconds is null && IsBarber?.Invoke(n.DefinitionId)==true;

    public bool RequestBarber(int npcId)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !TransferBaseReady || InventoryTransferBusy ||
            barberRequest is not null || Player is not {} p || !npcs.TryGetValue(npcId,out var n) || IsBarber?.Invoke(n.DefinitionId)!=true)return false;
        barberVisit=new(npcId,n.DefinitionId,SceneRevision,p.X,p.Y);
        if(!BarberContext || !QueueBarber(new(CommandKind.OpenBarber,npcId))){barberVisit=null;return false;}
        HaircutOffer=null;BarberStatus="Loading haircut prices…";CancelMovementIntent();return true;
    }

    private bool QueueBarber(WorldCommand cmd)
    {
        barberRequest=cmd;barberSent=barberTimedOut=false;barberDeadline=NowMilliseconds+10000;
        if(moves.Writer.TryWrite(cmd))return true;
        barberRequest=null;return false;
    }

    public bool CanBuyHaircut(BarberOffer offer,int style,int color)=>ReferenceEquals(offer,HaircutOffer) && BarberContext &&
        barberRequest is null && TransferBaseReady && !InventoryTransferBusy && Inventory is {} bag && !InventoryUnsupported &&
        offer.Allows(style,color) && offer.Price(PlayerLevel) is {} cost && (bag.Entries.FirstOrDefault(i=>i.ItemId==1)?.Amount??0)>=cost &&
        Player is {} p && (p.HairStyle!=style || p.HairColor!=color);

    public bool RequestHaircut(BarberOffer offer,int style,int color)
    {
        if(!CanBuyHaircut(offer,style,color) || !QueueBarber(new(CommandKind.BuyHaircut,style,Amount:color)))return false;
        BarberStatus="Waiting for the barber…";return true;
    }

    public void CloseBarber()
    {
        barberVisit=null;HaircutOffer=null;
        if(!barberSent)barberRequest=null;
    }

    private byte[]? DispatchBarber(WorldCommand cmd,RechargedSession session)
    {
        if(barberRequest!=cmd || barberSent)return null;
        if(!BarberContext){CloseBarber();return null;}
        if(cmd.Kind==CommandKind.BuyHaircut && (HaircutOffer is not {} offer || offer.Price(PlayerLevel) is not {} cost ||
            InventoryUnsupported || Inventory is null || (Inventory.Entries.FirstOrDefault(i=>i.ItemId==1)?.Amount??0)<cost))
        {barberRequest=null;BarberStatus="Haircut price or funds changed.";return null;}
        barberSent=true;barberDeadline=NowMilliseconds+10000;
        return cmd.Kind==CommandKind.OpenBarber?session.OpenBarber(cmd.Value):session.BuyHaircut(HaircutOffer!,cmd.Value,cmd.Amount);
    }

    private bool ReceiveBarber(byte action,ReadOnlySpan<byte> body)
    {
        if(!barberSent || barberRequest is not {} cmd)return false;
        if(cmd.Kind==CommandKind.OpenBarber && action==36)
        {
            if(BarberContext && !barberTimedOut)
            {
                try{HaircutOffer=BarberOffer.Parse(body);BarberStatus=null;}
                catch(InvalidDataException){BarberStatus="Could not read the barber’s offer.";}
            }
        }
        else if(cmd.Kind==CommandKind.BuyHaircut && action==22 && body.Length>=4)
        {
            int balance=EoWire.Number(body[..4]);
            Inventory=Inventory?.WithEons(balance);
            // 548757 removes the wallet prefix before calling the shared appearance
            // handler at 5a4ea8. The server chooses the actor, style and color.
            ApplyAppearanceChange(body[4..]);
            HaircutOffer=null;barberVisit=null;BarberStatus="Haircut complete.";
        }
        else return false;
        barberRequest=null;barberSent=barberTimedOut=false;return true;
    }

    private bool CheckBarber()
    {
        if(barberVisit is not null && !BarberContext){CloseBarber();return true;}
        if(barberRequest is null || barberTimedOut || NowMilliseconds<barberDeadline)return false;
        barberTimedOut=true;CloseBarber();
        BarberStatus=barberSent?"Barber reply delayed. Reconnect before trying again.":"Barber unavailable.";return true;
    }

    private void ResetBarber(){barberSent=barberTimedOut=false;CloseBarber();BarberStatus=null;}
}
