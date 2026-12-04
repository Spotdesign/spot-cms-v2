// HandlesWindow.cs — Tools > CMS > Page Handles: what scripts call each page and field in the open
// scene(s), with the line of code ready to copy.
#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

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

        [MenuItem("Tools/CMS/Page Handles", false, 4)]
        public static void Open()
        {
            var w = GetWindow<HandlesWindow>("CMS Handles");
            w.minSize = new Vector2(430, 300);
            w.Refresh();
        }

        private void OnFocus() => Refresh();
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
        public static string Sheet(List<Row> rows)
        {
            var text = new StringBuilder();
            foreach (var row in rows)
            {
                text.Append("// ").Append(row.Handle).Append(row.Exported ? "" : "   (not exported yet)").Append('\n');
                if (row.Page != null) text.Append(PageCode("Show", row.Handle)).Append('\n');
                foreach (var f in row.Fields) text.Append("//   ").Append(f.Type).Append(": ").Append(f.Code).Append('\n');
                text.Append('\n');
            }
            return text.ToString();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);
                if (GUILayout.Button("Copy sheet", EditorStyles.toolbarButton, GUILayout.Width(80))) Copy(Sheet(_rows), "the whole sheet");
            }
            if (_rows.Any(r => !r.Exported))
                EditorGUILayout.HelpBox("Some handles are new. Run Tools > CMS > Export Content to fix them, so renaming objects can't change them.", MessageType.Warning);
            if (_rows.Count == 0) EditorGUILayout.HelpBox("No pages in the open scene. Add page to a container object.", MessageType.Info);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var row in _rows)
            {
                bool Matches(string s) => s.IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) >= 0;
                var pageMatches = _search.Length == 0 || Matches(row.Handle);
                var fields = pageMatches ? row.Fields : row.Fields.Where(f => Matches(f.Key)).ToList();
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
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            GUILayout.Space(22);
                            if (GUILayout.Button(f.Name, EditorStyles.label)) EditorGUIUtility.PingObject(f.Node);
                            GUILayout.FlexibleSpace();
                            GUILayout.Label(f.Type, EditorStyles.miniLabel);
                            if (GUILayout.Button("Key", EditorStyles.miniButton)) Copy(f.Key, "the key");
                            if (GUILayout.Button("Code", EditorStyles.miniButton)) Copy(f.Code, "the code");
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
