using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Epic.OnlineServices;
using Epic.OnlineServices.Connect;
using Epic.OnlineServices.Lobby;
using Epic.OnlineServices.Logging;
using Epic.OnlineServices.Platform;
using UnityEngine;

/// <summary>
/// Minimal Epic Online Services host: loads the SDK, creates the platform, ticks it, signs the player
/// in anonymously (Connect + device id - no Epic account needed) and turns short lobby codes into the
/// host's ProductUserId via EOS Lobbies. Gameplay traffic then goes peer-to-peer through EOS P2P
/// (NAT punch-through with automatic Epic relay fallback), see <see cref="EosP2PTransport"/>.
/// </summary>
public class EosService : MonoBehaviour
{
    public static EosService Instance { get; private set; }

    public PlatformInterface Platform { get; private set; }
    public ProductUserId LocalUserId { get; private set; }
    public bool IsReady => Platform != null;
    public bool IsLoggedIn => LocalUserId != null && LocalUserId.IsValid();
    public string LastError { get; private set; } = string.Empty;

    string _lobbyId;
    ulong _authExpiryNotify;
    string _displayName = "Player";
    static bool s_initialized;

    public static EosService GetOrCreate()
    {
        if (Instance != null) return Instance;
        var go = new GameObject("EosService");
        DontDestroyOnLoad(go);
        return go.AddComponent<EosService>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        EnsureReady();
    }

    /// <summary>Starts the EOS platform if it isn't running yet (retried on every Host / Join).</summary>
    public bool EnsureReady()
    {
        if (Platform != null) return true;
        if (!EosConfig.HasCredentials)
        {
            LastError = "Epic Online Services credentials are missing (see Tools/EosSecrets.cs.example).";
            return false;
        }
        try
        {
            InitPlatform();
            LastError = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            LastError = "Epic Online Services could not start: " + ex.Message;
            Debug.LogWarning("[EOS] " + LastError);
            Platform = null;
            return false;
        }
    }

    void Update()
    {
        Platform?.Tick();
    }

    void OnApplicationQuit() => ShutdownPlatform();

    void OnDestroy()
    {
        if (Instance == this)
        {
            ShutdownPlatform();
            Instance = null;
        }
    }

    // ------------------------------------------------------------------ Platform lifetime

    static readonly System.Collections.Generic.List<string> s_initLog = new();
    static bool s_capturing;

    void InitPlatform()
    {
#if UNITY_EDITOR
        // The editor can't use static P/Invoke for EOS (the DLL could never be unloaded between play
        // sessions), so the generated bindings run in dynamic mode: load the library and hook them.
        EditorLibrary.Load();
#endif
        // Register the log callback first (allowed before EOS_Initialize): after an editor domain
        // reload the old managed callback is gone, so it must be replaced before the SDK logs again.
        s_initLog.Clear();
        s_capturing = true;
        LoggingInterface.SetCallback((ref LogMessage msg) =>
        {
            string line = $"{msg.Category}: {msg.Message}";
            if (s_capturing && msg.Level != LogLevel.Off && msg.Level <= LogLevel.Warning)
            {
                if (s_initLog.Count < 12) s_initLog.Add(line);
                Debug.LogWarning("[EOS SDK] " + line);
            }
            else if (msg.Level != LogLevel.Off && msg.Level <= LogLevel.Error)
                Debug.LogWarning("[EOS SDK] " + line);
        });
        LoggingInterface.SetLogLevel(LogCategory.AllCategories, LogLevel.Warning);

        try { EnsureSdkInitialized(); }
        catch { s_capturing = false; throw; }

        try
        {
            Platform = TryCreateAnywhere();
        }
        finally { s_capturing = false; }

        if (Platform == null)
        {
            // Known SDK behaviour (verified): once EOS_Shutdown has run in a process, EOS_Initialize
            // answers AlreadyConfigured and every EOS_Platform_Create fails until the process restarts.
            // Unloading the DLL doesn't help, so this build never shuts EOS down inside the editor.
            string why = s_initLog.Count > 0 ? string.Join(" | ", s_initLog) : "no details from the SDK";
#if UNITY_EDITOR
            why += ". If this keeps happening, restart the Unity editor (EOS was shut down earlier in this editor session)";
#endif
            throw new Exception("PlatformInterface.Create failed (" + why + ")");
        }
        Debug.Log($"[EOS] Platform ready (instance '{InstanceSlot.Name}').");
    }

