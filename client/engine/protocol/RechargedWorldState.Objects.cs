namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public int QuestObjectRequestRevision {get;private set;}
    public (int X,int Y,int Scene)? LastQuestObjectInteraction {get;private set;}
    private Func<int,int,bool>? questObjectAllowed;
    private Func<int,int,bool>? questExitAllowed;
    private WorldQuestExit? questExit;
    public WorldQuestExit? QuestExit=>questExit is {} choice && choice.Scene==SceneRevision && choice.Intent==movementGeneration
        && NowMilliseconds<choice.Expires && QuestObjectReady && NearQuestExit(choice.X,choice.Y)?choice:null;
    private bool NearQuestExit(int x,int y)=>questExitAllowed?.Invoke(x,y)==true && Player is {} p && Math.Abs(p.X-x)+Math.Abs(p.Y-y)<=1;
    public bool RequestQuestExit(int x,int y)
    {
        if(!QuestObjectReady || BoardPending || !NearQuestExit(x,y))return false;
        CancelMovementIntent();Harvest.Cancel();
        questExit=new(x,y,SceneRevision,movementGeneration,NowMilliseconds+30000);return true;
    }
    public void DismissQuestExit()=>questExit=null;
    private bool ExpireQuestExit()
    {if(questExit is null || QuestExit is not null)return false;questExit=null;return true;}
    public bool ConfirmQuestExit(WorldQuestExit choice)
    {
        if(!ReferenceEquals(QuestExit,choice) || NowMilliseconds<nextObjectRequest)return false;
        questExit=null;CancelMovementIntent();
        if(!moves.Writer.TryWrite(new(CommandKind.QuestExit,choice.X,Amount:choice.Y,Generation:SceneRevision,IntentGeneration:movementGeneration)))return false;
        Harvest.Cancel();nextObjectRequest=NowMilliseconds+1000;return true;
    }
    private long nextObjectRequest;
    private bool QuestObjectReady=>LockerReady && !InventoryTransferBusy && Player is {Sitting:false};
    private bool NearQuestObject(int x,int y)=>questObjectAllowed?.Invoke(x,y)==true && Player is {} p && Math.Abs(p.X-x)+Math.Abs(p.Y-y)<=1;
    public bool RequestQuestObject(int x,int y)
    {
        if(!QuestObjectReady || BoardPending || !NearQuestObject(x,y) || NowMilliseconds<nextObjectRequest)return false;
        CancelMovementIntent();
        if(!moves.Writer.TryWrite(new(CommandKind.QuestObject,x,Amount:y,Generation:SceneRevision,IntentGeneration:movementGeneration)))return false;
        Harvest.Cancel();nextObjectRequest=NowMilliseconds+1000;return true;
    }
}
