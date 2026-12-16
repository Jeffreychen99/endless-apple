using System.Text;
namespace Endless.Apple.Protocol;

public sealed record WorldPlayerReport(string Name,string Reason)
{
    public bool Valid=>Name.Length is >=3 and <=16 && WorldChat.ValidPlayerName(Name) &&
        Reason.Length is >0 and <=48 && !string.IsNullOrWhiteSpace(Reason) && Reason.All(c=>c is >= ' ' and <= '~');
}
public sealed partial class RechargedSession
{
    internal byte[] ReportPlayer(WorldPlayerReport report)
    {
        if(wireVersion!=RechargedWireVersion.Current0459 || !report.Valid)throw new ArgumentException("Invalid player report.");
        return Packet(53,51,[..Encoding.ASCII.GetBytes(report.Name),255,..Encoding.ASCII.GetBytes(report.Reason)]);
    }
}
public sealed partial class RechargedWorldState
{
    public bool RequestPlayerReport(WorldPlayerReport report)=>worldWireVersion==RechargedWireVersion.Current0459 &&
        Entered && !TransitionPending && !HumanVerificationRequired && report.Valid &&
        moves.Writer.TryWrite(new(CommandKind.PlayerReport,0,Generation:SceneRevision,Report:report));
}
