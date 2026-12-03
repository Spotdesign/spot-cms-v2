// contentNode.cs — shared half of mediaNode / videoNode: binds a GameObject to an image or video
// field by its hierarchy key (same rule as textNode), picks an item, and applies it once content is
// Ready, again after a reload, and when the language changes.

using TMPro;
using UnityEngine;

namespace SpotCMS
{
    public abstract class contentNode : MonoBehaviour, IHasStableId
    {
        [SerializeField, HideInInspector] private StableId stable = new StableId();
        public StableId Stable => stable ?? (stable = new StableId());

        [Tooltip("What scripts and data.json call this. Set on the first Export Content, then it stays put when the object is renamed.")]
        public string handle = "";

        [Tooltip("What editors see. Leave blank to follow the object's name.")]
        public string label = "";

        public string Handle { get => handle; set => handle = value; }
        public string Label => label;

        [Tooltip("Which item to show, by name. Leave blank to use the index.")]
        public string itemName = "";

        [Tooltip("Which item to show, by position (0 = default).")]
        public int itemIndex;

        [Tooltip("Optional: text object that receives the asset's caption. Don't give it a textNode.")]
        public TMP_Text caption;

        private string _key;
        public string Key => string.IsNullOrEmpty(_key) ? _key = page.BuildKey(this) : _key;

        /// <summary>The data.json field type this node binds to.</summary>
        public abstract string FieldType { get; }

        private appAdmin _admin;

        protected virtual void Start()
        {
            _admin = appAdmin.instance;
            if (_admin == null) { Debug.LogWarning("[CMS] No appAdmin in scene for " + Key, this); return; }
            _admin.LanguageChanged += Refresh;
            _admin.OnReady += Refresh; // late-safe: applies now if content is already loaded
        }

        protected virtual void OnDestroy()
        {
            if (ReferenceEquals(_admin, null)) return;
            _admin.LanguageChanged -= Refresh;
            _admin.OnReady -= Refresh;
        }

        public void Show(int index) { itemName = ""; itemIndex = index; Refresh(); }
        public void Show(string name) { itemName = name; Refresh(); }

        /// <summary>Re-apply the selected item. Does nothing until content is Ready.</summary>
        public void Refresh()
        {
            var admin = appAdmin.instance;
            if (admin == null || !admin.IsReady) return;
            var entry = entryScope.Of(transform); // inside a collection, read from that entry
            var field = entry != null ? entry.Field(this) : admin.GetField(Key);
            var item = string.IsNullOrEmpty(itemName) ? field.Item(itemIndex) : field.Item(itemName);
            var asset = admin.GetAsset(item.Value);
            if (asset != null && asset.Kind != FieldType) asset = null;
            Apply(admin, asset);
            if (caption != null)
            {
                caption.isRightToLeftText = admin.IsCurrentRtl();
                caption.text = asset != null ? asset.Caption(admin.CurrentLang, admin.DefaultLang) : "";
            }
        }

        /// <summary>Show the asset; null means the item is empty, so put the scene's own content back.</summary>
        protected abstract void Apply(appAdmin admin, AssetRecord asset);
    }
}
