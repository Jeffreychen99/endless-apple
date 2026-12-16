namespace Endless.Apple.Protocol;

public sealed partial class RechargedSession
{
    internal byte[] CollectNpc(int npc)=>Packet(42,220,EoWire.Number(npc,2));
}

public sealed partial class RechargedWorldState
{
    private WorldCommand? collectNpcCommand;
    public Func<int,bool>? IsCollectibleNpc {private get;set;}
    private bool CanCollectNpc(WorldNpc npc)=>worldWireVersion==RechargedWireVersion.Current0459 && Entered && !TransitionPending &&
        !CutsceneInputLocked && !HumanVerificationRequired && Player is {Hp:>0,Downed:false} && npc.DiedMilliseconds is null &&
        IsCollectibleNpc?.Invoke(npc.DefinitionId)==true;
    private bool WithinNpcCollectRange(WorldNpc npc)=>Player is {} actor && Math.Abs(actor.X-npc.X)+Math.Abs(actor.Y-npc.Y)<=5;
    public string? RequestNpcCollection(int id,string name)
    {
        if(!npcs.TryGetValue(id,out var npc) || !CanCollectNpc(npc))return "This creature is unavailable.";
        if(!WithinNpcCollectRange(npc))return $"You are too far away to collect the {name}.";
        if(collectNpcCommand is not null)return null;
        var cmd=new WorldCommand(CommandKind.CollectNpc,id,Generation:SceneRevision,Amount:npc.DefinitionId);
        collectNpcCommand=cmd;
        if(moves.Writer.TryWrite(cmd))return null;
        collectNpcCommand=null;return "Collection unavailable.";
    }
    private byte[]? DispatchNpcCollection(WorldCommand cmd,RechargedSession session)
    {
        if(collectNpcCommand!=cmd)return null;
        collectNpcCommand=null;
        return cmd.Generation==SceneRevision && npcs.TryGetValue(cmd.Value,out var npc) && npc.DefinitionId==cmd.Amount &&
            CanCollectNpc(npc) && WithinNpcCollectRange(npc)?session.CollectNpc(cmd.Value):null;
    }
}
