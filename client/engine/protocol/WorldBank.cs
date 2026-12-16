using System.Text.Json.Serialization;
namespace Endless.Apple.Protocol;

public sealed record WorldBank(int Balance)
{
    [JsonIgnore] public int Context {get;init;}
    public int GoldBalance {get;init;}
    public int LockerUsedCapacity {get;init;}
    public int LockerUsedSlots {get;init;}
    public int LockerCapacityLevel {get;init;}
    public int LockerSlotsLevel {get;init;}
    public int LockerCapacity=>1000*(1+LockerCapacityLevel);
    public int LockerSlots=>25+5*LockerSlotsLevel;
    public int? LockerUpgradeCost(bool slots)
    {
        var next=1+(slots?LockerSlotsLevel:LockerCapacityLevel);
        if(next>(slots?18:99))return null;
        return next switch {1=>400,2=>600,3=>800,4=>1000,5=>1200,6=>1400,7=>1800,8=>2400,9=>3200,10=>4200,11=>5400,_=>slots?7000:5400};
    }
    public static WorldBank Parse(ReadOnlySpan<byte> packet)
    {
        // 54484f..544bac: context3, two balances4, capacity used3,
        // capacity level1, slots used2, slots level1.
        if(packet.Length!=20 || packet[0]!=36 || packet[1]!=239)throw new InvalidDataException("Unsupported bank listing.");
        var context=EoWire.Number(packet.Slice(2,3));var balance=EoWire.Number(packet.Slice(5,4));
        if(context<=0)throw new InvalidDataException("Invalid bank context.");
        return new(balance)
        {
            Context=context,GoldBalance=EoWire.Number(packet.Slice(9,4)),
            LockerUsedCapacity=EoWire.Number(packet.Slice(13,3)),LockerCapacityLevel=EoWire.Number(packet.Slice(16,1)),
            LockerUsedSlots=EoWire.Number(packet.Slice(17,2)),LockerSlotsLevel=EoWire.Number(packet.Slice(19,1))
        };
    }
    public static (int Cash,int Balance) ParseTransfer(ReadOnlySpan<byte> packet)
    {
        var receipt=ParseCurrencyTransfer(packet);
        if(receipt.Currency!=1)throw new InvalidDataException("Expected Eon transfer.");
        return(receipt.Cash,receipt.EonBalance);
    }
    internal static (int Currency,int Cash,int EonBalance,int GoldBalance) ParseCurrencyTransfer(ReadOnlySpan<byte> packet)
    {
        // 544bce..544e62: currency1, wallet4, Eon bank4, Gold bank4.
        if(packet.Length!=15 || packet[0]!=2 || packet[1]!=239)
            throw new InvalidDataException("Unsupported bank transfer.");
        var currency=EoWire.Number(packet.Slice(2,1));
        if(currency is not (1 or 2))throw new InvalidDataException("Unknown bank currency.");
        return(currency,EoWire.Number(packet.Slice(3,4)),EoWire.Number(packet.Slice(7,4)),EoWire.Number(packet.Slice(11,4)));
    }
    internal static (int Cash,int CapacityLevel,int SlotsLevel) ParseLockerUpgrade(ReadOnlySpan<byte> packet)
    {
        if(packet.Length!=8 || packet[0]!=RechargedWorldState.LockerUpgradeAction || packet[1]!=239)
            throw new InvalidDataException("Invalid locker upgrade reply.");
        return(EoWire.Number(packet.Slice(2,4)),EoWire.Number(packet.Slice(6,1)),EoWire.Number(packet.Slice(7,1)));
    }
    public static ItemDescriptor Eons {get;}=CreateCurrencyDescriptor(1);
    public static ItemDescriptor Gold {get;}=CreateCurrencyDescriptor(2);
    private static ItemDescriptor CreateCurrencyDescriptor(int id)
        =>ItemDescriptor.Parse([..EoWire.Number(id,2),1,1,1,1,1,1,1,1]);
}
