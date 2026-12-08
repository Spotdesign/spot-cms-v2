// appAdmin.cs — Spot CMS v2 boot orchestrator and content API. Drop it on the SAME GameObject as
// your AppController. It seeds the local copy, syncs content + media from the source in config.json,
// loads, and raises Ready. The app only ever reads the local copy.
//
//   appAdmin.instance.OnReady += StartExperience;      // safe to subscribe before OR after Ready
//   await appAdmin.instance.Ready;                      // or await it
//   appAdmin.instance.getText("Attract-Title");
//   appAdmin.instance.GetTexture(appAdmin.instance.GetField("Attract-Background").Item("night").Value);
//   appAdmin.instance.GetField("Attract-Objects").Item(1).Field("title").Item().Value;

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;

namespace SpotCMS
{
    public struct LanguageInfo
    {
        public string code;
        public string name;
        public bool rtl;
    }

    [DefaultExecutionOrder(-100)] // instance exists before other scripts' Awake/OnEnable
    public partial class appAdmin : MonoBehaviour
    {
        public static appAdmin instance { get; private set; }

        [Tooltip("Sync and load on Start. Untick to call Boot() yourself.")]
        public bool autoBoot = true;

        [Tooltip("Optional. Overrides the content's default language on start (e.g. en / cy / ar).")]
        public string startLanguageOverride = "";

        [Tooltip("Show [Page-Field] in place of missing text (handy while authoring).")]
        public bool showKeysWhenMissing = false;

        [Tooltip("Raised when content and media are loaded (Ready or OfflineReady).")]
        public UnityEvent onReadyEvent = new UnityEvent();

        public string CurrentLang { get; private set; } = "";
        public string DefaultLang => Content.DefaultLang;
        public List<LanguageInfo> Languages { get; private set; } = new List<LanguageInfo>();
        public Settings Settings { get; private set; }
        public BootConfig Config { get; private set; }
        public ContentDoc Content { get; private set; }

        // ------------------------------------------------------------------ boot state

        public BootState State { get; private set; } = BootState.Idle;
        public bool IsReady { get; private set; }
        public string Error { get; private set; } = "";
        public SyncProgress CurrentProgress { get; private set; }
        public event Action<BootState> StateChanged;
        public event Action<SyncProgress> Progress;

        private TaskCompletionSource<bool> _task = new TaskCompletionSource<bool>();
        /// <summary>Completes on Ready/OfflineReady, faults on Failed.</summary>
        public Task Ready => _task.Task;

        private Action _onReady;
        /// <summary>Late-safe: subscribing after Ready runs the handler immediately.</summary>
        public event Action OnReady
        {
            add { _onReady += value; if (IsReady) Safely(value); }
            remove { _onReady -= value; }
        }

        private Action<string> _onFailed;
        /// <summary>Late-safe, like OnReady.</summary>
        public event Action<string> OnFailed
        {
            add { _onFailed += value; if (State == BootState.Failed) Safely(() => value(Error)); }
            remove { _onFailed -= value; }
        }

        /// <summary>Raised after the language changes (and during a load, before Ready).</summary>
        public event Action LanguageChanged;

        private ContentStore _store;
        private Dictionary<string, AssetRecord> _assets = new Dictionary<string, AssetRecord>();
        private readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>();
        private bool _booting;

        public readonly Dictionary<string, textNode> allText = new Dictionary<string, textNode>();
        private readonly List<textNode> _nodes = new List<textNode>();

        void Awake()
        {
            // Shares a GameObject with AppController, so only remove the duplicate COMPONENT.
            if (instance != null && instance != this) { Destroy(this); return; }
            instance = this;

            Config = ContentBootstrap.LoadConfig();
            _store = new ContentStore(ContentBootstrap.LiveDir);
            // Load what's already local straight away, so text and settings work before the sync.
            try { _store.Seed(ContentBootstrap.BuildDir); Load(); }
            catch (Exception e) { Debug.LogException(e); }
            if (Content == null) { Content = ContentDoc.Empty(); Settings = new Settings(null); }
        }

