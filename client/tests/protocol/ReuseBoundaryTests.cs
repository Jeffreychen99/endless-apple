using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Text.Json;

internal static class ReuseBoundaryTests
{
    public static int Run()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Reuse boundary: "+why);checks++;}
        using(var fixture=typeof(ReuseBoundaryTests).Assembly.GetManifestResourceStream("ProtocolReferenceVectors")!)
        using(var json=JsonDocument.Parse(fixture))
        {
            foreach(var row in json.RootElement.GetProperty("numbers").EnumerateArray())
            {
                var value=row.GetProperty("value").GetInt32();var width=row.GetProperty("width").GetInt32();
                var expected=Convert.FromHexString(row.GetProperty("hex").GetString()!);
                Check(EoWire.Number(value,width).SequenceEqual(expected) && EoWire.Number(expected)==value,"independent pinned eolib-python vector");
            }
        }
        // Independent base-253 arithmetic, including all width boundaries.
        var random=new Random(1947);
        for(var width=1;width<=4;width++)
        {
            var limit=(long)Math.Min(int.MaxValue,Math.Pow(253,width)-1);
            foreach(var value in new[]{0L,1,252,253,64008,64009,16194276,16194277,int.MaxValue}.Where(v=>v<=limit)
                .Concat(Enumerable.Range(0,1000).Select(_=>random.NextInt64(limit+1))))
            {
                var expected=Enumerable.Repeat((byte)254,width).ToArray();var remainder=value;
                for(var i=0;i==0 || remainder>0;i++,remainder/=253)expected[i]=(byte)(remainder%253+1);
                var actual=EoWire.Number((int)value,width);
                Check(actual.SequenceEqual(expected) && EoWire.Number(actual)==value,"canonical number and round trip");
                var output=new byte[width+2];output[0]=99;output[^1]=88;
                EoWire.WriteNumber((int)value,output.AsSpan(1,width));
                Check(output[0]==99 && output[^1]==88 && output.AsSpan(1,width).SequenceEqual(expected),"bounded span write");
            }
        }
        foreach(var malformed in new byte[][]{[],[0],[255],[2,254,2],[253,253,253,253],new byte[5]})
        {try{EoWire.Number(malformed);throw new Exception("accepted malformed number");}catch(InvalidDataException){checks++;}}
        var reader=new EoSpanReader([2,254,65,66]);
        Check(reader.ReadNumber(2)==1 && reader.ReadLatin1(2)=="AB" && reader.Remaining==0,"strict cursor fields");reader.EnsureEnd();
        try{reader.ReadBytes(1);throw new Exception("accepted truncation");}catch(InvalidDataException){checks++;}
        Check(reader.Position==4,"truncation does not advance");
        var invalid=new EoSpanReader([0]);
        try{invalid.ReadNumber(1);throw new Exception("accepted invalid field");}catch(InvalidDataException){checks++;}
        Check(invalid.Position==0,"malformed field does not advance");
        var bytes=new byte[4];var writer=new EoSpanWriter(bytes);writer.WriteNumber(500,2);writer.WriteBytes("AB"u8);writer.EnsureEnd();
        Check(bytes.SequenceEqual(new byte[]{248,2,65,66}),"writer combines fields");
        try{writer.WriteNumber(1,1);throw new Exception("overflowing writer");}catch(ArgumentException){checks++;}
        Check(writer.Position==4,"failed write does not advance");
        foreach(var (value,width) in new[]{(-1,1),(253,1),(64009,2),(16194277,3),(1,0),(1,5)})
        {try{EoWire.Number(value,width);throw new Exception("unbounded write");}catch(ArgumentOutOfRangeException){checks++;}}
        var allocationStart=GC.GetAllocatedBytesForCurrentThread();var outputBuffer=new byte[4];
        for(var i=0;i<10000;i++)EoWire.WriteNumber(i,outputBuffer);
        Check(GC.GetAllocatedBytesForCurrentThread()-allocationStart<1024,"span codec stays allocation free");
        Check(EoWire.Frame([1,2]).SequenceEqual(new byte[]{3,254,1,2}),"frame prefix preservation");

