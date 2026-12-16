namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private sealed record SocialClear(IReadOnlyList<string> Friends,IReadOnlyList<string> Ignored,int Scene);
    private SocialClear? socialClear;
    private bool clearSent;
    private long clearDeadline;

    public bool RequestClearContacts()
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !Entered || TransitionPending || HumanVerificationRequired ||
            socialClear is not null || SocialEditPending || SocialImportPending || uncertainSocialEdits.Any(x=>x is not null) ||
            SocialDirectory is not {Friends:{} friends,Ignored:{} ignored} || friends.Count+ignored.Count==0)return false;
        var intent=new SocialClear(friends,ignored,SceneRevision);
        if(!moves.Writer.TryWrite(new(CommandKind.ClearContacts,0,Generation:intent.Scene)))return false;
        socialClear=intent;clearSent=false;SocialStatus="Waiting for both contact lists to clear…";return true;
    }
    private byte[]? DispatchClearContacts(RechargedSession session,WorldCommand cmd)
    {
        if(socialClear is not {} intent || clearSent)return null;
        if(!Entered || TransitionPending || HumanVerificationRequired || intent.Scene!=SceneRevision || cmd.Generation!=SceneRevision ||
            intent.Friends!=SocialDirectory.Friends || intent.Ignored!=SocialDirectory.Ignored)
        {socialClear=null;SocialStatus="The lists or scene changed. Review the current contacts.";return null;}
        clearSent=true;clearDeadline=NowMilliseconds+15000;return session.ClearSocialLists();
    }
    private bool ReconcileClear()
    {
        if(socialClear is not {} intent)return false;
        if(!clearSent && (intent.Scene!=SceneRevision || TransitionPending))
        {socialClear=null;SocialStatus="Clear canceled after the map changed.";return true;}
        if(!clearSent)return false;
        if(SocialDirectory is {Friends:{} friends,Ignored:{} ignored} && !ReferenceEquals(intent.Friends,friends) && !ReferenceEquals(intent.Ignored,ignored))
        {
            socialClear=null;clearSent=false;clearDeadline=0;
            SocialStatus=friends.Count+ignored.Count==0?"Both contact lists cleared.":"The server refreshed both lists. Some contacts remain.";
            return true;
        }
        if(clearDeadline==0 || NowMilliseconds<clearDeadline)return false;
        clearDeadline=0;SocialStatus="Clear sent. Reconnect or wait for both refreshed lists before editing.";return true;
    }
}
