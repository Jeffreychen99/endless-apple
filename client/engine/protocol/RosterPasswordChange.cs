using System.Security.Cryptography;
using System.Text;

namespace Endless.Apple.Protocol;

public sealed class RosterPasswordChange(string account,string current,string replacement)
{
    internal string Account {get;}=account;
    internal string Current {get;}=current;
    internal string Replacement {get;}=replacement;
    private static bool Printable(string value)=>value.Length is >=1 and <=16 && value.All(c=>c is >= ' ' and <= '~');
    public bool Valid=>Printable(Account) && Printable(Current) && RechargedCredentials.ValidNewPassword(Replacement) && Replacement!=Current;
}

public sealed class RosterEmailChange(string account,string current,string replacement)
{
    internal string Account {get;}=account;
    internal string Current {get;}=current;
    internal string Replacement {get;}=replacement;
    private static bool Email(string value)=>value.Length is >=3 and <=100 &&
        value.All(c=>c is >= '!' and <= '~') && value.IndexOf('@') is >0 and var at &&
        at==value.LastIndexOf('@') && at<value.Length-1;
    public bool Valid=>Account.Length is >=1 and <=16 && Account.All(c=>c is >= ' ' and <= '~') &&
        Email(Current) && Email(Replacement) && !Current.Equals(Replacement,StringComparison.OrdinalIgnoreCase);
}

public sealed partial class RechargedSession
{
    internal byte[] ChangeRosterPassword(RosterPasswordChange change)
    {
        if(wireVersion!=RechargedWireVersion.Current0459 || !change.Valid)throw new ArgumentException("Invalid password change.");
        var current=RechargedCredentials.Encode(change.Current,unchecked((byte)(credentialParameter+5)));
        var replacement=RechargedCredentials.Encode(change.Replacement,unchecked((byte)(credentialParameter+6)));
        byte[] payload=[..Encoding.ASCII.GetBytes(change.Account),255,..current,255,..replacement,255];
        try{return Packet(22,40,payload);}
        finally{CryptographicOperations.ZeroMemory(current);CryptographicOperations.ZeroMemory(replacement);CryptographicOperations.ZeroMemory(payload);}
    }
    internal byte[] ChangeRosterEmail(RosterEmailChange change)
    {
        if(wireVersion!=RechargedWireVersion.Current0459 || !change.Valid)throw new ArgumentException("Invalid recovery email change.");
        var current=RechargedCredentials.EncodeAscii(change.Current,unchecked((byte)(credentialParameter+7)));
        byte[] payload=[..Encoding.ASCII.GetBytes(change.Account),255,..current,255,..Encoding.ASCII.GetBytes(change.Replacement),255];
        try{return Packet(15,40,payload);}
        finally{CryptographicOperations.ZeroMemory(current);CryptographicOperations.ZeroMemory(payload);}
    }

}