    static void EnsureSdkInitialized()
    {
        if (s_initialized) return;
        var init = new InitializeOptions
        {
            ProductName = EosConfig.ProductName,
            ProductVersion = EosConfig.ProductVersion
        };
        Result r = PlatformInterface.Initialize(ref init);
        // AlreadyConfigured: the SDK is still up from an earlier play session in this editor - fine.
        if (r != Result.Success && r != Result.AlreadyConfigured)
            throw new Exception("Initialize returned " + r);
        s_initialized = true;
    }

    /// <summary>Tries the normal cache folder, then fallbacks (a locked / unwritable cache makes Create fail).</summary>
    static PlatformInterface TryCreateAnywhere()
    {
        string slot = "eos_" + InstanceSlot.Name;
        string[] caches =
        {
            Path.Combine(Application.temporaryCachePath, slot),
            Path.Combine(Application.persistentDataPath, slot),
            Path.Combine(Path.GetTempPath(), "LarpSeek", slot + "_" + System.Diagnostics.Process.GetCurrentProcess().Id)
        };
        foreach (string cache in caches)
        {
            try { Directory.CreateDirectory(cache); }
            catch (Exception ex) { Debug.LogWarning($"[EOS] cache folder '{cache}' unusable: {ex.Message}"); continue; }
            var p = TryCreate(cache);
            if (p != null) return p;
            Debug.LogWarning($"[EOS] PlatformInterface.Create failed with cache '{cache}'.");
        }
        return null;
    }

    static PlatformInterface TryCreate(string cache)
    {
        var options = new Options
        {
            ProductId = EosConfig.ProductId,
            SandboxId = EosConfig.SandboxId,
            DeploymentId = EosConfig.DeploymentId,
            ClientCredentials = new ClientCredentials { ClientId = EosConfig.ClientId, ClientSecret = EosConfig.ClientSecret },
            IsServer = false,
            CacheDirectory = cache,
            Flags = PlatformFlags.DisableOverlay | PlatformFlags.DisableSocialOverlay
#if UNITY_EDITOR
                    | PlatformFlags.LoadingInEditor
#endif
        };
        return PlatformInterface.Create(ref options);
    }

    void ShutdownPlatform()
    {
        if (Platform == null) return;
        try
        {
            if (!string.IsNullOrEmpty(_lobbyId) && IsLoggedIn)
            {
                var d = new DestroyLobbyOptions { LocalUserId = LocalUserId, LobbyId = _lobbyId };
                Platform.GetLobbyInterface().DestroyLobby(ref d, null, (ref DestroyLobbyCallbackInfo _) => { });
                Platform.Tick();
            }
            if (_authExpiryNotify != 0) Platform.GetConnectInterface().RemoveNotifyAuthExpiration(_authExpiryNotify);
            Platform.Release();
        }
        catch (Exception ex) { Debug.LogWarning("[EOS] release: " + ex.Message); }
        Platform = null;
        LocalUserId = null;
        _lobbyId = null;

#if !UNITY_EDITOR
        // Builds: the process is ending, shut the SDK down properly.
        try { PlatformInterface.Shutdown(); } catch (Exception) { }
        s_initialized = false;
#endif
        // Editor: keep the SDK initialised and the library loaded for the next play session (only the
        // platform is released). Re-initialising after EOS_Shutdown in the same process is unreliable.
        // Silence it so it never calls back into managed code that a domain reload has unloaded.
#if UNITY_EDITOR
        try { LoggingInterface.SetLogLevel(LogCategory.AllCategories, LogLevel.Off); } catch (Exception) { }
#endif
    }

    // ------------------------------------------------------------------ Login

