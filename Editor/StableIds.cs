// StableIds.cs — gives every CMS component an id that survives renaming and moving, and gives
// duplicates (Ctrl+D, copy/paste, a prefab used twice) an id of their own.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpotCMS
{
    public static class StableIds
    {
        /// <summary>Make sure each component has a unique id. Returns those that were copies of another
        /// (they arrived with an id and have been given a new one).</summary>
        public static HashSet<Component> Assign(List<Component> components)
        {
            var owners = components.ToDictionary(c => c, c => GlobalObjectId.GetGlobalObjectIdSlow(c).ToString());
            var fresh = new HashSet<Component>(components.Where(c => Stable(c).id.Length == 0));

            foreach (var group in components.Where(c => !fresh.Contains(c)).GroupBy(c => Stable(c).id))
            {
                var sharers = group.ToList();
                if (sharers.Count > 1)
                {
                    // The one the id was issued to keeps it; failing that, the first in the hierarchy.
                    var keeper = sharers.FirstOrDefault(c => Stable(c).owner == owners[c]) ?? sharers[0];
                    foreach (var c in sharers) if (c != keeper) fresh.Add(c);
                }
                else if (Stable(sharers[0]).owner != owners[sharers[0]] && StillElsewhere(Stable(sharers[0]), sharers[0].gameObject.scene))
                    fresh.Add(sharers[0]); // copied from a scene that isn't open
            }

            var copies = new HashSet<Component>(fresh.Where(c => Stable(c).id.Length > 0));
            foreach (var c in components)
            {
                var s = Stable(c);
                if (!fresh.Contains(c) && s.owner == owners[c]) continue;
                Undo.RecordObject(c, "CMS id");
                if (fresh.Contains(c)) s.id = Guid.NewGuid().ToString("N").Substring(0, 16);
                s.owner = owners[c];
                Changed(c);
            }
            return copies;
        }

        internal static void Changed(Component c)
        {
            EditorUtility.SetDirty(c);
            if (PrefabUtility.IsPartOfPrefabInstance(c)) PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            if (c.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(c.gameObject.scene);
        }

        private static StableId Stable(Component c) => ((IHasStableId)c).Stable;

        // Moved here, or copied here? It's a copy if the scene it was issued in still contains the id.
        private static bool StillElsewhere(StableId s, Scene here)
        {
            if (!GlobalObjectId.TryParse(s.owner, out var issued)) return false;
            var path = AssetDatabase.GUIDToAssetPath(issued.assetGUID.ToString());
            if (path.Length == 0 || path == here.path || SceneManager.GetSceneByPath(path).isLoaded || !File.Exists(path)) return false;
            return File.ReadAllText(path).Contains(s.id);
        }
    }
}
#endif
