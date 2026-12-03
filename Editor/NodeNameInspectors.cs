// NodeNameInspectors.cs — pick an item / entry name instead of typing it. Names are authored in the
// CMS, so they're read from the content this project has: the build's seed data.json and the copy
// last synced on this machine (press Play once to fetch new ones, then reselect the object).

#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SpotCMS
{
    public static class NodeNames
    {
        /// <summary>The item handles (for a collectionNode, entry handles) found for this node, with labels.</summary>
        public static List<(string name, string label)> For(Component node)
        {
            var paths = new[]
            {
                Path.Combine("Assets/StreamingAssets", "data.json"),
                new ContentStore(ContentBootstrap.LiveDir).DataPath,
            };
            var names = new List<(string name, string label)>();
            foreach (var path in paths)
            {
                var doc = ContentDoc.Parse(ContentStore.Read(path));
                if (doc == null) continue;
                foreach (var field in Fields(doc, node))
                    for (var i = 0; i < field.Count; i++)
                    {
                        var item = field.Item(i);
                        if (item.Name.Length > 0 && names.All(n => n.name != item.Name)) names.Add((item.Name, item.Label));
                    }
            }
            return names;
        }

        // The data field(s) a node binds to. Inside a collection template that's one per entry.
        private static IEnumerable<ContentField> Fields(ContentDoc doc, Component node)
        {
            var t = node.transform;
            for (var above = t.parent; above != null; above = above.parent)
            {
                var outer = above.GetComponent<collectionNode>();
                if (outer == null || outer.Template == null || !t.IsChildOf(outer.Template.transform)) continue;
                var below = page.EntryField(outer.Template.transform, node);
                return Fields(doc, outer).SelectMany(list => Enumerable.Range(0, list.Count).Select(i => list.Item(i).Field(below)));
            }
            return new[] { doc.Field(page.BuildKey(node)) };
        }
    }

    public abstract class NameInspector : Editor
    {
        private List<(string name, string label)> _names;

        protected abstract string Property { get; }

        void OnEnable() => _names = null;

        public override void OnInspectorGUI()
        {
            if (serializedObject.isEditingMultipleObjects) { DrawDefaultInspector(); return; }
            serializedObject.Update();
            var property = serializedObject.GetIterator();
            for (var enter = true; property.NextVisible(enter); enter = false)
            {
                if (property.name == Property) DrawName(property);
                else
                    using (new EditorGUI.DisabledScope(property.name == "m_Script"))
                        EditorGUILayout.PropertyField(property, true);
            }
            serializedObject.ApplyModifiedProperties();
        }

        // A text box, for names the content doesn't have yet, with a list of the ones it does.
        private void DrawName(SerializedProperty property)
        {
            if (_names == null) _names = NodeNames.For((Component)target);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(property);
                using (new EditorGUI.DisabledScope(_names.Count == 0))
                {
                    var options = new[] { "(use the index)" }.Concat(_names.Select(n => n.label)).ToArray();
                    var current = property.stringValue.Length == 0 ? 0 : _names.FindIndex(n => n.name == property.stringValue) + 1;
                    EditorGUI.BeginChangeCheck();
                    var chosen = EditorGUILayout.Popup(current, options, GUILayout.Width(110));
                    if (EditorGUI.EndChangeCheck()) property.stringValue = chosen == 0 ? "" : _names[chosen - 1].name;
                }
            }
            if (property.stringValue.Length > 0 && _names.All(n => n.name != property.stringValue))
                EditorGUILayout.HelpBox("No \"" + property.stringValue + "\" in this project's content. Check the handle in the CMS.", MessageType.Warning);
        }
    }

    [CustomEditor(typeof(contentNode), true)]
    [CanEditMultipleObjects]
    public class ContentNodeInspector : NameInspector
    {
        protected override string Property => "itemName";
    }

    [CustomEditor(typeof(collectionNode))]
    [CanEditMultipleObjects]
    public class CollectionNodeInspector : NameInspector
    {
        protected override string Property => "entryName";
    }
}
#endif
