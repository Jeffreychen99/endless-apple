namespace Endless.Apple.Protocol;

public static class WorldTextItem
{
    // Desktop input mode12 is configured with filter1 and a12-character cap
    // (664071 /6640dc ->4e6868 ->47a950/47a97c). Submit requires at least4.
    public const int MinimumLength=4,MaximumLength=12;
    public static string? Validate(string? text)
    {
        if(string.IsNullOrWhiteSpace(text) || text.Length<MinimumLength)return "Enter at least 4 characters.";
        if(text.Length>MaximumLength)return "Use at most 12 characters.";
        if(text.Any(c=>c is <' ' or >'~'))return "Use plain letters, numbers and punctuation.";
        return null;
    }
}