    /// <summary>Anonymous device-id login (creates the device id / EOS user the first time).</summary>
    public async Task<bool> EnsureLoggedInAsync(string displayName)
    {
        if (!EnsureReady()) { if (string.IsNullOrEmpty(LastError)) LastError = "EOS is not available."; return false; }
        _displayName = SanitizeName(displayName);
        if (IsLoggedIn) return true;

        var connect = Platform.GetConnectInterface();

        var devTcs = NewTcs<Result>();
        var devOpts = new CreateDeviceIdOptions { DeviceModel = SanitizeName(SystemInfo.deviceModel) };
        connect.CreateDeviceId(ref devOpts, null, (ref CreateDeviceIdCallbackInfo info) => devTcs.TrySetResult(info.ResultCode));
        Result dev = await WithTimeout(devTcs.Task, 20f, Result.TimedOut);
        if (dev != Result.Success && dev != Result.DuplicateNotAllowed)
        {
            LastError = $"EOS device id failed ({dev}).";
            return false;
        }

        var (res, user, cont) = await ConnectLoginAsync();
        if (res == Result.InvalidUser && cont != null)
        {
            var createTcs = NewTcs<(Result, ProductUserId)>();
            var cu = new CreateUserOptions { ContinuanceToken = cont };
            connect.CreateUser(ref cu, null, (ref CreateUserCallbackInfo info) => createTcs.TrySetResult((info.ResultCode, info.LocalUserId)));
            (res, user) = await WithTimeout(createTcs.Task, 20f, (Result.TimedOut, null));
        }
        if (res != Result.Success || user == null || !user.IsValid())
        {
            LastError = $"EOS login failed ({res}). Check the client policy allows Connect/Lobbies/P2P.";
            return false;
        }

        LocalUserId = user;
        Debug.Log($"[EOS] Logged in as {user}");

        if (_authExpiryNotify == 0)
        {
            var ex = new AddNotifyAuthExpirationOptions();
            _authExpiryNotify = connect.AddNotifyAuthExpiration(ref ex, null, (ref AuthExpirationCallbackInfo info) => { _ = RefreshLoginAsync(); });
        }
        return true;
    }

    async Task<(Result, ProductUserId, ContinuanceToken)> ConnectLoginAsync()
    {
        var tcs = NewTcs<(Result, ProductUserId, ContinuanceToken)>();
        var opts = new LoginOptions
        {
            Credentials = new Credentials { Type = ExternalCredentialType.DeviceidAccessToken, Token = null },
            UserLoginInfo = new UserLoginInfo { DisplayName = _displayName }
        };
        Platform.GetConnectInterface().Login(ref opts, null,
            (ref LoginCallbackInfo info) => tcs.TrySetResult((info.ResultCode, info.LocalUserId, info.ContinuanceToken)));
        return await WithTimeout(tcs.Task, 20f, (Result.TimedOut, null, null));
    }

    async Task RefreshLoginAsync()
    {
        if (Platform == null) return;
        var (res, user, _) = await ConnectLoginAsync();
        if (res == Result.Success && user != null) LocalUserId = user;
        else Debug.LogWarning($"[EOS] Token refresh failed: {res}");
    }

    /// <summary>
    /// Same PC testing: every instance signs in with this machine's device id, i.e. the same user.
    /// A client that would connect to itself drops its device id and signs in as a fresh user.
    /// </summary>
    public async Task<bool> RerollIdentityAsync()
    {
        if (!IsReady) return false;
        var tcs = NewTcs<Result>();
        var del = new DeleteDeviceIdOptions();
        Platform.GetConnectInterface().DeleteDeviceId(ref del, null, (ref DeleteDeviceIdCallbackInfo info) => tcs.TrySetResult(info.ResultCode));
        await WithTimeout(tcs.Task, 15f, Result.TimedOut);
        LocalUserId = null;
        return await EnsureLoggedInAsync(_displayName);
    }

    // ------------------------------------------------------------------ Lobbies (code -> host)

    const string CodeKey = "CODE";
    const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    public const int CodeLength = 5;

    public static bool LooksLikeEosCode(string code) => !string.IsNullOrEmpty(code) && code.Trim().Length == CodeLength;

