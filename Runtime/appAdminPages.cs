// appAdminPages.cs — pages by handle: every page registers itself, hidden ones included.
//
//     appAdmin.instance.Show("woodSamples");
//     appAdmin.instance.ShowOnly("results");     // and hide the pages beside it
//     appAdmin.instance.Hide("woodSamples");

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpotCMS
{
    public partial class appAdmin
    {
        private readonly Dictionary<string, page> _pages = new Dictionary<string, page>();

        /// <summary>The page with this handle, or null (with a warning).</summary>
        public page Page(string handle)
        {
            if (_pages.TryGetValue(handle, out var found) && found != null && found.Category == handle) return found;
            FindPages(); // a scene was loaded, or this is the first time of asking
            if (_pages.TryGetValue(handle, out found)) return found;
            Debug.LogWarning("[CMS] No page \"" + handle + "\". Pages: " + string.Join(", ", _pages.Keys));
            return null;
        }

        public void Show(string handle, float delay = 0f) { var p = Page(handle); if (p != null) p.Show(delay); }
        public void Hide(string handle, float delay = 0f) { var p = Page(handle); if (p != null) p.Hide(delay); }
        public void ShowOnly(string handle, float delay = 0f) { var p = Page(handle); if (p != null) p.ShowOnly(delay); }

        private void FindPages()
        {
            _pages.Clear();
            var scenes = new List<Scene> { gameObject.scene }; // includes DontDestroyOnLoad, if that's where we are
            for (var i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isLoaded && SceneManager.GetSceneAt(i) != gameObject.scene) scenes.Add(SceneManager.GetSceneAt(i));
            foreach (var scene in scenes)
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var p in root.GetComponentsInChildren<page>(true))
                    {
                        if (entryScope.Of(p.transform) != null) continue; // a copy inside a collection entry
                        if (!_pages.ContainsKey(p.Category)) _pages[p.Category] = p;
                        else Debug.LogWarning("[CMS] Two pages share the handle \"" + p.Category + "\"; the first is used.", p);
                    }
        }
    }
}
