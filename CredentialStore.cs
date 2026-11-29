using Windows.Security.Credentials;

namespace NetAtlas;

public static class CredentialStore
{
    const string Prefix = "NetAtlas.Proxy.";
    public static void Set(string name, string username, string password)
    {
        var vault = new PasswordVault();
        try { vault.Remove(vault.Retrieve(Prefix + name, username)); } catch { }
        if (!string.IsNullOrEmpty(password)) vault.Add(new PasswordCredential(Prefix + name, username, password));
    }
    public static string Get(string name)
    {
        try
        {
            var credential = new PasswordVault().FindAllByResource(Prefix + name).FirstOrDefault();
            credential?.RetrievePassword();
            return credential?.Password ?? "";
        }
        catch { return ""; }
    }
    public static void Delete(string name)
    {
        var vault = new PasswordVault();
        try { foreach (var credential in vault.FindAllByResource(Prefix + name)) vault.Remove(credential); } catch { }
    }
}
