namespace Endless.Apple.Protocol;

public sealed record WeddingOption(int Label,string Name,int Eons);

public static class WeddingOptions
{
    // Windows checklist row zero is the fixed ceremony heading. Rows 1–7
    // are read in order at 4a53b8–4a555f; the first option defaults to on.
    public const int Default=1;
    public static IReadOnlyList<WeddingOption> Choices {get;}=Array.AsReadOnly<WeddingOption>(
    [
        new(671,"Allow objection",0),
        new(672,"Announcement",2000),
        new(673,"Bells before",1000),
        new(674,"Bells after",1000),
        new(675,"Fireworks",3000),
        new(0,"Batmaso’s Approval",5000),
        new(0,"Big Giveaway",12000)
    ]);
    public static bool Valid(int flags)=>flags>=0 && flags<(1<<Choices.Count);
    public static int Price(int flags)
    {
        if(!Valid(flags))throw new ArgumentOutOfRangeException(nameof(flags));
        int total=0;
        for(int i=0;i<Choices.Count;i++)
            if((flags&(1<<i))!=0)total+=Choices[i].Eons;
        return total;
    }
}
