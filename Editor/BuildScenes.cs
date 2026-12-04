// BuildScenes.cs — which scenes go into the build, and whether the CMS is in them.
#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpotCMS
{
    public static class BuildScenes
    {
        public static IEnumerable<Scene> Open() =>
            Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Where(s => s.isLoaded);

        public static List<string> Enabled() => EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToList();

        public static bool LoadedHasCms(Scene scene) => scene.GetRootGameObjects().Any(r => r.GetComponentInChildren<appAdmin>(true) != null);

        /// <summary>Does this saved scene hold an appAdmin, directly or through a prefab?</summary>
        public static bool HasCms(string scenePath)
        {
            var open = Open().FirstOrDefault(s => s.path == scenePath);
            if (open.IsValid()) return LoadedHasCms(open);
            if (!File.Exists(scenePath)) return false;
            return AssetDatabase.GetDependencies(scenePath, true)
                .Any(d => AssetDatabase.LoadAssetAtPath<MonoScript>(d)?.GetClass() == typeof(appAdmin));
        }

        /// <summary>Put a scene first in the build, and untick an unused SampleScene.</summary>
        public static void MakeStart(string scenePath)
        {
            var list = EditorBuildSettings.scenes.Where(s => s.path != scenePath).ToList();
            foreach (var s in list)
                if (Path.GetFileNameWithoutExtension(s.path) == "SampleScene" && !HasCms(s.path)) s.enabled = false;
            list.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("[CMS] " + scenePath + " is now the build's start scene.");
        }

        /// <summary>If the CMS scene being worked on isn't in the build, offer to add it.</summary>
        public static void OfferStart()
        {
            if (Application.isBatchMode) return;
            var cms = Open().Where(s => s.path.Length > 0 && LoadedHasCms(s)).ToList();
            if (cms.Count == 0 || cms.Any(s => Enabled().Contains(s.path))) return;
            var scene = cms[0];
            if (EditorUtility.DisplayDialog("Build scenes", "\"" + scene.name + "\" has the CMS but isn't in the build.\n\nMake it the app's start scene?",
                    "Make it the start scene", "Leave the build as it is"))
                MakeStart(scene.path);
        }
    }
}
#endif