    /// <summary>Creates a public lobby that carries the join code. Returns the code, or null on failure.</summary>
    public async Task<string> CreateLobbyAsync(int maxPlayers)
    {
        if (!IsLoggedIn) return null;
        var lobby = Platform.GetLobbyInterface();
        await DestroyLobbyAsync();

        var tcs = NewTcs<(Result, string)>();
        var opts = new CreateLobbyOptions
        {
            LocalUserId = LocalUserId,
            MaxLobbyMembers = (uint)Mathf.Clamp(maxPlayers, 2, 16),
            PermissionLevel = LobbyPermissionLevel.Publicadvertised,
            PresenceEnabled = false,
            AllowInvites = false,
            BucketId = EosConfig.LobbyBucket,
            DisableHostMigration = true,
            EnableRTCRoom = false
        };
        lobby.CreateLobby(ref opts, null, (ref CreateLobbyCallbackInfo info) => tcs.TrySetResult((info.ResultCode, info.LobbyId)));
        var (res, lobbyId) = await WithTimeout(tcs.Task, 20f, (Result.TimedOut, null));
        if (res != Result.Success || string.IsNullOrEmpty(lobbyId))
        {
            LastError = $"EOS lobby create failed ({res}).";
            return null;
        }
        _lobbyId = lobbyId;

        string code = NewCode();
        var modOpts = new UpdateLobbyModificationOptions { LocalUserId = LocalUserId, LobbyId = lobbyId };
        if (lobby.UpdateLobbyModification(ref modOpts, out LobbyModification mod) != Result.Success || mod == null)
        {
            LastError = "EOS lobby modification failed.";
            return null;
        }
        var add = new LobbyModificationAddAttributeOptions
        {
            Attribute = new AttributeData { Key = CodeKey, Value = code },
            Visibility = LobbyAttributeVisibility.Public
        };
        mod.AddAttribute(ref add);
        var upTcs = NewTcs<Result>();
        var up = new UpdateLobbyOptions { LobbyModificationHandle = mod };
        lobby.UpdateLobby(ref up, null, (ref UpdateLobbyCallbackInfo info) => upTcs.TrySetResult(info.ResultCode));
        Result upRes = await WithTimeout(upTcs.Task, 20f, Result.TimedOut);
        mod.Release();
        if (upRes != Result.Success)
        {
            LastError = $"EOS lobby code publish failed ({upRes}).";
            await DestroyLobbyAsync();
            return null;
        }
        return code;
    }

