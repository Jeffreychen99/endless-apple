using Endless.Apple.Playtest;
using Endless.Apple.World;

internal static class ItemCooldownTests
{
    public static int Run()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var small=new ItemAppearance(0,3,0){UseCooldownGroup=1,UseCooldownMilliseconds=3000};
        var regular=small with {Name="Regular"};
        var elixir=small with {UseCooldownGroup=4};
        var cooldown=new PlaytestItemCooldowns();
        Check(cooldown.Remaining(small,100)==0,"fresh supply has no invented local cooldown");
        cooldown.Confirmed(small,100);
        Check(cooldown.Remaining(regular,101)==2999,"different health potion shares the confirmed group cooldown");
        Check(cooldown.Remaining(elixir,101)==0,"independent group remains available");
        Check(cooldown.Remaining(small,3099)==1 && cooldown.Remaining(small,3100)==0,"exact expiry permits one new dispatch");
        cooldown.Confirmed(regular,3100);
        Check(cooldown.Remaining(small,4000)==2100,"subsequent confirmed dose restarts group gate");
        cooldown.Confirmed(small,100);
        Check(cooldown.Remaining(small,4000)==2100,"older confirmation cannot shorten the active gate");
        cooldown.Confirmed(small with {UseCooldownGroup=0},8000);
        Check(cooldown.Remaining(small with {UseCooldownGroup=0},8000)==0,"ungrouped items do not share a synthetic cooldown");
        return checks;
    }
}
