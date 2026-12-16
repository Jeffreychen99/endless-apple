namespace Endless.Apple.Protocol;

/// <summary>Character tokens verified in official41d0a8..41d330.</summary>
public static class WorldQuestText
{
    public static string ForCharacter(string text,string? name,int? gender=null,string? className=null)
    {
        if(!string.IsNullOrWhiteSpace(name))text=text.Replace("%NAME%",name,StringComparison.OrdinalIgnoreCase);
        if(!string.IsNullOrWhiteSpace(className))text=text.Replace("%CLASS%",className,StringComparison.OrdinalIgnoreCase);
        if(gender is 0 or 1)
        {
            text=text.Replace("%GENDER2%",gender==0?"Missy":"Mister",StringComparison.OrdinalIgnoreCase);
            text=text.Replace("%GENDER%",gender==0?"Ma'am":"Sir",StringComparison.OrdinalIgnoreCase);
        }
        return text;
    }
    public static string ForRequirements(string text,int id,int amount,Func<int,string?>? itemName,Func<int,string?>? npcName=null)
    {
        if(id<=0 || amount<0)return text;
        if(itemName?.Invoke(id) is {Length:>0} item)
            text=text.Replace("%RITEM_VALNAME%",$"{amount} {item}",StringComparison.OrdinalIgnoreCase).Replace("%RITEM_NAME%",item,StringComparison.OrdinalIgnoreCase);
        if(npcName?.Invoke(id) is {Length:>0} npc)
            text=text.Replace("%RKILL_VALNAME%",$"{amount} {npc}",StringComparison.OrdinalIgnoreCase).Replace("%RKILL_NAME%",npc,StringComparison.OrdinalIgnoreCase);
        return text.Replace("%RITEM_VAL%",amount.ToString(),StringComparison.OrdinalIgnoreCase).Replace("%RKILL_VAL%",amount.ToString(),StringComparison.OrdinalIgnoreCase);
    }

}
