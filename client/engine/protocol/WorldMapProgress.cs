namespace Endless.Apple.Protocol;

public sealed record WorldMapProgress(int Kind,int Maximum,int Current)
{
    public string Title => Kind switch
    {
        1=>"Catching Fireflies",2=>"Defeating Rats",3=>"Rescued Turtle Hatchlings",
        4=>"Caught Old Drag",5=>"Ghost Energy",_=>""
    };
}

public sealed partial class RechargedWorldState
{
    public WorldMapProgress? MapProgress {get;private set;}
    private void SetMapProgress(int kind,int maximum,int current)=>
        MapProgress=kind>0?new(kind,maximum,Math.Clamp(current,0,maximum)):null;

    private bool ReceiveMapProgress(byte action,ReadOnlySpan<byte> body)
    {
        if(body.Length!=(action==40?3:2))return false;
        try
        {
            var r=new EoSpanReader(body);
            if(action==40)SetMapProgress(r.ReadNumber(1),r.ReadNumber(2),0);
            else if(MapProgress is {} meter)SetMapProgress(meter.Kind,meter.Maximum,r.ReadNumber(2));
            return true;
        }
        catch(InvalidDataException){return false;}
    }
}
