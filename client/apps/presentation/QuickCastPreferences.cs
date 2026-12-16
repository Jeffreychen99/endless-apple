using Foundation;
namespace Endless.Apple.iOS;

/// <summary>Device-only assignment storage, scoped by stable character identity.</summary>
internal sealed class QuickCastPreferences(string server,int characterId)
{
    // Slot 1 retains the original key so existing assignments survive the upgrade.
    private readonly string key=$"quickCast.v1.{server}.{characterId}";
    private string Key(int slot)=>slot switch {0=>key,>0 and <SkillsView.QuickCastSlots=>key+".slot"+(slot+1),_=>throw new ArgumentOutOfRangeException(nameof(slot))};
#if MACCATALYST
    internal Endless.Apple.Protocol.ItemDescriptor? ReadItem(int slot)
    {
        if(NSUserDefaults.StandardUserDefaults.StringForKey(Key(slot)+".item") is not {Length:20} hex)return null;
        try{return Endless.Apple.Protocol.ItemDescriptor.Parse(Convert.FromHexString(hex));}
        catch(Exception error) when(error is FormatException or InvalidDataException){return null;}
    }
    internal void WriteItem(int slot,Endless.Apple.Protocol.ItemDescriptor? item)
    {
        var target=Key(slot)+".item";
        if(item is null)NSUserDefaults.StandardUserDefaults.RemoveObject(target);
        else NSUserDefaults.StandardUserDefaults.SetString(Convert.ToHexString(item.ToArray()),target);
    }
#endif
    internal int? Read(int slot)
    {var value=(int)NSUserDefaults.StandardUserDefaults.IntForKey(Key(slot));return value>0?value:null;}
    internal void Write(int slot,int? id)
    {
        var target=Key(slot);
        if(id is {} skill)NSUserDefaults.StandardUserDefaults.SetInt(skill,target);
        else NSUserDefaults.StandardUserDefaults.RemoveObject(target);
    }
}
