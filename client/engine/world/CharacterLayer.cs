namespace Endless.Apple.World;

/// <summary>Backend-neutral ordered sprite command, resolved against an artwork archive by its consumer.</summary>
public sealed record CharacterLayer(int Archive, int Graphic, int Left, int Top,
    bool Flip, int SourceX = 0, int SourceY = 0, int? Width = null, int? Height = null, int Opacity = 255);

