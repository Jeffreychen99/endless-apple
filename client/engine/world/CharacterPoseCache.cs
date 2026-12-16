using Endless.Apple.Protocol;

namespace Endless.Apple.World;

public enum CharacterPose { Standing,Sitting,Walking,Attacking,Casting,ChairSitting }

/// <summary>Bounded, artwork-owner-local cache of immutable sprite composition, not actor state.</summary>
public sealed class CharacterPoseCache
{
    private readonly record struct Key(CharacterPose Pose,int Frame,int Direction,int Gender,int Skin,int Hair,int Color,
        int Boots,int Armor,int Hat,int Weapon,int Shield,int Wings,int Shoulder,int Mount,int Extra,bool Mounted);
    private readonly Dictionary<Key,IReadOnlyList<CharacterLayer>> entries=[];
    private readonly Queue<Key> insertionOrder=[];
    private readonly ItemCatalog? catalog;
    private readonly Func<CharacterLayer,bool>? hasArtwork;
    private readonly int capacity;

    public CharacterPoseCache(ItemCatalog? catalog=null,Func<CharacterLayer,bool>? hasArtwork=null,int capacity=512)
    {
        if(capacity<1)throw new ArgumentOutOfRangeException(nameof(capacity));
        this.catalog=catalog;this.hasArtwork=hasArtwork;this.capacity=capacity;
    }

    public IReadOnlyList<CharacterLayer> Get(WorldActor actor,CharacterPose pose,int frame=0)
    {
        if(pose is <CharacterPose.Standing or >CharacterPose.ChairSitting)throw new ArgumentOutOfRangeException(nameof(pose));
        if(frame<0 || frame>(pose==CharacterPose.Walking?3:pose==CharacterPose.Attacking?1:0))
            throw new ArgumentOutOfRangeException(nameof(frame));
        int Equipment(int slot)=>slot<actor.Equipment.Count?actor.Equipment[slot]:0;
        var key=new Key(pose,frame,actor.Direction,actor.Gender,actor.Skin,actor.HairStyle,actor.HairColor,
            Equipment(0),Equipment(1),Equipment(2),Equipment(3),Equipment(4),Equipment(5),Equipment(6),Equipment(7),Equipment(8),actor.Mounted);
        if(entries.TryGetValue(key,out var found))return found;
        var layers=pose switch
        {
            CharacterPose.Casting=>CharacterAppearance.Casting(actor,catalog),
            CharacterPose.ChairSitting=>CharacterAppearance.ChairSitting(actor,catalog),
            CharacterPose.Sitting=>CharacterAppearance.Sitting(actor,catalog),
            CharacterPose.Walking=>CharacterAppearance.Walking(actor,frame,catalog),
            CharacterPose.Attacking=>CharacterAppearance.Attacking(actor,frame,catalog,hasArtwork),
            _=>CharacterAppearance.Standing(actor,catalog),
        };
        layers=CharacterCosmetics.Compose(actor,layers,catalog,pose,frame);
        // Do not expose the mutable List/array returned by the composition rules.
        var value=Array.AsReadOnly(layers.ToArray());
        if(entries.Count==capacity)entries.Remove(insertionOrder.Dequeue());
        entries.Add(key,value);insertionOrder.Enqueue(key);
        return value;
    }
}
