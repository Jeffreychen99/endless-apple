namespace Endless.Apple.World;

/// <summary>6f6884 initialization and5c023c persistent radial-particle state.</summary>
internal sealed class DesktopGlowParticles:IDesktopEmitterState
{
    private static readonly (int Range,int Offset)[] small=[(10,15),(10,1),(7,0),(10,10),(10,10),(10,10),(7,23),(10,10),(10,15),(9,20)];
    private static readonly (int Range,int Offset)[] large=[(20,10),(15,1),(11,0),(15,16),(10,15),(15,16),(11,29),(15,16),(20,10),(9,32)];
    private static readonly (int Range,int Offset)[] falling=[(20,10),(8,3),(11,0),(8,11),(10,15),(8,11),(11,29),(8,11),(20,10),(8,21)];
    private readonly int kind,size;
    private readonly ulong initialSeed;
    private readonly bool initialize;
    // Five position/vector/counter pairs and two shared course counters.
    private readonly byte[] state=new byte[32];
    private Span<byte> Positions=>state.AsSpan(0,10);
    private Span<byte> Vectors=>state.AsSpan(10,10);
    private Span<byte> Counters=>state.AsSpan(20,10);
    private Span<byte> Course=>state.AsSpan(30,2);
    private long? renderedTick;
    private DesktopEffectRandom renderRandom;
    internal static bool Required(int kind)=>kind is 14 or 19 or 20 or 21;
    internal DesktopGlowParticles(int kind,int size,ulong seed,bool initialize=true)
    {
        if(!Required(kind))throw new ArgumentOutOfRangeException(nameof(kind));
        this.kind=kind;this.size=size;initialSeed=seed;this.initialize=initialize;Reset();
    }
    public void Reset()
    {
        Array.Clear(state);renderedTick=null;renderRandom=default;
        if(!initialize)return;
        var random=new DesktopEffectRandom(initialSeed);random.Next(); // Original frame seed at record32.
        var ranges=kind==21?falling:size<50?small:large;
        for(var i=0;i<10;i++)Positions[i]=(byte)(random.Next()%(uint)ranges[i].Range+ranges[i].Offset);
        for(var i=0;i<5;i++)
        {
            Counters[i*2]=(byte)(random.Next()%(kind==21?8u:4u));
            Counters[i*2+1]=(byte)(random.Next()%(kind==21?8u:4u));
            if(kind!=21){Vectors[i*2]=(byte)(random.Next()%2);Vectors[i*2+1]=(byte)(random.Next()%2);}
        }
    }
    internal void Apply(int diameter,Span<byte> alpha,long now,bool alternate,ref DesktopEffectRandom random)
    {
        if(alpha.Length!=diameter*diameter)throw new ArgumentException("Invalid glow mask.");
        if(diameter==0)return;
        var tick=now/100;
        if(renderedTick is {} previous && tick<previous)Reset();
        if(renderedTick!=tick){Update(ref random);renderRandom=random;renderedTick=tick;}
        var draw=renderRandom;
        var offset=diameter/2-20;
        for(var i=0;i<5;i++)
        {
            var counter=Counters[i];
            var x=unchecked((byte)(Positions[i*2]+offset));var y=unchecked((byte)(Positions[i*2+1]+offset));
            if(kind is 14 or 19 && counter<11)
            {
                var value=Math.Abs(5-counter);
                if(kind==14)Put(alpha,diameter,x,y,value*35);
                else
                {
                    for(var dx=-2;dx<=2;dx++)for(var dy=-2;dy<=2;dy++)Put(alpha,diameter,x+dx,y+dy,value*5);
                    Put(alpha,diameter,x,y,value*25);Put(alpha,diameter,x-2,y,value*10);Put(alpha,diameter,x-1,y,value*20);Put(alpha,diameter,x+1,y,value*20);Put(alpha,diameter,x+2,y,value*10);
                    Put(alpha,diameter,x,y-1,value*20);Put(alpha,diameter,x,y+1,value*20);
                }
            }
            else if(kind==20)
            {
                var phaseX=(Counters[i*2]+Course[0])&3;var phaseY=(Counters[i*2+1]+Course[1])&3;
                if(phaseX==1)x=unchecked((byte)(x-Vectors[i*2]));else if(phaseX==2)x=unchecked((byte)(x+Vectors[i*2]));
                if(phaseY==1)y=unchecked((byte)(y-Vectors[i*2+1]));else if(phaseY==2)y=unchecked((byte)(y+Vectors[i*2+1]));
                Put(alpha,diameter,x,y,160);
                if(draw.Next()%3!=0){Put(alpha,diameter,x-1,y,120);Put(alpha,diameter,x+1,y,120);Put(alpha,diameter,x,y-1,120);}
            }
            else if(kind==21 && counter<9)
            {
                x=Positions[i*2];y=unchecked((byte)(Positions[i*2+1]+8-counter));
                var value=DesktopGlowPlane.Read(alpha,diameter,x,y-1);
                Put(alpha,diameter,x,y-2,Math.Min(250,value*2));Put(alpha,diameter,x,y-1,Math.Min(250,value*4));
                if(alternate)Put(alpha,diameter,x,y,200);
            }
        }

    }
    private static void Put(Span<byte> alpha,int diameter,int x,int y,int value)=>DesktopGlowPlane.Write(alpha,diameter,x,y,unchecked((byte)value));
    private void Update(ref DesktopEffectRandom random)
    {
        if(kind==20)
        {
            for(var axis=0;axis<2;axis++)
            {
                if(Course[axis]==0)
                {
                    // The release updates four vectors but draws all five particles.
                    for(var i=0;i<4;i++)Vectors[i*2+axis]=(byte)(random.Next()%2);
                    Course[axis]=(byte)((random.Next()%2)*4+4);
                }
                Course[axis]--;
            }
            return;
        }
        for(var i=0;i<5;i++)
        {
            if(Counters[i]==0)Counters[i]=kind switch
            {14=>(byte)((random.Next()%5)*4+8),19=>(byte)(random.Next()%10+20),_=>(byte)((random.Next()%3)*4+8)};
            Counters[i]--;
        }
    }
}
