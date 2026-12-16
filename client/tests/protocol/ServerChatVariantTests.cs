using Endless.Apple.Protocol;

internal static class ServerChatVariantTests
{
    public static int Run()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var world=new RechargedWorldState(42);
        foreach(var action in new byte[]{180,12})foreach(var terminated in new[]{false,true})
        {
            var before=world.ChatEntries.Count;
            Check(world.Apply([action,200,.."Guide"u8.ToArray(),255,.."A server message"u8.ToArray(),..(terminated?new byte[]{255}:[])]),"named server message handled");
            var entry=world.ChatEntries.Last();
            Check(entry.Channel==(action==180?WorldChatChannel.Guide:WorldChatChannel.System) && entry.Speaker=="Guide" && entry.Message=="A server message" && entry.PlayerId is null && world.ChatEntries.Count==before+1,"private guide and named server channels retain their own audience and sender");
            Check(world.Actors.Count==0 && !world.ChatMuted && !world.CanSendChat && !world.CanSendPartyChat && world.Inventory is null,"incoming notice grants no gameplay or staff permissions");
        }
        foreach(var action in new byte[]{180,12})
        {
            byte[][] invalid=[ [action,200], [action,200,255,65], [action,200,65,255],
                [action,200,65,255,65,255,65], [action,200,65,255,65,255,255],
                [action,200,65,0,255,65], [action,200,65,255,10],
                [action,200,..Enumerable.Repeat((byte)65,33),255,65],
                [action,200,65,255,..Enumerable.Repeat((byte)65,2049)] ];
            foreach(var packet in invalid){var before=world.ChatEntries.Count;world.Apply(packet);Check(world.ChatEntries.Count==before && world.ChatStatus is not null,"bad named notice is skipped atomically");}
        }
        world.Apply([56,200,.."Server status"u8.ToArray()]);
        Check(world.ChatEntries.Last().Speaker=="Server" && world.ChatEntries.Last().Channel==WorldChatChannel.System && world.ChatEntries.Last().Message=="Server status","raw47 plain server log retains text");
        for(var i=0;i<210;i++)world.Apply([12,200,65,255,66]);
        Check(world.ChatEntries.Count==WorldChat.HistoryLimit,"new notice paths share bounded history");
        foreach(var channel in new[]{WorldChatChannel.System})Check(WorldChat.Validate(new(channel,"hello")) is not null,"read-only notices do not expose outbound admin channel");
        return checks;
    }
}
