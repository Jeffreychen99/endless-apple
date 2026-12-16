using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>The base rule table in the Windows release's EDS 5.2 data.</summary>
public sealed class DesktopChatFilter
{
    private sealed record Rule(string Pattern,string Replacement,int MinimumLevel);
    private static readonly string[] fallbackReplacements=["da","daa","ba","baa","dada"];
    private static readonly string[] duckReplacements=["quaa","quaquack"];
    private readonly Rule[] rules;
    private DesktopChatFilter(Rule[] rules)=>this.rules=rules;

    public static DesktopChatFilter Load(string root)
        =>Parse(File.ReadAllBytes(Path.Combine(root,"data","data","dat001.eds")));

    public static DesktopChatFilter Parse(ReadOnlySpan<byte> data)
    {
        if(data.Length<9 || !data[..5].SequenceEqual("EDS\x05\x02"u8))
            throw new InvalidDataException("Unsupported chat rule table.");
        var reader=new EoSpanReader(data[5..]);
        var trackCount=reader.ReadNumber(2);
        if(trackCount>1024)throw new InvalidDataException("Too many music entries.");
        for(var i=0;i<trackCount;i++)reader.ReadBytes(reader.ReadNumber(1));
        var ruleCount=reader.ReadNumber(2);
        if(ruleCount>4096)throw new InvalidDataException("Too many chat rules.");
        var rules=new Rule[ruleCount];
        for(var i=0;i<rules.Length;i++)
        {
            var pattern=DialogCatalog.ReadText(ref reader);
            var replacement=DialogCatalog.ReadText(ref reader);
            var minimum=DialogCatalog.ReadText(ref reader);
            DialogCatalog.ReadText(ref reader); // Auxiliary Windows rule field.
            if(pattern.Length==0 || minimum is not ("0" or "1" or "2"))
                throw new InvalidDataException("Invalid chat rule.");
            rules[i]=new(pattern,replacement,minimum[0]-'0'+1);
        }
        reader.EnsureEnd();
        return new(rules);
    }

    public string Filter(string message,WorldChatFilterPolicy policy)
    {
        message=LimitSymbols(message);
        if(message.Length>=4)
        {
            Span<int> occurrences=stackalloc int[126];
            occurrences.Clear();
            var limit=message.Length/2+2;
            foreach(var symbol in message)
            {
                if(symbol>=occurrences.Length)continue;
                var count=++occurrences[symbol];
                if(limit>=11 && count>=limit)return "";
                if(limit<11 && count==message.Length)return "";
            }
        }
        if(policy.Level<=0 || message.Length==0)return message.Trim();
        var replacements=0;
        var searchText=LowerAscii(message);
        foreach(var rule in rules)
        {
            if(policy.Level<rule.MinimumLevel)continue;
            var fuzzy=policy.MatchMode==2 && rule.Pattern.Length>=3;
            while(true)
            {
                var (index,length,gaps)=fuzzy?FindFuzzy(searchText,rule.Pattern,policy.GapLimit)
                    :(searchText.IndexOf(rule.Pattern,StringComparison.Ordinal),rule.Pattern.Length,0);
                if(index<0)break;
                var end=index+length;
                if(rule.Pattern.Length<4 && (fuzzy ? gaps!=0
                    : (index>0 && message[index-1]!=' ') || (end<message.Length && message[end]!=' ')))
                    break;
                if(++replacements>5)return "";
                if(policy.MatchMode>0)
                {
                    while(index>0 && message[index-1]!=' ')index--;
                    while(end<message.Length && message[end]!=' ')end++;
                }
                var replacement=Replacement(rule.Replacement,policy.ReplacementMode);
                message=string.Concat(message.AsSpan(0,index),replacement,message.AsSpan(end));
                if(index>0 && index<message.Length && message[index-1]==' ' && message[index]==' ')
                    message=message.Remove(index-1,1);
                searchText=LowerAscii(message);
            }
        }
        return message.Trim();
    }

    private static string LimitSymbols(string message)
    {
        var count=0;
        for(var i=0;i<message.Length;i++)
        {
            if(!IsCountedSymbol(message[i]) || ++count<13)continue;
            var kept=new System.Text.StringBuilder(message.Length).Append(message.AsSpan(0,i));
            for(var next=i+1;next<message.Length;next++)
                if(!IsCountedSymbol(message[next]))kept.Append(message[next]);
            return kept.ToString();
        }
        return message;
    }

    private static bool IsCountedSymbol(char value)=>value!='*' &&
        (value is >' ' and <'0' or >'9' and <'A' or >'Z' and <'a' or >='{');

    private static string Replacement(string specified,int mode)=>mode switch
    {
        1=>"**",
        2=>fallbackReplacements[Random.Shared.Next(fallbackReplacements.Length)],
        3 when specified.Length>0=>specified,
        3=>fallbackReplacements[Random.Shared.Next(fallbackReplacements.Length)],
        4 when specified.Length>0=>specified,
        4=>duckReplacements[Random.Shared.Next(duckReplacements.Length)],
        _=>""
    };

    private static (int Index,int Length,int Gaps) FindFuzzy(string message,string pattern,int gapLimit)
    {
        for(var index=0;index<=message.Length-pattern.Length;index++)
        {
            if(message[index]!=pattern[0])continue;
            var matched=1;
            var skipped=0;
            for(var next=index+1;next<message.Length;next++)
            {
                var ch=message[next];
                if(ch==pattern[matched])
                {
                    if(++matched==pattern.Length)return (index,next-index+1,skipped);
                }
                else if(skipped>gapLimit || next==message.Length-1)
                {
                    // The Windows matcher resumes two positions after the failed start.
                    index++;
                    break;
                }
                else if(ch is <= ' ' or >= 'a' and <= 'z' or >= '0' and <= '9')skipped++;
            }
        }
        return (-1,0,0);
    }

    private static string LowerAscii(string message)
    {
        var first=message.AsSpan().IndexOfAnyInRange('A','Z');
        if(first<0)return message;
        return string.Create(message.Length,(message,first),static (output,state)=>
        {
            state.message.AsSpan(0,state.first).CopyTo(output);
            for(var i=state.first;i<output.Length;i++)
            {
                var value=state.message[i];
                output[i]=value is >= 'A' and <= 'Z' ? (char)(value+('a'-'A')) : value;
            }
        });
    }
}