        void Start()
        {
            if (autoBoot) Boot();
        }

        void OnDestroy()
        {
            if (instance != this) return;
            instance = null;
            _task.TrySetCanceled();
            ClearTextures();
        }

        /// <summary>Sync and (re)load. Ignored while a boot is already running.</summary>
        public void Boot()
        {
            if (_booting) return;
            _booting = true;
            IsReady = false;
            Error = "";
            CurrentProgress = default;
            if (_task.Task.IsCompleted) _task = new TaskCompletionSource<bool>();
            StartCoroutine(BootRoutine());
        }

        private IEnumerator BootRoutine()
        {
            SetState(BootState.Seeding);
            try { _store.Seed(ContentBootstrap.BuildDir); }
            catch (Exception e) { Debug.LogException(e); }

            Config = ContentBootstrap.LoadConfig();

            // Content left by hand in import/ beside the app (see ContentDrop). Not where Spot Admin keeps the
            // content ("../content"): there it takes the file itself, from the import folder next to that.
            string drop = null;
            if (Config.contentUrl != "../content")
            {
                if (!Application.isEditor) ContentDrop.Prepare(ContentBootstrap.ConfigDir);
                drop = ContentDrop.Find(ContentBootstrap.ConfigDir);
            }
            if (drop != null)
            {
                var handle = Config.handle;
                var taking = Task.Run(() => ContentDrop.Take(_store, drop, handle, DateTime.Now));
                while (!taking.IsCompleted) yield return null;
                if (taking.IsFaulted)
                {
                    var why = taking.Exception.GetBaseException().Message;
                    ContentDrop.Problem(drop, why);
                    Debug.LogWarning("[CMS] " + Path.GetFileName(drop) + " wasn't used: " + why);
                }
                else Debug.Log("[CMS] Took in " + Path.GetFileName(drop));
            }

            var sync = new BootSync(_store, Config, SetState,
                p => { CurrentProgress = p; Safely(() => Progress?.Invoke(p)); });
            yield return sync.Run();
            if (sync.Error != null) Debug.LogWarning("[CMS] Sync failed, using the local copy. " + sync.Error);

            SetState(BootState.Loading);
            string failure = null;
            try
            {
                if (_store.IsComplete()) Load();
                else failure = "No complete content on this machine. Connect to the source or install the content pack." +
                               (sync.Error != null ? " (" + sync.Error + ")" : "");
            }
            catch (Exception e) { failure = e.Message; }

            _booting = false;
            if (failure != null)
            {
                Error = failure;
                Debug.LogError("[CMS] " + failure);
                SetState(BootState.Failed);
                _task.TrySetException(new InvalidOperationException(failure));
                Raise(_onFailed, h => ((Action<string>)h)(failure));
                yield break;
            }

            IsReady = true;
            SetState(sync.Synced ? BootState.Ready : BootState.OfflineReady);
            _task.TrySetResult(true);
            Safely(onReadyEvent.Invoke);
            Raise(_onReady, h => ((Action)h)());
        }

        private void SetState(BootState state)
        {
            State = state;
            Safely(() => StateChanged?.Invoke(state));
        }