    /// <summary>
    /// Finds the lobby with this code and returns its owner (the host). Null if not found.
    /// A brand-new lobby takes ~1-2 s to become searchable, so a miss is retried a few times.
    /// </summary>
    public async Task<ProductUserId> FindHostByCodeAsync(string code, Func<bool> cancelled = null)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            var owner = await FindHostOnceAsync(code);
            if (owner != null || !IsLoggedIn || LastError != "No lobby with that code.") return owner;
            for (int i = 0; i < 15; i++)
            {
                if (cancelled != null && cancelled()) return null;
                await Task.Delay(100);
            }
        }
        LastError = "No lobby with that code (check the code, or the host may have closed it).";
        return null;
    }

    async Task<ProductUserId> FindHostOnceAsync(string code)
    {
        if (!IsLoggedIn) return null;
        var lobby = Platform.GetLobbyInterface();
        var so = new CreateLobbySearchOptions { MaxResults = 4 };
        if (lobby.CreateLobbySearch(ref so, out LobbySearch search) != Result.Success || search == null)
        {
            LastError = "EOS lobby search could not be created.";
            return null;
        }
        try
        {
            var p = new LobbySearchSetParameterOptions
            {
                Parameter = new AttributeData { Key = CodeKey, Value = code.Trim().ToUpperInvariant() },
                ComparisonOp = ComparisonOp.Equal
            };
            search.SetParameter(ref p);

            var tcs = NewTcs<Result>();
            var find = new LobbySearchFindOptions { LocalUserId = LocalUserId };
            search.Find(ref find, null, (ref LobbySearchFindCallbackInfo info) => tcs.TrySetResult(info.ResultCode));
            Result res = await WithTimeout(tcs.Task, 20f, Result.TimedOut);
            if (res != Result.Success)
            {
                LastError = res == Result.NotFound ? "No lobby with that code." : $"EOS lobby search failed ({res}).";
                return null;
            }
            var cnt = new LobbySearchGetSearchResultCountOptions();
            if (search.GetSearchResultCount(ref cnt) == 0) { LastError = "No lobby with that code."; return null; }

            var idx = new LobbySearchCopySearchResultByIndexOptions { LobbyIndex = 0 };
            if (search.CopySearchResultByIndex(ref idx, out LobbyDetails details) != Result.Success || details == null)
            {
                LastError = "EOS lobby details unavailable.";
                return null;
            }
            var ownerOpts = new LobbyDetailsGetLobbyOwnerOptions();
            ProductUserId owner = details.GetLobbyOwner(ref ownerOpts);
            details.Release();
            if (owner == null || !owner.IsValid()) { LastError = "Lobby host is offline."; return null; }
            return owner;
        }
        finally
        {
            search.Release();
        }
    }

    public async Task DestroyLobbyAsync()
    {
        if (string.IsNullOrEmpty(_lobbyId) || !IsLoggedIn || Platform == null) { _lobbyId = null; return; }
        string id = _lobbyId;
        _lobbyId = null;
        var tcs = NewTcs<Result>();
        var d = new DestroyLobbyOptions { LocalUserId = LocalUserId, LobbyId = id };
        Platform.GetLobbyInterface().DestroyLobby(ref d, null, (ref DestroyLobbyCallbackInfo info) => tcs.TrySetResult(info.ResultCode));
        await WithTimeout(tcs.Task, 5f, Result.TimedOut);
    }

    // ------------------------------------------------------------------ Helpers

    static string NewCode()
    {
        var sb = new StringBuilder(CodeLength);
        var rng = new System.Random(Guid.NewGuid().GetHashCode());
        for (int i = 0; i < CodeLength; i++) sb.Append(CodeAlphabet[rng.Next(CodeAlphabet.Length)]);
        return sb.ToString();
    }

    static string SanitizeName(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "Player";
        s = s.Trim();
        return s.Length > 30 ? s.Substring(0, 30) : s;
    }

    static TaskCompletionSource<T> NewTcs<T>() => new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

    static async Task<T> WithTimeout<T>(Task<T> task, float seconds, T onTimeout)
    {
        var done = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(seconds)));
        return done == task ? task.Result : onTimeout;
    }

    // ------------------------------------------------------------------ Per-instance identity slot

    /// <summary>
    /// Stable name for this running copy of the game ("editor", "vp_xxx", "slot0".."slot7"), so several
    /// copies on one PC keep separate EOS caches.
    /// </summary>
    static class InstanceSlot
    {
        static string s_name;
        static FileStream s_lock;

        public static string Name
        {
            get
            {
                if (s_name != null) return s_name;
                string dataPath = Application.dataPath.Replace('\\', '/');
                int vp = dataPath.IndexOf("/Library/VP/", StringComparison.OrdinalIgnoreCase);
                if (vp >= 0)
                {
                    string rest = dataPath.Substring(vp + "/Library/VP/".Length);
                    int slash = rest.IndexOf('/');
                    return s_name = "vp_" + (slash > 0 ? rest.Substring(0, slash) : rest);
                }
#if UNITY_EDITOR
                return s_name = "editor";
#else
                for (int i = 0; i < 8; i++)
                {
                    try
                    {
                        string p = Path.Combine(Application.temporaryCachePath, $"eos_slot{i}.lock");
                        s_lock = new FileStream(p, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                        return s_name = "slot" + i;
                    }
                    catch (IOException) { }
                }
                return s_name = "pid" + System.Diagnostics.Process.GetCurrentProcess().Id;
#endif
            }
        }
    }

#if UNITY_EDITOR
    // ------------------------------------------------------------------ Editor: dynamic library loading

    static class EditorLibrary
    {
        static IntPtr s_handle;

#if UNITY_EDITOR_WIN
        const string FileName = "x64/EOSSDK-Win64-Shipping.dll";
        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string path);
        [DllImport("kernel32", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr h, string name);
        static IntPtr Open(string p) => LoadLibrary(p);
        static IntPtr Sym(IntPtr h, string n) => GetProcAddress(h, n);
#else
        const string FileName = "Linux/libEOSSDK-Linux-Shipping.so";
        [DllImport("libdl.so.2")] static extern IntPtr dlopen(string path, int flags);
        [DllImport("libdl.so.2")] static extern IntPtr dlsym(IntPtr h, string name);
        static IntPtr Open(string p) => dlopen(p, 2);
        static IntPtr Sym(IntPtr h, string n) => dlsym(h, n);
#endif

        public static void Load()
        {
            if (s_handle != IntPtr.Zero) return;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "Plugins/EOS", FileName));
            s_handle = Open(path);
            if (s_handle == IntPtr.Zero) throw new Exception("Could not load " + path);
            Bindings.Hook(s_handle, (IntPtr h, string n) => Sym(h, n));
        }
    }
#endif
}
