using Endless.Apple.Protocol;

internal static class ChestInformationTests
{
    public static int Run()
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        void Invalid(byte[] data){try{WorldChestInformation.Parse(data);}catch(InvalidDataException){checks++;return;}throw new Exception("Invalid chest information accepted");}
        byte[] Packet(int roll=3,int bonus=12500)=>[24,235,1,1,1,..EoWire.Number(10,2),..EoWire.Number(roll,1),..EoWire.Number(7,2),..EoWire.Number(50,2),..EoWire.Number(bonus,3)];
        var packet=Packet();var info=WorldChestInformation.Parse(packet);
        Check(info is {ItemId:10,RollCategory:3,Attempt:7,GuaranteedAt:50,BonusPartsPerMillion:12500},"special chest field widths/order");
        Check(info.Describe(_=>"Apple")=="Apple\nAttempt: 7\nChance bonus: 1.25%\nGuaranteed at: 50\nYour roll: Close","special chest presentation uses decoded fields, not item quantities");
        foreach(var (roll,text) in new[]{(0,"Not activated"),(1,"Far off"),(2,"Off"),(3,"Close"),(4,"Very close"),(5,"Super close"),(6,"Winner"),(252,"Winner")})
        {var result=WorldChestInformation.Parse(Packet(roll));Check(result.Roll==text && result.Activated==(roll>0),"desktop roll bands");}
        Check(WorldChestInformation.Parse(Packet(0)).Describe(_=>null).Contains("Chest not activated"),"unactivated is distinct from an attempt or award");
        Check(WorldChestInformation.Parse(Packet(bonus:100)).Describe(_=>null).Contains("Chance bonus")==false,"desktop minimum bonus threshold");
        Check(WorldChestInformation.Parse(Packet(bonus:1000001)).Describe(_=>null).Contains("100.00%"),"desktop probability clamp");
        for(var n=0;n<packet.Length;n++)Invalid(packet[..n]);Invalid([..packet,1]);
        foreach(var index in Enumerable.Range(2,13))foreach(var bad in new byte[]{0,255}){var copy=(byte[])packet.Clone();copy[index]=bad;Invalid(copy);}
        var noItem=(byte[])packet.Clone();EoWire.Number(0,2).CopyTo(noItem,5);Invalid(noItem);
        var state=new RechargedWorldState(42);Check(!state.Apply(packet) && state.ChestInformation is null && state.Inventory is null,"unsolicited information cannot open a chest or award items");
        return checks;
    }
}
