namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // Portal identity is its tile. A grave instead has its own server identity.
    internal const byte MapPortalFamily=212;
    private bool ReceiveMapMarkers(GroundDeviceKind kind,byte action,ReadOnlySpan<byte> bytes)
    {
        bool portal=kind==GroundDeviceKind.Portal;
        if(action==30)
        {
            if(!portal || bytes.Length!=2)return false;
            try
            {
                int x=EoWire.Number(bytes[..1]),y=EoWire.Number(bytes[1..]);
                if(x>249 || y>249)return false;
                devices.Remove((kind,x+256*y));PublishDevices();PortalSound(134,x,y);
                return true;
            }
            catch(InvalidDataException){return false;}
        }
        var updates=new List<WorldGroundDevice>();
        try
        {
            while(!bytes.IsEmpty)
            {
                int separator=action==13?bytes.IndexOf((byte)255):-1;
                var fields=separator<0?bytes:bytes[..separator];
                var r=new EoSpanReader(fields);
                int id=r.ReadNumber(1);
                int graphic=portal?r.ReadNumber(1):0;
                int x=r.ReadNumber(1),y=r.ReadNumber(1),variant=r.ReadNumber(1),ticks=r.ReadNumber(2);
                if(x>249 || y>249)return false;
                string name=r.Remaining==0?"":WorldChat.Text(r.ReadBytes(r.Remaining),252);
                // Mapportal 791f44 ticks every 900 ms and fades the last ten actor ticks.
                updates.Add(new(kind,portal?x+256*y:id,portal?graphic:variant,variant,x,y,NowMilliseconds+900L*ticks+1000,name));
                bytes=separator<0?[]:bytes[(separator+1)..];
            }
        }
        catch(InvalidDataException){return false;}
        foreach(var marker in updates)
        {
            var key=(kind,marker.Id);
            devices[key]=devices.TryGetValue(key,out var old)?old with {Expires=marker.Expires}:marker;
            if(portal && action==17)PortalSound(134,marker.X,marker.Y);
        }
        PublishDevices();return true;
    }
    private void PortalSound(int id,int x,int y)
    {
        if(Player is {} listener && controlSounds.Count<32)
            controlSounds.Enqueue(new(id,WorldSoundCue.DistanceGain(x,y,listener.X,listener.Y)){Bank=WorldSoundBank.Client});
    }
}
