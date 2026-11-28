/// <summary>
/// Epic Online Services product settings (Epic Developer Portal -> Product Settings).
///
/// The client id / secret are NOT in source control: they live in <c>EosSecrets.cs</c> next to this
/// file (git-ignored). Copy <c>Tools/EosSecrets.cs.example</c> to <c>Assets/Scripts/Eos/EosSecrets.cs</c>
/// and fill in your client credentials. Without it the game still builds; online hosting then falls
/// back to Unity Relay.
///
/// The client policy behind those credentials must allow Connect (device id login), Lobbies and P2P.
/// Build-Patch-Tool (BPT) credentials are only for uploading builds and must never go in the game.
/// </summary>
public static partial class EosConfig
{
    public const string ProductName = "Larp Seek";
    public const string ProductVersion = "1.0";

    public const string ProductId = "49cf06590d7c406595be365380dd1c3e";
    public const string SandboxId = "9ffec2da641d4c6cac7ed1d975bb34e2";
    public const string DeploymentId = "655c653721244e67b989a279e2bb6fa3";

    /// <summary>Lobby bucket: only builds using the same bucket can find each other.</summary>
    public const string LobbyBucket = "larpseek:v1";
    /// <summary>P2P socket name shared by host and clients.</summary>
    public const string SocketName = "LarpSeekP2P";

    static string s_clientId, s_clientSecret;
    static bool s_loaded;

    public static string ClientId { get { Load(); return s_clientId ?? string.Empty; } }
    public static string ClientSecret { get { Load(); return s_clientSecret ?? string.Empty; } }
    public static bool HasCredentials => !string.IsNullOrEmpty(ClientId) && !string.IsNullOrEmpty(ClientSecret);

    static void Load()
    {
        if (s_loaded) return;
        s_loaded = true;
        LoadSecrets(ref s_clientId, ref s_clientSecret);
    }

    /// <summary>Implemented by the local, git-ignored EosSecrets.cs (absent = no EOS credentials).</summary>
    static partial void LoadSecrets(ref string clientId, ref string clientSecret);
}
