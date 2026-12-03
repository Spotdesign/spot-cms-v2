// CmsHandles.cs — gives pages and fields their handle: set once, then left alone however the object is
// renamed. A project that exported before handles existed keeps its current keys; new ones are made
// from the object's name ("Left panel/Title" -> "leftPanelTitle"), numbered if already taken.

#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace SpotCMS
{
    using Dict = Dictionary<string, object>;

    public static class CmsHandles
    {
        public static string Tidy(string text)
        {
            var result = new StringBuilder();
            foreach (var word in new string((text ?? "").Replace("'", "").Replace("\u2019", "").Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray())
                         .Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                var lower = word.All(c => !char.IsLower(c)) ? word.ToLowerInvariant() : word;
                result.Append(result.Length == 0 ? char.ToLowerInvariant(lower[0]) : char.ToUpperInvariant(lower[0])).Append(lower.Substring(1));
            }
            return result.Length > 0 ? result.ToString() : "field";
        }

        private static string Unique(string handle, ICollection<string> taken)
        {
            var result = handle;
            for (var n = 2; taken.Contains(result); n++) result = handle + n;
            return result;
        }

        /// <summary>Handles for one set of siblings: the pages, or the fields of a page or collection card.</summary>
        /// <param name="existing">What data.json already holds at this level, by handle.</param>
        /// <param name="copies">Components duplicated from another; they may not keep a handle in use.</param>
        public static void Assign(List<Component> components, Dict existing, HashSet<Component> copies,
            System.Func<Component, string> objectPath, ICollection<string> reserved = null)
        {
            var taken = new HashSet<string>(reserved ?? new string[0]);
            // Settled handles claim theirs first, then copies, then components that need one.
            foreach (var c in components.OrderBy(c => Named(c).Handle.Length == 0 ? 2 : copies.Contains(c) ? 1 : 0))
            {
                var named = Named(c);
                var handle = named.Handle;
                if (handle.Length == 0)
                {
                    var id = named.Stable.id;
                    var legacy = objectPath(c);
                    handle = existing?.FirstOrDefault(kv => JsonUtil.Str(kv.Value as Dict, "id") == id).Key
                             ?? (existing != null && existing.ContainsKey(legacy) ? legacy : Unique(Tidy(legacy), taken));
                }
                // A duplicate beside its original is named after its own object; a copy elsewhere keeps its handle.
                else if (copies.Contains(c) && taken.Contains(handle)) handle = Unique(Tidy(objectPath(c)), taken);
                if (handle.Contains("-")) Debug.LogWarning($"[CMS] Handle '{handle}' contains '-'. Keys split on '-', so remove it.", c);
                taken.Add(handle);
                if (handle == named.Handle) continue;
                Undo.RecordObject(c, "CMS handle");
                named.Handle = handle;
                StableIds.Changed(c);
            }
        }

        private static IHasStableId Named(Component c) => (IHasStableId)c;
    }
}
#endif
