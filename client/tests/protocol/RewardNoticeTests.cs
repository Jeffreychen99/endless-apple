using Endless.Apple.World;
internal static class RewardNoticeTests
{
    public static int Run()
    {
        var count=0;
        void Check(bool ok){count++;if(!ok)throw new Exception("Reward notice order or expiry regressed.");}
        var notice=new RewardNotice();
        Check(notice.Add("Ore ×1",false,0)=="Ore ×1");
        Check(notice.Add("Gained 20 EXP",true,10)=="Ore ×1\nGained 20 EXP");
        Check(notice.Add("Ore ×1",false,100)=="Ore ×1\nGained 20 EXP");
        Check(notice.Add("Gained 30 EXP",true,5100)=="Gained 30 EXP");
        Check(notice.Add("Ore ×2",false,5110)=="Ore ×2\nGained 30 EXP");
        Check(notice.Add("Ore ×1",false,10100)=="Ore ×1");
        return count;
    }
}
