using Endless.Apple.Playtest;
internal static class HuntRecoveryTests
{
    public static int Run()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        Check(PlaytestMovementRecovery.CanResumeHunt(true,false,600,820,598,258,85,3000,5,true),"recovered separated hunt can reclaim native escape");
        Check(!PlaytestMovementRecovery.CanResumeHunt(true,false,597,820,598,258,85,3000,5,true),"hunt handoff preserves configured resume HP");
        Check(!PlaytestMovementRecovery.CanResumeHunt(true,true,820,820,598,258,85,3000,5,true),"stop or required rest cannot yield to hunting");
        Check(!PlaytestMovementRecovery.CanResumeHunt(false,false,820,820,598,258,85,3000,5,true),"unsettled recovery cannot yield to hunting");
        Check(!PlaytestMovementRecovery.CanResumeHunt(true,false,820,820,598,258,85,2999,5,true),"new damage retains hunt recovery");
        Check(!PlaytestMovementRecovery.CanResumeHunt(true,false,820,820,598,258,85,3000,4,true),"closing enemy retains hunt recovery");
        Check(!PlaytestMovementRecovery.CanResumeHunt(true,false,820,820,598,258,85,3000,5,false),"boxed-in hunt recovery cannot yield");
        Check(!PlaytestMovementRecovery.CanResumeHunt(true,false,598,820,598,258,310,3000,5,true),"two observed hits must fit after hunt handoff");
        Check(!PlaytestMovementRecovery.CanResumeHunt(true,false,820,820,900,258,85,3000,5,true),"impossible resume target cannot yield recovery");
        var refusals=new EscapeRefusals();
        refusals.Record(15,1,29,40,500);
        Check(refusals.NeedsRefresh(15,1,29,40,600,true,false),"threatened escape keeps immediate refresh");
        Check(!refusals.NeedsRefresh(15,1,29,40,600,false,true),"one refusal is insufficient on quiet ground");
        refusals.Record(15,1,29,40,2600);
        Check(refusals.NeedsRefresh(15,1,29,40,2601,false,true),"stuck post-respawn recovery refreshes without enemies");
        Check(!refusals.NeedsRefresh(15,1,29,40,2601,false,false),"normal idle is not a rest failure");
        Check(!refusals.NeedsRefresh(15,2,29,40,2601,false,true),"stale scene cannot request a reconnect");
        Check(!refusals.NeedsRefresh(15,1,29,40,17600,false,true),"refusal evidence expires");
        refusals.Record(15,1,29,41,2700);
        Check(!refusals.NeedsRefresh(15,1,29,41,2800,false,true),"moving clears the refusal count");
        return checks;
    }
}
