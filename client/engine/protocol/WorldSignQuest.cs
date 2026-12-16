namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public Func<int,int,int?>? QuestSignAt {private get;set;}
    private WorldCommand? lastSignQuest;
    public bool SignVisible(int quest,int condition)=>quest<=0 || condition==0 ||
        (QuestRepository?.Completed.Contains(quest)!=true && (condition!=1 || QuestRepository?.Active.ContainsKey(quest)!=true));
    public bool CanStartSignQuest(int quest,int scene,int x,int y)=>worldWireVersion==RechargedWireVersion.Current0459 &&
        scene==SceneRevision && Entered && !CutsceneInputLocked && !TransitionPending && !HumanVerificationRequired &&
        Player is {Downed:false,Hp:>0} && quest is >0 and <=64008 && QuestSignAt?.Invoke(x,y)==quest && !questJournalStale &&
        QuestHistory?.QuestIds.Contains(quest)!=true && QuestItemEligible?.Invoke(quest)==true;
    public bool RequestSignQuest(int quest,int scene,int x,int y)
    {
        if(!CanStartSignQuest(quest,scene,x,y) || lastSignQuest is {} previous && previous.Generation==scene && NowMilliseconds<previous.Expires)return false;
        var request=new WorldCommand(CommandKind.SignQuest,quest,Generation:scene,Amount:x*256+y,Expires:NowMilliseconds+10000);
        if(!moves.Writer.TryWrite(request))return false;
        lastSignQuest=request;return true;
    }
    private byte[]? DispatchSignQuest(WorldCommand command,RechargedSession session)
    {
        if(command!=lastSignQuest)return null;
        if(NowMilliseconds>=command.Expires || !CanStartSignQuest(command.Value,command.Generation,command.Amount/256,command.Amount%256))
        {lastSignQuest=null;return null;}
        return session.StartSignQuest(command.Value);
    }
}
public sealed partial class RechargedSession
{
    internal byte[] StartSignQuest(int quest)=>Packet(16,57,[..EoWire.Number(1,1),..EoWire.Number(quest,2)]);
}
