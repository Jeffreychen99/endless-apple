namespace Endless.Apple.Protocol;

public sealed record ClassProgress(int TrainingLevel,int TrainingTotal,int KnowledgeLevel,int KnowledgeTotal);

public sealed partial class RechargedWorldState
{
    public IReadOnlyList<ClassProgress>? ClassProgressRows {get;private set;}
    public void CloseClassProgress()=>ClassProgressRows=null;

    private bool ReceiveClassProgress(byte action,ReadOnlySpan<byte> data)
    {
        const int classes=7;
        if(action==36 && data.Length>=1+12*classes)
        {
            var reader=new EoSpanReader(data[1..]);
            var rows=new ClassProgress[classes];
            for(int i=0;i<rows.Length;i++)
                rows[i]=new(reader.ReadNumber(2),reader.ReadNumber(4),reader.ReadNumber(2),reader.ReadNumber(4));
            ClassProgressRows=Array.AsReadOnly(rows);
            return true;
        }
        if(action==22 && data.Length>=5 && ClassProgressRows is {} previous)
        {
            int index=EoWire.Number(data[..1])-1;
            if((uint)index>=previous.Count)return false;
            var rows=previous.ToArray();
            rows[index]=rows[index] with {KnowledgeTotal=EoWire.Number(data.Slice(1,4))};
            ClassProgressRows=Array.AsReadOnly(rows);
            return true;
        }
        return false;
    }
}
