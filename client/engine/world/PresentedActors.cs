using System.Collections;
using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Worker-local view of an immutable snapshot with just the local presentation replaced.</summary>
internal sealed class PresentedActors : IReadOnlyList<WorldActor>
{
    private WorldActor[] source=[];
    private int replaced=-1;
    private WorldActor? actor;
    public void Set(WorldActor[] actors,int? playerId,(int X,int Y) destination,int? direction=null)
    {
        source=actors;replaced=Array.FindIndex(actors,a=>a.Id==playerId);
        actor=replaced<0?null:actors[replaced] with {X=destination.X,Y=destination.Y,
            Direction=direction??(destination.X>actors[replaced].X?3:destination.X<actors[replaced].X?1:destination.Y>actors[replaced].Y?0:2)};
    }
    internal WorldActor[] Source=>source;
    public int Count=>source.Length;
    public WorldActor this[int index]=>index==replaced?actor!:source[index];
    public IEnumerator<WorldActor> GetEnumerator(){for(var i=0;i<source.Length;i++)yield return this[i];}
    IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();
    public void Clear(){source=[];actor=null;replaced=-1;}
}
