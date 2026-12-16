namespace Endless.Apple.iOS;

/// <summary>Platform display opportunities. Callbacks and ownership stay on the UI thread.</summary>
internal interface IWorldFramePulse
{
    event Action Tick;
    bool Active {set;}
}
