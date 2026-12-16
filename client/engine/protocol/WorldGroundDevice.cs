namespace Endless.Apple.Protocol;

public enum GroundDeviceKind { Trap, Deployment, Portal, Grave }
public sealed record WorldGroundDevice(GroundDeviceKind Kind,int Id,int Graphic,int Variant,int X,int Y,long Expires,string Label)
{
    public string Describe(string? skillName=null)=>Kind==GroundDeviceKind.Portal?(Label.Length>0?Label:"Portal"):
        Kind==GroundDeviceKind.Grave?(Label.Length>0?Label:"Grave"):Kind==GroundDeviceKind.Trap?skillName??"Trap":Graphic switch
    {
        8=>Label.Length>0?$"{Label}’s Camp":"Camp",
        9=>"Cooking Station",
        12=>"Info Display",
        _=>Label.Length>0?Label:"Deployment"
    };
}

public sealed partial class RechargedWorldState
{
    private readonly Dictionary<(GroundDeviceKind,int),WorldGroundDevice> devices=[];
    public IReadOnlyList<WorldGroundDevice> GroundDevices {get;private set;}=[];
    private void PublishDevices()=>GroundDevices=devices.Values.ToArray();
    private void ClearDevices(){devices.Clear();GroundDevices=[];}
    private bool ExpireDevices()
    {
        if(devices.Count==0)return false;
        long now=NowMilliseconds;bool changed=false;
        foreach(var pair in devices)
            if(pair.Value.Expires>0 && pair.Value.Expires<=now){devices.Remove(pair.Key);changed=true;}
        if(changed)PublishDevices();return changed;
    }
    private bool ReceiveDevices(byte family,byte action,ReadOnlySpan<byte> bytes)
    {
        var kind=family==112?GroundDeviceKind.Trap:GroundDeviceKind.Deployment;
        bool trap=kind==GroundDeviceKind.Trap,remove=action==30;
        if(bytes.Length>60000)return false;
        var updates=new List<WorldGroundDevice>();
        try
        {
            while(!bytes.IsEmpty)
            {
                int size=remove?3:trap?8:7;
                if(bytes.Length<size)throw new InvalidDataException("Incomplete ground device.");
                var r=new EoSpanReader(bytes[..size]);
                int id=r.ReadNumber(1);
                int graphic=remove?0:r.ReadNumber(trap?2:1);
                int variant=!remove && !trap?r.ReadNumber(1):0;
                int x=r.ReadNumber(1),y=r.ReadNumber(1);
                if(!remove && trap)variant=r.ReadNumber(1);
                int ticks=remove?0:r.ReadNumber(2);
                if(x>249 || y>249)throw new InvalidDataException("Invalid ground device tile.");
                bytes=bytes[size..];
                string label="";
                if(!trap && !remove)
                {
                    int end=action==13?bytes.IndexOf((byte)255):-1;
                    var text=end<0?bytes:bytes[..end];
                    label=text.IsEmpty?"":WorldChat.Text(text,252);
                    bytes=end<0?[]:bytes[(end+1)..];
                }
                long until=ticks==0 || (!trap && ticks>=60000)?0:NowMilliseconds+900L*ticks;
                updates.Add(new(kind,id,graphic,variant,x,y,until,label));
            }
        }
        catch(InvalidDataException){return false;}
        foreach(var value in updates)
        {
            var key=(kind,value.Id);
            if(remove)devices.Remove(key);else devices[key]=value;
        }
        PublishDevices();return true;
    }
}
