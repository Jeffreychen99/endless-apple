namespace Endless.Apple.Protocol;

/// <summary>One reviewed item use directed at the player on the facing tile.</summary>
public sealed record WorldFrontItemUse(ItemDescriptor Item,int PlayerId,string Name,int SceneRevision,long Presence,
    int X,int Y,int Direction,long ExpiresMilliseconds);

public sealed partial class RechargedWorldState
{
    private WorldFrontItemUse? useFront;
    private WorldFrontItemUse? frontItemConsent;
    private int useFrontMovementGeneration;
    private WorldActor? FrontItemPlayer()
    {
        if(Player is not {Direction:>=0 and <=3,X:>=0 and <=249,Y:>=0 and <=249} own)return null;
        var x=own.X+(own.Direction==3?1:own.Direction==1?-1:0);
        var y=own.Y+(own.Direction==0?1:own.Direction==2?-1:0);
        if(x is <0 or >249 || y is <0 or >249)return null;
        WorldActor? found=null;
        foreach(var actor in actors.Values)
            if(actor.Id!=playerId && actor.Id>0 && actor.X==x && actor.Y==y)
            {if(found is not null)return null;found=actor;}
        return found;
    }
    private WorldActor? FrontItemCandidate(ItemDescriptor item)
    {
        if(ItemUsePending || Player?.Downed==true || !ItemUseReady || ItemType(item.ItemId)!=40 || itemEffectTarget?.Invoke(item.ItemId)!=0
            || !Inventory!.Entries.Any(e=>e.Descriptor==item && e.Amount>0) || FrontItemPlayer() is not {} target
            || !playerPresences.ContainsKey(target.Id))return null;
        return target;
    }
    public bool CanChooseFrontItemUse(ItemDescriptor item)=>FrontItemCandidate(item) is not null;
    public WorldFrontItemUse? ChooseFrontItemUse(ItemDescriptor item)=>FrontItemCandidate(item) is {} target
        ?frontItemConsent=new(item,target.Id,target.Name,SceneRevision,playerPresences[target.Id],Player!.X,Player.Y,Player.Direction,NowMilliseconds+30000):null;
    private bool FrontItemCurrent(WorldFrontItemUse choice)=>choice.ExpiresMilliseconds>NowMilliseconds
        && ItemType(choice.Item.ItemId)==40 && itemEffectTarget?.Invoke(choice.Item.ItemId)==0
        && Player is {} own && own.X==choice.X && own.Y==choice.Y && own.Direction==choice.Direction
        && PlayerPresenceCurrent(choice.PlayerId,choice.Name,choice.SceneRevision,choice.Presence)
        && FrontItemPlayer()?.Id==choice.PlayerId;
    public bool CanUseFrontItem(WorldFrontItemUse choice)=>ReferenceEquals(choice,frontItemConsent) && !ItemUsePending && Player?.Downed!=true && ItemUseReady && FrontItemCurrent(choice)
        && Inventory!.Entries.Any(e=>e.Descriptor==choice.Item && e.Amount>0);
    public bool RequestFrontItemUse(WorldFrontItemUse choice)=>CanUseFrontItem(choice) && QueueItemUse(choice.Item,0,front:choice);
    public void CancelFrontItemChoice(WorldFrontItemUse choice)
    {if(ReferenceEquals(frontItemConsent,choice))frontItemConsent=null;}
}
