using Foundation;
using System.Security.Cryptography;

namespace Endless.Apple.iOS;

/// <summary>Existing installation identifier shared by connection check and sign-in.</summary>
internal static class InstallationIdentity
{
    private const string Key="EndlessAppleInstallationID";
    internal static string GetOrCreate(NSUserDefaults? preferences=null)
    {
        var store=preferences??NSUserDefaults.StandardUserDefaults;
        var identity=store.StringForKey(Key);
        if(identity is not null)return identity;
        identity=RandomNumberGenerator.GetInt32(100000000,int.MaxValue).ToString();
        store.SetString(identity,Key);
        return identity;
    }
#if DEBUG
    internal static void VerifyPersistence()
    {
        // Isolated suite: never reads, changes or prints the user's real installation ID.
        using var store=new NSUserDefaults("dev.endlessapple.client.identity-verification",NSUserDefaultsType.SuiteName);
        store.RemoveObject(Key);
        try
        {
            var first=GetOrCreate(store);
            if(!int.TryParse(first,out var value) || value<100000000 || GetOrCreate(store)!=first)
                throw new InvalidOperationException("Installation identity did not persist.");
            store.SetString("existing-value",Key);
            if(GetOrCreate(store)!="existing-value")throw new InvalidOperationException("Existing identity was replaced.");
            store.SetString("",Key);
            if(GetOrCreate(store)!="")throw new InvalidOperationException("Legacy identity handling changed.");
        }
        finally{store.RemoveObject(Key);}
    }
#endif
}