        // One subscriber throwing must not stop the boot or the other subscribers.
        private static void Safely(Action action)
        {
            try { action(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        private static void Raise(Delegate handlers, Action<Delegate> call)
        {
            if (handlers == null) return;
            foreach (var h in handlers.GetInvocationList()) Safely(() => call(h));
        }

        // ------------------------------------------------------------------ content

        private void Load()
        {
            var build = ContentDoc.Parse(ContentStore.Read(Path.Combine(ContentBootstrap.BuildDir, "data.json")));
            Content = ContentDoc.Overlay(build, _store.LoadContent()) ?? ContentDoc.Empty();
            _assets = _store.LoadAssets() ?? new Dictionary<string, AssetRecord>();
            Settings = new Settings(Content.Settings);
            ClearTextures();

            Languages = new List<LanguageInfo>();
            if (JsonUtil.Array(Content.Raw, "languages") is List<object> list)
                foreach (var item in list)
                    if (item is Dictionary<string, object> d && JsonUtil.Str(d, "code").Length > 0)
                        Languages.Add(new LanguageInfo
                        {
                            code = JsonUtil.Str(d, "code"), name = JsonUtil.Str(d, "name"),
                            rtl = d.TryGetValue("rtl", out var r) && r is bool b && b,
                        });
            if (Languages.Count == 0) Languages.Add(new LanguageInfo { code = DefaultLang, name = DefaultLang });

            if (string.IsNullOrEmpty(CurrentLang))
                CurrentLang = string.IsNullOrEmpty(startLanguageOverride) ? DefaultLang : startLanguageOverride;
            SetLang(CurrentLang);
        }

        public void Register(textNode node)
        {
            if (node == null) return;
            // Copies mirror a master, and collection entries repeat: neither has a key of its own.
            if (!node.IsCopy && entryScope.Of(node.transform) == null) allText[node.Key] = node;
            if (!_nodes.Contains(node)) _nodes.Add(node); // still tracked so it refreshes on language change
        }

        public void Unregister(textNode node)
        {
            if (node == null) return;
            _nodes.Remove(node);
            if (allText.TryGetValue(node.Key, out var existing) && existing == node)
                allText.Remove(node.Key);
        }

        /// <summary>Field by "Page-Field" key. Never null.</summary>
        public ContentField GetField(string key) => Content.Field(key);

        /// <summary>Resolve "Page-Field" to a string for the current language; item 0 is the default.</summary>
        public string getText(string key, int index = 0) => OrKey(key, Content.Field(key).Item(index).Value);

        public string getText(string key, string itemName) => OrKey(key, Content.Field(key).Item(itemName).Value);

        private string OrKey(string key, string value) =>
            value.Length == 0 && showKeysWhenMissing ? "[" + key + "]" : value;

        public bool IsCurrentRtl()
        {
            foreach (var l in Languages) if (l.code == CurrentLang) return l.rtl;
            return false;
        }

        /// <summary>Switch language and refresh every registered textNode.</summary>
        public void SetLang(string lang)
        {
            CurrentLang = lang;
            Content.Lang = lang;
            for (int i = 0; i < _nodes.Count; i++)
                if (_nodes[i] != null) _nodes[i].Refresh();
            Raise(LanguageChanged, h => ((Action)h)());
        }

        /// <summary>Advance to the next language in schema order (handy for a single toggle button).</summary>
        public void CycleLanguage()
        {
            if (Languages.Count == 0) return;
            int idx = Languages.FindIndex(l => l.code == CurrentLang);
            idx = (idx + 1) % Languages.Count;
            SetLang(Languages[idx].code);
        }

        // ------------------------------------------------------------------ media

        /// <summary>Registry record, or null if the id is unknown.</summary>
        public AssetRecord GetAsset(string id) => id != null && _assets.TryGetValue(id, out var a) ? a : null;

        /// <summary>Local path of an asset's file ("" if unknown). Use it for VideoPlayer.url.</summary>
        public string GetFilePath(string id)
        {
            var asset = GetAsset(id);
            return asset != null ? _store.FilePath(asset) : "";
        }

        /// <summary>Image asset as a texture, cached until the next load. Null if unavailable.</summary>
        public Texture2D GetTexture(string id)
        {
            if (id != null && _textures.TryGetValue(id, out var cached)) return cached;
            var asset = GetAsset(id);
            if (asset == null || asset.Kind != "image" || !_store.Has(asset))
            {
                Debug.LogWarning("[CMS] No image for asset '" + id + "'.");
                return null;
            }
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = asset.FileName, wrapMode = TextureWrapMode.Clamp };
            if (!texture.LoadImage(File.ReadAllBytes(_store.FilePath(asset))))
            {
                Destroy(texture);
                Debug.LogWarning("[CMS] Couldn't decode " + asset.FileName + " (PNG and JPG only).");
                return null;
            }
            return _textures[id] = texture;
        }

        private void ClearTextures()
        {
            foreach (var t in _textures.Values) if (t != null) Destroy(t);
            _textures.Clear();
        }
    }
}
