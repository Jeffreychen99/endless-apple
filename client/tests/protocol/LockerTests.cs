using Endless.Apple.Protocol;

internal static class LockerTests
{
    public static int Run()
    {
        var checks=0;
        void Check(bool condition,string message){if(!condition)throw new Exception(message);checks++;}
        byte[] N(int value,int width)=>EoWire.Number(value,width);
        byte[] item=[..N(100,2),1,1,1,1,1,1,1,1];
        byte[] entry=[..item,..N(7,3)];
        var opened=WorldLocker.ParseOpen([36,241,..N(7,1),..N(8,1),..N(1000,3),..N(24,2),..N(56,2),..N(124,2),..entry]);
        Check(opened.X==7 && opened.Y==8 && opened.Slots==24 && opened.BankEons==1000,"locker header");
        Check(opened.Entries.Count==1 && opened.Entries[0].Descriptor.ItemId==100 && opened.Entries[0].Amount==7,"locker entry");
        var deposit=WorldLocker.ParseDeposit([2,241,..item,..N(4,4),..N(55,2),..N(124,2),..entry]);
        Check(deposit.Item.ItemId==100 && deposit.Remaining==4 && deposit.Weight==55 && deposit.Entries[0].Amount==7,"deposit reports remaining bag amount");
        var withdraw=WorldLocker.ParseWithdraw([42,241,..item,..N(1,3),..N(56,2),..N(124,2),..entry]);
        Check(withdraw.Item.ItemId==100 && withdraw.Received==1 && withdraw.Weight==56 && withdraw.Entries[0].Amount==7,"withdrawal reports amount moved");
        byte[] refusal=[26,64,1];RechargedIdentifiers.NormalizeIncoming(refusal);
        Check(refusal.SequenceEqual(new byte[]{31,241,1}),"current locker refusal maps to domain identifiers without changing its reason");
        try{WorldLocker.ParseOpen([36,241,..N(7,1),..N(8,1),..N(1000,3),..N(24,2),..N(56,2),..N(124,2),..entry,..entry]);throw new Exception("duplicate entry accepted");}
        catch(InvalidDataException){checks++;}
        try{WorldLocker.ParseWithdraw([42,241,..item,..N(1,3),..N(56,2),..N(124,2),..entry[..^1]]);throw new Exception("truncated withdrawal accepted");}
        catch(InvalidDataException){checks++;}
        return checks;
    }
}
