// page.cs — marks a parent object as a CMS "page" (the first half of a key, e.g. "Attract").
//
// Put it on the logical container. Any textNode nested underneath — however deep — resolves
// its category from the nearest page above it, and its FIELD from the path between the page and
// the node. That path disambiguates repeated names, so two objects both called "Title" under
// different sub-containers get distinct keys without any per-field setup.
//
//   Attractor              <- page
//     Left panel
//       Title              <- textNode  ->  "Attractor-Left panel/Title"
//     Start button
//       Title              <- textNode  ->  "Attractor-Start button/Title"
//     Heading              <- textNode  ->  "Attractor-Heading"   (direct child)
//
// The key stays two-level (page - field); the field simply carries the sub-path joined with '/'.
// Names must not contain '-' (that's the page/field separator).

using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Serialization;

namespace SpotCMS
{
    public partial class page : MonoBehaviour, IHasStableId
    {
        [SerializeField, HideInInspector] private StableId stable = new StableId();
        public StableId Stable => stable ?? (stable = new StableId());

        /// <summary>Category used for fields that aren't under any page (e.g. a main title).</summary>
        public const string GlobalCategory = "Global";

        [Tooltip("What scripts and data.json call this page. Set on the first Export Content, then it stays put when the object is renamed.")]
        [FormerlySerializedAs("pageName")]
        public string handle = "";

        [Tooltip("What editors see. Leave blank to follow the object's name.")]
        public string label = "";

        public string Handle { get => handle; set => handle = value; }
        public string Label => label;

        /// <summary>The page half of a key.</summary>
        public string Category => string.IsNullOrWhiteSpace(handle) ? CleanName(name) : handle;

        // Naming flags used by the fade system that should NOT appear in CMS keys/labels,
        // e.g. "Title del[0.6]" or "Panel ignore". Strips del[...] and a standalone 'ignore'.
        public static string CleanName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            var s = Regex.Replace(raw, @"del\s*\[[^\]]*\]", "", RegexOptions.IgnoreCase); // del[0.6]
            s = Regex.Replace(s, @"\bignore\b", "", RegexOptions.IgnoreCase);             // ignore
            s = Regex.Replace(s, @"\s+", " ");                                            // collapse spaces
            return s.Trim();
        }

        /// <summary>
        /// The page and field a CMS component binds to: the nearest page's handle, and the component's
        /// own. Until it has been exported a component has no handle, and its field is the '/'-joined
        /// object path from the page down to it.
        /// </summary>
        public static bool Resolve(Component node, out string category, out string field)
        {
            category = "";
            field = "";
            if (node == null) return false;
            var t = node.transform;
            var p = t.GetComponentInParent<page>(true);
            // No page above -> this is a GLOBAL field (data.json category "Global").
            category = p != null ? p.Category : GlobalCategory;
            field = HandleOf(node);
            if (field.Length == 0) field = p != null ? PathBelow(p.transform, t) : CleanName(t.name);
            return !string.IsNullOrEmpty(category);
        }

        /// <summary>"page-field".</summary>
        public static string BuildKey(Component node)
            => Resolve(node, out var category, out var field) ? category + "-" + field : "";

        /// <summary>A component's field name inside a collection entry whose template is <paramref name="root"/>.</summary>
        public static string EntryField(Transform root, Component node)
        {
            var handle = HandleOf(node);
            return handle.Length > 0 ? handle : PathBelow(root, node.transform);
        }

        private static string HandleOf(Component node) => node is IHasStableId named && !(node is page) ? named.Handle ?? "" : "";

        /// <summary>The object path from below <paramref name="root"/> to <paramref name="t"/>; the object's own name if they're the same.</summary>
        public static string PathBelow(Transform root, Transform t)
        {
            var path = RelativePath(root, t);
            return string.IsNullOrEmpty(path) ? CleanName(t.name) : path;
        }

        // Path of GameObject names from just under `root` down to `t`, joined with '/'.
        private static string RelativePath(Transform root, Transform t)
        {
            var names = new List<string>();
            var cur = t;
            while (cur != null && cur != root)
            {
                var clean = CleanName(cur.name);
                if (!string.IsNullOrEmpty(clean)) names.Add(clean); // drop segments that were only flags
                cur = cur.parent;
            }
            names.Reverse();
            return string.Join("/", names);
        }
    }
}