        // Directed edges, walls, unreachable targets and legal first steps.
        for(var trial=0;trial<150;trial++)
        {
            var blocked=new HashSet<(int,int)>();for(var i=0;i<100;i++)blocked.Add((random.Next(20),random.Next(20)));
            var sx=random.Next(20);var sy=random.Next(20);var tx=random.Next(20);var ty=random.Next(20);
            blocked.Remove((sx,sy));blocked.Remove((tx,ty));
            bool Step(int fx,int fy,int x,int y)=>!blocked.Contains((x,y)) && !(fx==8 && x==9 && fy%3==0);
            var reference=WorldPathfinder.NearestGoal(20,20,sx,sy,[(0,tx,ty)],Step);
            var actual=WorldPathfinder.Route(20,20,sx,sy,tx,ty,Step);
            Check(reference?.Steps==actual?.Steps,"A* matches independent multi-goal BFS distance");
            if(actual is {Direction:{} d})
            {
                var nx=sx+(d==1?-1:d==3?1:0);var ny=sy+(d==2?-1:d==0?1:0);
                Check(Step(sx,sy,nx,ny),"first step respects directed edges");
                Check(WorldPathfinder.NearestGoal(20,20,nx,ny,[(0,tx,ty)],Step)?.Steps==actual.Value.Steps-1,"first step belongs to a shortest route");
            }
        }
        // Combined preference lookup must equal two independent route queries, including shared tiles.
        for(var trial=0;trial<150;trial++)
        {
            var walls=new HashSet<(int,int)>();for(var i=0;i<45;i++)walls.Add((random.Next(16),random.Next(16)));
            var goals=Enumerable.Range(0,8).Select(id=>(Id:id,X:random.Next(16),Y:random.Next(16))).ToArray();
            goals[1]=(1,goals[0].X,goals[0].Y);
            var preferred=trial%10;
            bool Step(int fx,int fy,int x,int y)=>!walls.Contains((x,y)) && !(fx==6 && x==7 && fy%2==0);
            var nearest=WorldPathfinder.NearestGoal(16,16,0,0,goals,Step);
            var preferredRoute=WorldPathfinder.NearestGoal(16,16,0,0,goals.Where(g=>g.Id==preferred),Step);
            var combined=WorldPathfinder.NearestGoalRoutes(16,16,0,0,goals,Step,preferred);
            Check(combined.Nearest==nearest && combined.Preferred==preferredRoute,"combined nearest/preferred preserves distances, identity and tie order");
        }
        // Independent exhaustive Dijkstra oracle for weighted first-step optimality.
        for(var trial=0;trial<30;trial++)
        {
            var walls=new HashSet<(int,int)>();for(var i=0;i<10;i++)walls.Add((random.Next(8),random.Next(8)));
            walls.Remove((0,0));walls.Remove((7,7));var risk=Enumerable.Range(0,64).Select(_=>random.Next(5)).ToArray();
            bool Enter(int fx,int fy,int x,int y)=>!walls.Contains((x,y)) && !(fx==3 && x==4 && fy==2);
            int Extra(int x,int y)=>risk[y*8+x];
            int Cost(int sx,int sy)
            {
                var best=Enumerable.Repeat(int.MaxValue,64).ToArray();var done=new bool[64];best[sy*8+sx]=0;
                for(var round=0;round<64;round++)
                {
                    var at=-1;for(var i=0;i<64;i++)if(!done[i] && best[i]!=int.MaxValue && (at<0 || best[i]<best[at]))at=i;
                    if(at<0)return int.MaxValue;if(at==63)return best[at];done[at]=true;var x=at%8;var y=at/8;
                    foreach(var (nx,ny) in new[]{(x-1,y),(x+1,y),(x,y-1),(x,y+1)})
                        if(nx>=0 && ny>=0 && nx<8 && ny<8 && Enter(x,y,nx,ny))best[ny*8+nx]=Math.Min(best[ny*8+nx],best[at]+1+Extra(nx,ny));
                }
                return int.MaxValue;
            }
            var route=WorldPathfinder.Route(8,8,0,0,7,7,Enter,Extra);var optimal=Cost(0,0);
            if(route is not {Direction:{} direction})Check(optimal==int.MaxValue,"weighted unreachable state matches exhaustive oracle");
            else
            {
                var nx=direction==3?1:0;var ny=direction==0?1:0;
                Check(direction is 0 or 3 && Cost(nx,ny)!=int.MaxValue && 1+Extra(nx,ny)+Cost(nx,ny)==optimal,"weighted first step belongs to an optimal exposure route");
            }
        }
        var calls=0;var open=WorldPathfinder.Route(100,100,0,0,99,99,(_,_,_,_)=>{calls++;return true;});
        Check(open is {Steps:198} && calls<1000,"single-goal A* avoids whole-map flooding");
        Check(WorldPathfinder.Route(5,5,0,0,8,8,(_,_,_,_)=>true)is null,"out of bounds destination");
        Check(WorldPathfinder.AttackPosition(5,5,1,1,7,2,1,(_,_,_,_)=>false)is {Steps:0},"adjacent attack remains stationary");
        return checks;
    }
}
