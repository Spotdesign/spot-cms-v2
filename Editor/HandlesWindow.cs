// HandlesWindow.cs — Tools > CMS > Page Handles: what scripts call each page and field in the open
// scene(s), with the line of code ready to copy. Under a field are the handles editors have given its
// entries in the CMS, read from the published content.
#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace SpotCMS
{
    public class HandlesWindow : EditorWindow
    {
        public sealed class Field { public string Name, Key, Type, Code; public Component Node; }

        public sealed class Row
        {
            public string Handle;           // "Global" for fields under no page
            public page Page;               // null for Global
            public bool Exported = true;    // false: the handle is still only the object's name
            public List<Field> Fields = new List<Field>();
        }

        private List<Row> _rows = new List<Row>();
        private readonly HashSet<string> _open = new HashSet<string>();
        private string _search = "";
        private Vector2 _scroll;
        private Dictionary<string, List<string>> _entries = new Dictionary<string, List<string>>(); // by key
        private string _entriesNote = "";
        private UnityWebRequest _fetching;

        [MenuItem("Tools/CMS/Page Handles", false, 4)]
        public static void Open()
        {
            var w = GetWindow<HandlesWindow>("CMS Handles");
            w.minSize = new Vector2(430, 300);
            w.Refresh();
            w.Fetch();
        }

        private void OnFocus() { Refresh(); Fetch(); } // someone may have published since
        private void OnDisable() { _fetching?.Abort(); _fetching = null; }

        // The same published data.json the app syncs from.
        private void Fetch()
        {
            if (_fetching != null) return;
            var config = BootConfig.Parse(ContentStore.Read(ContentBootstrap.ConfigPath), ContentBootstrap.ConfigDir);
            if (config.contentUrl.Length == 0 || config.handle.Length == 0) { _entriesNote = "No content address yet: run Tools > CMS > Export Content."; return; }
            var request = _fetching = UnityWebRequest.Get(config.ContentFileUrl("data.json"));
            request.timeout = config.timeout;
            request.SendWebRequest().completed += _ =>
            {
                if (_fetching != request) return;
                _fetching = null;
                var ok = request.result == UnityWebRequest.Result.Success && ContentDoc.Parse(request.downloadHandler.text) != null;
                if (ok) _entries = Entries(request.downloadHandler.text);
                _entriesNote = ok ? "" : "Couldn't read the published content, so entry handles may be missing.";
                request.Dispose();
                Repaint();
            };
        }

        /// <summary>The handles of each field's entries, by "page-field".</summary>
        // ponytail: top-level fields only; collections inside an entry aren't listed.
        public static Dictionary<string, List<string>> Entries(string dataJson)
        {
            var found = new Dictionary<string, List<string>>();
            foreach (var p in JsonUtil.Child(ContentDoc.Parse(dataJson)?.Raw, "pages") ?? new Dictionary<string, object>())
                foreach (var f in JsonUtil.Child(p.Value as Dictionary<string, object>, "fields") ?? new Dictionary<string, object>())
                {
                    var names = (JsonUtil.Array(f.Value as Dictionary<string, object>, "items") ?? new List<object>())
                        .Select(i => JsonUtil.Str(i as Dictionary<string, object>, "name")).Where(n => n.Length > 0).ToList();
                    if (names.Count > 0) found[p.Key + "-" + f.Key] = names;
                }
            return found;
        }

        /// <summary>Code for one named entry of a field.</summary>
        public static string EntrySnippet(string type, string key, string entry)
        {
            const string admin = "appAdmin.instance.";
            if (type == "text") return admin + "getText(\"" + key + "\", \"" + entry + "\")";
            var item = admin + "GetField(\"" + key + "\").Item(\"" + entry + "\")";
            if (type == "image") return admin + "GetTexture(" + item + ".Value)";
            if (type == "video") return admin + "GetFilePath(" + item + ".Value)";
            return item;
        }
        private void OnHierarchyChange() => Refresh();
        private void Refresh() { _rows = Rows(); Repaint(); }

        public static List<Row> Rows()
        {
            var rows = BuildScenes.Open().SelectMany(s => s.GetRootGameObjects())
                .SelectMany(r => r.GetComponentsInChildren<page>(true))
                .Where(p => !InTemplate(p.transform))
                .Select(p => new Row { Handle = p.Category, Page = p, Exported = p.handle.Length > 0 }).ToList();
            foreach (var (node, type) in TextNodeExporter.FindSceneNodes())
            {
                if (!page.Resolve(node, out var category, out var field)) continue;
                var owner = node.GetComponentInParent<page>(true);
                var row = rows.FirstOrDefault(r => r.Page == owner);
                if (row == null) rows.Add(row = new Row { Handle = category });
                if (row.Fields.Any(f => f.Name == field)) continue;
                var key = category + "-" + field;
                row.Fields.Add(new Field { Name = field, Key = key, Type = type, Code = Snippet(type, key), Node = node });
                if (((IHasStableId)node).Handle.Length == 0) row.Exported = false;
            }
            return rows;
        }

        // A collection's template is the shape of its entries, not a page or field of the scene.
        private static bool InTemplate(Transform t)
        {
            for (var at = t; at.parent != null; at = at.parent)
            {
                var collection = at.parent.GetComponent<collectionNode>();
                if (collection != null && collection.Template == at.gameObject) return true;
            }
            return false;
        }

        public static string Snippet(string type, string key)
        {
            const string admin = "appAdmin.instance.";
            if (type == "text") return admin + "getText(\"" + key + "\")";
            var value = admin + "GetField(\"" + key + "\").Item().Value";
            if (type == "image") return admin + "GetTexture(" + value + ")";
            if (type == "video") return admin + "GetFilePath(" + value + ")";
            return admin + "GetField(\"" + key + "\")";
        }

        public static string PageCode(string method, string handle) => "appAdmin.instance." + method + "(\"" + handle + "\");";

        /// <summary>Every handle and key as comments and code, to paste into a script.</summary>
        public static string Sheet(List<Row> rows, Dictionary<string, List<string>> entries = null)
        {
            var text = new StringBuilder();
            foreach (var row in rows)
            {
                text.Append("// ").Append(row.Handle).Append(row.Exported ? "" : "   (not exported yet)").Append('\n');
                if (row.Page != null) text.Append(PageCode("Show", row.Handle)).Append('\n');
                foreach (var f in row.Fields)
                {
                    text.Append("//   ").Append(f.Type).Append(": ").Append(f.Code).Append('\n');
                    if (entries != null && entries.TryGetValue(f.Key, out var names))
                        foreach (var name in names) text.Append("//     ").Append(name).Append(": ").Append(EntrySnippet(f.Type, f.Key, name)).Append('\n');
                }
                text.Append('\n');
            }
            return text.ToString();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);
                if (GUILayout.Button("Copy sheet", EditorStyles.toolbarButton, GUILayout.Width(80))) Copy(Sheet(_rows, _entries), "the whole sheet");
            }
            if (_rows.Any(r => !r.Exported))
                EditorGUILayout.HelpBox("Some handles are new. Run Tools > CMS > Export Content to fix them, so renaming objects can't change them.", MessageType.Warning);
            if (_entriesNote.Length > 0) EditorGUILayout.HelpBox(_entriesNote, MessageType.Info);
            if (_rows.Count == 0) EditorGUILayout.HelpBox("No pages in the open scene. Add page to a container object.", MessageType.Info);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var row in _rows)
            {
                bool Matches(string s) => s.IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) >= 0;
                var pageMatches = _search.Length == 0 || Matches(row.Handle);
                var fields = pageMatches ? row.Fields : row.Fields.Where(f => Matches(f.Key) || _entries.TryGetValue(f.Key, out var n) && n.Any(Matches)).ToList();
                if (!pageMatches && fields.Count == 0) continue;

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var expanded = _search.Length > 0 || _open.Contains(row.Handle);
                        var now = GUILayout.Toggle(expanded, expanded ? "▼" : "▶", EditorStyles.label, GUILayout.Width(16));
                        if (now != expanded) { if (now) _open.Add(row.Handle); else _open.Remove(row.Handle); }
                        if (GUILayout.Button(row.Handle + (row.Exported ? "" : " *"), EditorStyles.boldLabel) && row.Page != null) EditorGUIUtility.PingObject(row.Page);
                        GUILayout.FlexibleSpace();
                        if (row.Page != null)
                        {
                            foreach (var method in new[] { "Show", "Hide", "ShowOnly" })
                                if (GUILayout.Button(method, EditorStyles.miniButton)) Copy(PageCode(method, row.Handle), method);
                            if (GUILayout.Button("Name", EditorStyles.miniButton)) Copy(row.Handle, "the handle");
                        }
                    }
                    if (_search.Length == 0 && !_open.Contains(row.Handle)) continue;
                    foreach (var f in fields)
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            GUILayout.Space(22);
                            if (GUILayout.Button(f.Name, EditorStyles.label)) EditorGUIUtility.PingObject(f.Node);
                            GUILayout.FlexibleSpace();
                            GUILayout.Label(f.Type, EditorStyles.miniLabel);
                            if (GUILayout.Button("Key", EditorStyles.miniButton)) Copy(f.Key, "the key");
                            if (GUILayout.Button("Code", EditorStyles.miniButton)) Copy(f.Code, "the code");
                        }
                        if (!_entries.TryGetValue(f.Key, out var names)) continue;
                        foreach (var name in names)
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                GUILayout.Space(44);
                                GUILayout.Label(name);
                                GUILayout.FlexibleSpace();
                                if (GUILayout.Button("Name", EditorStyles.miniButton)) Copy(name, "the handle");
                                if (GUILayout.Button("Code", EditorStyles.miniButton)) Copy(EntrySnippet(f.Type, f.Key, name), "the code");
                            }
                    }
                }
            }
            EditorGUILayout.EndScrollView();
        }

        private void Copy(string text, string what)
        {
            EditorGUIUtility.systemCopyBuffer = text;
            ShowNotification(new GUIContent("Copied " + what), 1);
        }
    }
}
#endif
