// collectionNode.cs — a CMS list of child pages. Put it on a container whose first child (or
// "Template") is laid out with textNode / mediaNode / videoNode. Unity defines that one child's
// shape; the CMS decides how many entries there are, their order and their content.
//
//   Attract                 <- page
//     Objects               <- collectionNode          ->  "Attract-Objects"
//       Card                <- the template
//         title             <- textNode                ->  entry field "title"
//         Picture           <- mediaNode               ->  entry field "Picture"
//
// List: one copy of the template per entry. Single: the template shows one entry; use Show().

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace SpotCMS
{
    [DefaultExecutionOrder(-50)] // sets up the template before the nodes inside it start
    [DisallowMultipleComponent]
    public class collectionNode : MonoBehaviour, IHasStableId
    {
        [SerializeField, HideInInspector] private StableId stable = new StableId();
        public StableId Stable => stable ?? (stable = new StableId());

        [Tooltip("What scripts and data.json call this. Set on the first Export Content, then it stays put when the object is renamed.")]
        public string handle = "";

        [Tooltip("What editors see. Leave blank to follow the object's name.")]
        public string label = "";

        public string Handle { get => handle; set => handle = value; }
        public string Label => label;

        public enum Layout { List, Single }

        [Tooltip("List: a copy of the template per entry. Single: the template shows one entry at a time.")]
        public Layout layout = Layout.List;

        [Tooltip("The child that lays out one entry. Leave empty to use the first child.")]
        public GameObject template;

        [Tooltip("Single layout: which entry, by handle. Leave blank to use the index.")]
        public string entryName = "";

        [Tooltip("Single layout: which entry, by position (0 = default).")]
        public int entryIndex;

        [Tooltip("Raised after the entries have been (re)built.")]
        public UnityEvent onBuilt = new UnityEvent();

        private readonly List<GameObject> _copies = new List<GameObject>();
        private entryScope _single;
        private appAdmin _admin;
        private string _key;

        public string Key => string.IsNullOrEmpty(_key) ? _key = page.BuildKey(this) : _key;

        public GameObject Template =>
            template != null ? template : transform.childCount > 0 ? transform.GetChild(0).gameObject : null;

        /// <summary>The collection's data. A collection inside an entry reads from that entry.</summary>
        public ContentField Field
        {
            get
            {
                var outer = entryScope.Of(transform);
                return outer != null ? outer.Field(this) : appAdmin.instance.GetField(Key);
            }
        }

        public int Count => appAdmin.instance != null ? Field.Count : 0;

        /// <summary>List layout: the copies on screen, in order.</summary>
        public IReadOnlyList<GameObject> Entries => _copies;

        /// <summary>Collections switched on right now, for counting views of entries.</summary>
        internal static readonly HashSet<collectionNode> Live = new HashSet<collectionNode>();

        void OnEnable() => Live.Add(this);
        void OnDisable() => Live.Remove(this);

        /// <summary>Single layout: the named entry on screen now.</summary>
        internal bool TryCurrent(out ContentItem entry)
        {
            entry = default;
            var admin = appAdmin.instance;
            if (layout != Layout.Single || admin == null || !admin.IsReady || _single == null || !template.activeInHierarchy) return false;
            entry = Field.Item(_single.Index);
            return entry.Exists && entry.Name.Length > 0;
        }

        void Awake()
        {
            template = Template;
            if (template == null) { Debug.LogWarning("[CMS] collectionNode has no template child: " + Key, this); return; }
            if (layout == Layout.List) template.SetActive(false);
            else _single = entryScope.Add(template, this, entryIndex);
        }

        void Start()
        {
            _admin = appAdmin.instance;
            if (_admin == null) { Debug.LogWarning("[CMS] No appAdmin in scene for " + Key, this); return; }
            _admin.OnReady += Rebuild; // late-safe
        }

        void OnDestroy()
        {
            if (!ReferenceEquals(_admin, null)) _admin.OnReady -= Rebuild;
        }

        /// <summary>List layout: the copy showing the entry with this name, or null.</summary>
        public GameObject Entry(string name)
        {
            foreach (var copy in _copies)
                if (copy != null && entryScope.Of(copy.transform).EntryName == name) return copy;
            return null;
        }

        /// <summary>Single layout: show another entry.</summary>
        public void Show(int index) { entryName = ""; entryIndex = index; Rebuild(); }
        public void Show(string name) { entryName = name; Rebuild(); }

        public void Rebuild()
        {
            var admin = appAdmin.instance;
            if (admin == null || !admin.IsReady || template == null) return;
            var field = Field;

            if (layout == Layout.Single)
            {
                var index = entryIndex;
                if (!string.IsNullOrEmpty(entryName))
                {
                    index = -1;
                    for (var i = 0; i < field.Count; i++) if (field.Item(i).Name == entryName) { index = i; break; }
                }
                _single.Index = index;
                template.SetActive(field.Item(index).Exists);
                foreach (var node in template.GetComponentsInChildren<textNode>(true)) node.Refresh();
                foreach (var node in template.GetComponentsInChildren<contentNode>(true)) node.Refresh();
                foreach (var node in template.GetComponentsInChildren<collectionNode>(true)) node.Rebuild();
            }
            else
            {
                foreach (var copy in _copies)
                    if (copy != null) { copy.SetActive(false); Destroy(copy); }
                _copies.Clear();
                for (var i = 0; i < field.Count; i++)
                {
                    var copy = Instantiate(template, template.transform.parent, false); // still inactive
                    copy.name = template.name;
                    entryScope.Add(copy, this, i);
                    copy.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1 + i);
                    copy.SetActive(true);
                    _copies.Add(copy);
                }
            }
            onBuilt.Invoke();
        }
    }
}
