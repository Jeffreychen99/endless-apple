namespace Endless.Apple.World;

/// <summary>Physical map switch metadata; unverified operands retain neutral names; ActivationSound names the verified byte.</summary>
public readonly record struct MapMechanism(int X,int Y,int Id,int Flags,int Behavior,
    int Operand1,int Operand2,int Operand3)
{
    public bool Silent=>(Flags&32)!=0;
    public int ActivationSound=>Operand3;
    public int Kind=>Flags&7;
    public bool InvertActivation=>Behavior/8!=0;
}
