// SetupWindow.cs — Tools > CMS > Set Up: everything a project needs, each line ticked or with a button.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpotCMS
{
    public class SetupWindow : EditorWindow
    {
        public sealed class Item
        {
            public string Name, Detail, Button;
            public bool? Done;          // null: can't be checked from here
            public Action Fix;
        }

        private List<Item> _items = new List<Item>();
        private Vector2 _scroll;

        [MenuItem("Tools/CMS/Set Up", false, 0)]
        public static void Open()
        {
            var w = GetWindow<SetupWindow>(true, "Spot CMS Set Up", true);
            w.minSize = new Vector2(560, 480);
            PackageVersion.CheckAgain();
            w.Refresh();
            w.Show();
        }

        private void OnFocus() => Refresh();
        private void OnHierarchyChange() => Refresh();
        private void Refresh()
        {
            if (this == null) return; // closed while the versions were being looked up
            _items = Checks();
            _items.Add(PackageVersion.Item(Refresh));
            Repaint();
        }

        public static List<Item> Checks()
        {
            var (_, repo, _) = BuildPublishWindow.GitOrigin();
            var handle = BootConfig.HandleFor(repo);
            var scene = SceneManager.GetActiveScene();
            var name = scene.name.Length > 0 ? scene.name : "the open scene";
            var configPath = "Assets/StreamingAssets/config.json";
            var config = File.Exists(configPath) ? BootConfig.Parse(File.ReadAllText(configPath), "") : null;
            var git = GitSync.Run("--version").ok;

            return new List<Item>
            {
                new Item { Name = "GitHub repository", Done = git && repo.Length > 0,
                    Detail = !git ? "Git isn't installed on this computer." : repo.Length > 0 ? repo : "This project isn't published to GitHub.",
                    Button = "How", Fix = () => EditorUtility.DisplayDialog("GitHub repository",
                        "In GitHub Desktop: File > Add Local Repository, choose this project's folder (create the repository if asked), commit, then Publish repository.", "OK") },
                new Item { Name = "App name", Done = AppHandle.Read().Length > 0, Detail = AppHandle.Read().Length > 0 ? AppHandle.Read() + ".exe" : "Names the built app.",
                    Button = "Fill in", Fix = () => AppHandle.Save(repo.Length > 0 ? repo : AppHandle.SuggestHandle()) },
                new Item { Name = "TextMeshPro essentials", Done = Resources.Load<TMP_Settings>("TMP Settings") != null, Detail = "Fonts for text and the loading screen.",
                    Button = "Import", Fix = () => EditorApplication.ExecuteMenuItem("Window/TextMeshPro/Import TMP Essential Resources") },
                new Item { Name = "CMS in " + name, Done = BuildScenes.Open().Any(BuildScenes.LoadedHasCms), Detail = "An appAdmin object and a loading screen.",
                    Button = "Add", Fix = AddCms },
                new Item { Name = "Scene in the build", Done = BuildScenes.Enabled().Any(p => BuildScenes.Open().Any(s => s.path == p && BuildScenes.LoadedHasCms(s))),
                    Detail = BuildScenes.Enabled().Count > 0 ? "Build starts with " + Path.GetFileNameWithoutExtension(BuildScenes.Enabled()[0]) + "." : "No scenes in the build.",
                    Button = "Add", Fix = () =>
                    {
                        if (!BuildScenes.LoadedHasCms(SceneManager.GetActiveScene())) { EditorUtility.DisplayDialog("Scene in the build", "Add the CMS to the open scene first.", "OK"); return; }
                        if (EditorSceneManager.SaveOpenScenes() && SceneManager.GetActiveScene().path.Length > 0) BuildScenes.MakeStart(SceneManager.GetActiveScene().path);
                    } },
                new Item { Name = "Content address", Done = config != null && config.handle == handle && handle.Length > 0 && (config.contentUrl.Length > 0 || config.mode == "local"),
                    Detail = config != null && config.contentUrl.Length > 0 ? config.contentUrl : "Where the app gets its content.",
                    Button = "Fill in", Fix = () =>
                    {
                        if (handle.Length == 0) { EditorUtility.DisplayDialog("Content address", "Publish the project to GitHub first.", "OK"); return; }
                        TextNodeExporter.EnsureConfig(handle); AppHandle.MarkVersion(); AssetDatabase.Refresh();
                    } },
                new Item { Name = "Windows build support", Done = BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64),
                    Detail = "Needed to build the Windows app.",
                    Button = "How", Fix = () => EditorUtility.DisplayDialog("Windows build support",
                        "In Unity Hub: Installs > this version > Add modules > Windows Build Support.", "OK") },
                new Item { Name = "Release token on this computer", Done = !string.IsNullOrEmpty(BuildPublishWindow.ReadToken()),
                    Detail = "Used to publish releases and push exports.",
                    Button = "How", Fix = () => EditorUtility.DisplayDialog("Release token",
                        "Make a GitHub fine-grained token with Contents: Read and write on this repository, and save it on its own in the file\n\n~/.spot-release-token.txt\n\n(in your user folder, never in a project). One file covers all your projects if the token covers their repositories.", "OK") },
                new Item { Name = "App added in the web editor", Done = null, Detail = "Once per app: Projects > Add app.",
                    Button = "Open editor", Fix = OpenEditor },
            };
        }

        /// <summary>The web editor's page for an app; its front page if the app has no handle yet.</summary>
        public static string EditorUrl(string handle)
        {
            var site = BootConfig.DefaultContentUrl.Substring(0, BootConfig.DefaultContentUrl.LastIndexOf('/') + 1);
            return handle.Length > 0 ? site + "#/app/" + Uri.EscapeDataString(handle) : site;
        }

        [MenuItem("Tools/CMS/Open Web Editor", false, 3)]
        public static void OpenEditor() => Application.OpenURL(EditorUrl(BuildPublishWindow.RepoHandle()));

        /// <summary>Add whatever the open scene lacks: the controller and the loading screen.</summary>
        public static void AddCms()
        {
            var scene = SceneManager.GetActiveScene();
            if (!BuildScenes.LoadedHasCms(scene)) Undo.RegisterCreatedObjectUndo(new GameObject("Spot CMS", typeof(appAdmin)), "Add Spot CMS");
            if (!scene.GetRootGameObjects().Any(r => r.GetComponentInChildren<BootScreen>(true) != null))
                Undo.RegisterCreatedObjectUndo(new GameObject("Boot Screen", typeof(BootScreen)), "Add Spot CMS");
            EditorSceneManager.MarkSceneDirty(scene);
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(6);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            Item pressed = null;
            foreach (var item in _items)
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    GUILayout.Label(item.Done == true ? "✓" : item.Done == false ? "✗" : "•", EditorStyles.boldLabel, GUILayout.Width(18));
                    using (new EditorGUILayout.VerticalScope())
                    {
                        GUILayout.Label(item.Name, EditorStyles.boldLabel);
                        GUILayout.Label(item.Detail, EditorStyles.wordWrappedMiniLabel);
                    }
                    if (item.Done != true && item.Button != null && GUILayout.Button(item.Button, GUILayout.Width(100))) pressed = item;
                }
            EditorGUILayout.HelpBox("Then add textNode, mediaNode, videoNode or collectionNode to your objects (page on their containers), " +
                                    "and run Tools > CMS > Export Content.", MessageType.Info);
            EditorGUILayout.EndScrollView();
            if (pressed == null) return;
            // After the layout is finished: dialogs and scene changes are safe then.
            EditorApplication.delayCall += () => { pressed.Fix(); Refresh(); };
        }
    }
}
#endif
