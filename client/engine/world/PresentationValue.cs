namespace Endless.Apple.World;

/// <summary>Typed change gate. The first value, including null/default, always publishes.</summary>
public sealed class PresentationValue<T>
{
    private bool initialized;
    private T? previous;
    public bool Changed(T current)
    {
        if(initialized && EqualityComparer<T>.Default.Equals(previous!,current))return false;
        initialized=true;previous=current;return true;
    }
}
