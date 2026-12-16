using Endless.Apple.Protocol;
namespace Endless.Apple.World;

// EEF 0.4.56 stores successive cumulative class thresholds in two tables.
public sealed class ClassExperienceTables(int[] training,int[] knowledge)
{
    public static ClassExperienceTables Load(string root)
    {
        var path=Path.Combine(root,"data","pub","dat_exps001.epf");
        var reader=new EoSpanReader(CurrentPubFormat.Records(File.ReadAllBytes(path),"EEF"u8,56));
        var tables=new ClassExperienceTables(ReadTable(ref reader),ReadTable(ref reader));
        reader.EnsureEnd();return tables;
    }
    private static int[] ReadTable(ref EoSpanReader reader)
    {
        int count=reader.ReadNumber(2);
        if(count==0 || count>reader.Remaining/4)throw new InvalidDataException("Incomplete class experience table.");
        var values=new int[count];
        for(int i=0;i<count;i++)
        {
            values[i]=reader.ReadNumber(4);
            if(i>0 && values[i]<values[i-1])throw new InvalidDataException("Invalid class experience thresholds.");
        }
        return values;
    }
    public double Fraction(int level,int total,int cap,bool isKnowledge)
    {
        var values=isKnowledge?knowledge:training;
        if(level<0 || cap<=0)return 0;
        if(level>=Math.Min(cap,values.Length-1))return 1;
        int span=values[level+1]-values[level];
        return span>0?Math.Clamp((total-(double)values[level])/span,0,1):0;
    }
    public (int Total,int? NextLevel) Display(int level,int total,int cap,bool isKnowledge)
    {
        var values=isKnowledge?knowledge:training;
        int maximum=values[Math.Clamp(cap,0,values.Length-1)];
        int step=level<0 || level>=values.Length-1?0:values[level+1]-values[level];
        return (Math.Min(total,maximum),cap==0?null:step);
    }
}
