// TextNodeExporter.cs — Unity births structure: scans the open scene(s) for textNode / mediaNode /
// videoNode / collectionNode and adds the missing pages / fields / language slots to the seed Assets/StreamingAssets/data.json (v2),
// creating data.json and config.json the first time. Existing values are never overwritten.
//
// Menu: Tools > CMS > Export Content, Reset Local Content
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
    using Dict = Dictionary<string, object>;

    public static class TextNodeExporter
    {
        private const string Dir = "Assets/StreamingAssets";
        private static string DataPath => Path.Combine(Dir, "data.json");

        [MenuItem("Tools/CMS/Export Content", false, 1)]
        public static void ExportContent()
        {
            if (!ExportInteractive()) return;
            BuildScenes.OfferStart();
            GitSync.OfferCommitAndPush(GitSync.ExportMessage());
        }

        /// <summary>The menu's export: scenes saved, content written, unused keys offered. False if stopped.</summary>
        public static bool ExportInteractive()
        {
            // Each node's id is stored on it, so the scene has to be saved with the export.
            if (OpenScenes().Any(s => s.isDirty || s.path.Length == 0))
            {
                if (!EditorUtility.DisplayDialog("Export Content", "Your open scenes will be saved, so each CMS node keeps its ID.",
                        "Save and export", "Cancel") || !EditorSceneManager.SaveOpenScenes())
                    return false;
            }
            if (!Export()) return false;
            if (OpenScenes().Any(s => s.isDirty)) { EditorSceneManager.SaveOpenScenes(); Debug.Log("[CMS] Saved the scene(s) with new node IDs. Commit them with data.json."); }
            RemoveUnusedKeys();
            return true;
        }

        private static IEnumerable<Scene> OpenScenes() =>
            Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Where(s => s.isLoaded);

        /// <summary>The export without any dialogs. False if data.json exists but can't be read.</summary>
        public static bool Export()
        {
            var doc = LoadOrCreate();
            if (doc == null) return false;
            var handle = BuildPublishWindow.RepoHandle();
            if (handle.Length == 0) Debug.LogWarning("[CMS] No GitHub 'origin' remote, so the app handle can't be set. Add the remote and export again.");
            else { doc.Raw["handle"] = handle; EnsureConfig(handle); AppHandle.MarkVersion(); }
            var languages = LanguageCodes(doc);
            var defaultLang = doc.DefaultLang;
            var copies = StableIds.Assign(AllKeyed());
            AssignHandles(JsonUtil.Child(doc.Raw, "pages"), copies);
            // Renamed or moved in the scene: move what data.json already holds to the new names first.
            IdMatch.Apply(SceneStructure(languages), doc.Raw);
            var existing = JsonUtil.Child(doc.Raw, "pages");
            // Rebuilt in scene (hierarchy) order so pages/fields match Unity's child order.
            var ordered = new Dict();
            var labels = Labels(FindSceneNodes(), n => n.GetComponentInParent<page>(true)?.transform);
            int scanned = 0, added = 0, warnings = 0;

            foreach (var (node, type) in FindSceneNodes())
            {
                scanned++;
                if (!page.Resolve(node, out var category, out var field)) { warnings++; continue; }
                if (category.Contains("-") || field.Contains("-"))
                {
                    Debug.LogWarning($"[CMS] '{category}-{field}' contains '-'. Keys split on '-', so avoid dashes in names.", node);
                    warnings++;
                }

                var pageObj = JsonUtil.Child(ordered, category);
                if (pageObj == null) ordered[category] = pageObj = new Dict { ["fields"] = new Dict() };
                var fields = JsonUtil.Child(pageObj, "fields");
                DescribePage(pageObj, node.transform);

                var fieldObj = JsonUtil.Child(fields, field)
                               ?? JsonUtil.Child(JsonUtil.Child(JsonUtil.Child(existing, category), "fields"), field);
                if (fieldObj == null)
                {
                    fieldObj = new Dict { ["type"] = type };
                    if (type == "collection")
                    {
                        // Born with one entry showing what's in the scene; from then on the list is the CMS's.
                        var (_, entry) = ReadTemplate((collectionNode)node, languages);
                        fieldObj["items"] = new List<object> { new Dict { ["fields"] = entry } };
                    }
                    else if (type != "text") fieldObj["items"] = new List<object>(); // media is filled in by the CMS
                    added++;
                }
                fields[field] = fieldObj;
                if (JsonUtil.Str(fieldObj, "type") == type)
                {
                    fieldObj["id"] = IdOf(node);
                    fieldObj["label"] = labels[node];
                }
                if (JsonUtil.Str(fieldObj, "type") != type)
                {
                    Debug.LogWarning($"[CMS] '{category}-{field}' is already a {JsonUtil.Str(fieldObj, "type")} field; the {type} node was skipped. Rename one of the objects.", node);
                    warnings++;
                    continue;
                }
                if (type == "collection") fieldObj["template"] = ReadTemplate((collectionNode)node, languages).template; // Unity owns the shape
                if (type != "text") continue;

                var items = JsonUtil.Array(fieldObj, "items");
                if (items == null) fieldObj["items"] = items = new List<object>();
                if (items.Count == 0) items.Add(new Dict());
                var item = (Dict)items[0];
                var value = JsonUtil.Child(item, "value");
                if (value == null)
                {
                    var plain = JsonUtil.Str(item, "value");
                    item["value"] = value = new Dict();
                    if (plain.Length > 0) value[defaultLang] = plain;
                }

                var tmp = node.GetComponent<TMP_Text>();
                var scene = tmp != null ? tmp.text : "";
                foreach (var code in languages)
                    if (!value.ContainsKey(code)) value[code] = scene;
            }

            // Keep anything with no node (CMS-authored) after the scene keys.
            foreach (var pe in existing)
            {
                var kept = JsonUtil.Child(ordered, pe.Key);
                if (kept == null) { ordered[pe.Key] = pe.Value; continue; }
                var fields = JsonUtil.Child(kept, "fields");
                foreach (var fe in JsonUtil.Child(pe.Value as Dict, "fields") ?? new Dict())
                    if (!fields.ContainsKey(fe.Key)) fields[fe.Key] = fe.Value;
            }

            doc.Raw["pages"] = ordered;
            Save(doc.Raw);
            Debug.Log($"[CMS] Export done. Scanned {scanned} node(s), added {added} field(s), {warnings} warning(s). Languages: {string.Join(", ", languages)}");
            return true;
        }

        // Offered after an export when data.json has fields that no node in the scene accounts for.
        private static void RemoveUnusedKeys()
        {
            var doc = LoadOrCreate();
            if (doc == null) return;
            var used = new HashSet<string>();
            foreach (var (node, _) in FindSceneNodes())
                if (page.Resolve(node, out var c, out var f)) used.Add(c + "-" + f);

            // Only the types the scene can create; page links are authored in the CMS.
            var pages = JsonUtil.Child(doc.Raw, "pages");
            var orphans = new List<(string page, string field)>();
            foreach (var pe in pages)
                foreach (var fe in JsonUtil.Child(pe.Value as Dict, "fields") ?? new Dict())
                    if (JsonUtil.Str(fe.Value as Dict, "type") is "text" or "image" or "video" or "collection" && !used.Contains(pe.Key + "-" + fe.Key))
                        orphans.Add((pe.Key, fe.Key));

            if (orphans.Count == 0) return;
            if (!EditorUtility.DisplayDialog("Unused keys",
                "These keys aren't in the open scene(s). Remove them? Their content is lost.\n\n" +
                string.Join(", ", orphans.Select(o => o.page + "-" + o.field)), "Remove", "Keep")) return;

            foreach (var (p, f) in orphans)
            {
                var fields = JsonUtil.Child(JsonUtil.Child(pages, p), "fields");
                fields.Remove(f);
                if (fields.Count == 0) pages.Remove(p);
            }
            Save(doc.Raw);
            Debug.Log($"[CMS] Removed {orphans.Count} unused key(s).");
        }

        [MenuItem("Tools/CMS/Reset Local Content", false, 2)]
        public static void ResetLocalContent()
        {
            var live = new ContentStore(ContentBootstrap.LiveDir);
            if (!EditorUtility.DisplayDialog("Reset local content",
                "Delete this machine's local data.json, assets.json, downloaded media and the project's config.json, " +
                "so everything reseeds on the next Play?\n\n" + live.Root, "Reset", "Cancel"))
                return;
            foreach (var file in new[] { live.DataPath, live.AssetsPath, ContentBootstrap.ConfigPath })
                if (File.Exists(file)) File.Delete(file);
            foreach (var dir in new[] { live.ContentsDir, live.StagingDir })
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Debug.Log("[CMS] Reset local content in " + live.Root);
        }

        // Both config files (the build's default, created here if missing, and the editor's own copy in
        // the project root) take the repo's handle, and the standard content address if they have none.
        // Anything else, including an address that's been changed, is left alone.
        internal static void EnsureConfig(string handle)
        {
            Directory.CreateDirectory(Dir);
            UpdateConfig(Path.Combine(Dir, "config.json"), handle, true);
            UpdateConfig(ContentBootstrap.ConfigPath, handle, false);
            IgnoreLocalConfig();
        }

        private static void UpdateConfig(string path, string handle, bool create)
        {
            var exists = File.Exists(path);
            if (!exists && !create) return;
            var text = exists ? File.ReadAllText(path) : "";
            if (exists && JsonUtil.ParseObject(text) == null) { Debug.LogError("[CMS] " + path + " isn't valid JSON; left untouched."); return; }
            var config = BootConfig.Parse(text, "");
            if (exists && config.handle == handle && config.contentUrl.Length > 0) return;
            config.handle = handle;
            if (config.contentUrl.Length == 0) config.contentUrl = BootConfig.DefaultContentUrl;
            File.WriteAllText(path, config.ToJson());
            Debug.Log("[CMS] " + path + ": handle \"" + handle + "\", content from " + config.contentUrl);
        }

        // The project root's config.json belongs to this machine, so keep it out of the repo.
        private static void IgnoreLocalConfig()
        {
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".gitignore"));
            var text = File.Exists(path) ? File.ReadAllText(path) : "";
            if (text.Split('\n').Any(line => line.Trim() == "/config.json" || line.Trim() == "config.json")) return;
            if (text.Length > 0 && !text.EndsWith("\n")) text += "\n";
            File.WriteAllText(path, text + "\n# Spot CMS: this machine's copy of the content source\n/config.json\n");
        }

        // The seed document; a new one if absent; null (and nothing written) if the file is unreadable.
        private static ContentDoc LoadOrCreate()
        {
            if (File.Exists(DataPath))
            {
                var doc = ContentDoc.Parse(File.ReadAllText(DataPath));
                if (doc == null) Debug.LogError("[CMS] " + DataPath + " isn't a v2 content file; left untouched.");
                return doc;
            }
            return ContentDoc.Parse(Json.Serialize(new Dict
            {
                ["format"] = 2,
                ["handle"] = BuildPublishWindow.RepoHandle(),
                ["defaultLanguage"] = "en",
                ["languages"] = new List<object> { new Dict { ["code"] = "en", ["name"] = "English", ["rtl"] = false } },
                ["settings"] = new Dict { ["timeOutLength"] = 30, ["fadeSpeed"] = 0.5 },
                ["pages"] = new Dict(),
            }));
        }

        private static void Save(Dict data)
        {
            Directory.CreateDirectory(Dir);
            data["updated"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            File.WriteAllText(DataPath, Json.Serialize(data));
            AssetDatabase.Refresh();
        }

        private static List<string> LanguageCodes(ContentDoc doc)
        {
            var codes = (JsonUtil.Array(doc.Raw, "languages") ?? new List<object>())
                .Select(o => JsonUtil.Str(o as Dict, "code")).Where(c => c.Length > 0).ToList();
            if (codes.Count == 0) codes.Add(doc.DefaultLang);
            return codes;
        }

        // Depth-first over the loaded scene(s) so keys are written in Unity hierarchy / child order.
        private static string IdOf(Component node) => ((IHasStableId)node).Stable.id;

        private static void DescribePage(Dict pageObj, Transform node)
        {
            var owner = node.GetComponentInParent<page>(true);
            if (owner == null) return;
            if (owner.Stable.id.Length > 0) pageObj["id"] = owner.Stable.id;
            pageObj["label"] = owner.label.Length > 0 ? owner.label : page.CleanName(owner.name);
        }

        // What editors will see: the label typed on the component, else its object's name, with the path
        // added only where two on the same page would otherwise read the same.
        private static Dictionary<Component, string> Labels(List<(Component node, string type)> nodes, Func<Component, Transform> parent)
        {
            string Own(Component c) => ((IHasStableId)c).Label.Length > 0 ? ((IHasStableId)c).Label : page.CleanName(c.name);
            var shared = new HashSet<(Transform, string)>(nodes.GroupBy(n => (parent(n.node), Own(n.node))).Where(g => g.Count() > 1).Select(g => g.Key));
            return nodes.Select(n => n.node).Distinct().ToDictionary(c => c, c =>
            {
                var root = parent(c);
                return ((IHasStableId)c).Label.Length == 0 && root != null && shared.Contains((root, Own(c)))
                    ? page.PathBelow(root, c.transform).Replace("/", " / ") : Own(c);
            });
        }

        private static void AssignHandles(Dict existing, HashSet<Component> copies)
        {
            var owners = AllKeyed().OfType<page>().Cast<Component>().ToList();
            CmsHandles.Assign(owners, existing, copies, c => page.CleanName(c.name), new[] { page.GlobalCategory });

            foreach (var group in FindSceneNodes().Select(n => n.node).GroupBy(n => n.GetComponentInParent<page>(true)?.Category ?? page.GlobalCategory))
            {
                // The page's data may still be under its old handle.
                var id = group.First().GetComponentInParent<page>(true)?.Stable.id ?? "";
                var data = existing.Values.OfType<Dict>().FirstOrDefault(p => id.Length > 0 && JsonUtil.Str(p, "id") == id) ?? JsonUtil.Child(existing, group.Key);
                AssignFields(group.ToList(), JsonUtil.Child(data, "fields"), copies, n =>
                {
                    var owner = n.GetComponentInParent<page>(true);
                    return owner != null ? page.PathBelow(owner.transform, n.transform) : page.CleanName(n.name);
                });
            }
        }

        private static void AssignFields(List<Component> nodes, Dict existing, HashSet<Component> copies, Func<Component, string> objectPath)
        {
            CmsHandles.Assign(nodes, existing, copies, objectPath);
            foreach (var collection in nodes.OfType<collectionNode>())
            {
                var root = collection.Template;
                if (root == null) continue;
                var inner = new List<(Component, string)>();
                CollectNodes(root.transform, inner);
                var data = (existing ?? new Dict()).Values.OfType<Dict>().FirstOrDefault(f => JsonUtil.Str(f, "id") == collection.Stable.id)
                           ?? JsonUtil.Child(existing, collection.handle);
                AssignFields(inner.Select(n => n.Item1).ToList(), JsonUtil.Child(data, "template"), copies, n => page.PathBelow(root.transform, n.transform));
            }
        }

        // Every component that needs an id, collection cards included.
        private static List<Component> AllKeyed() =>
            OpenScenes().SelectMany(s => s.GetRootGameObjects())
                .SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
                .Where(c => c is IHasStableId && !(c is textNode text && text.IsCopy))
                .Cast<Component>().ToList();

        // The scene as a data.json skeleton: names, ids and types only.
        private static Dict SceneStructure(List<string> languages)
        {
            var pages = new Dict();
            var labels = Labels(FindSceneNodes(), n => n.GetComponentInParent<page>(true)?.transform);
            foreach (var (node, type) in FindSceneNodes())
            {
                if (!page.Resolve(node, out var category, out var name)) continue;
                var pageObj = JsonUtil.Child(pages, category);
                if (pageObj == null) pages[category] = pageObj = new Dict { ["fields"] = new Dict() };
                DescribePage(pageObj, node.transform);
                var fields = JsonUtil.Child(pageObj, "fields");
                if (fields.ContainsKey(name)) continue;
                var field = new Dict { ["id"] = IdOf(node), ["type"] = type, ["label"] = labels[node] };
                if (type == "collection") field["template"] = ReadTemplate((collectionNode)node, languages).template;
                fields[name] = field;
            }
            return new Dict { ["pages"] = pages };
        }

        internal static List<(Component node, string type)> FindSceneNodes()
        {
            var list = new List<(Component, string)>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                    CollectNodes(root.transform, list);
            }
            return list;
        }

        // Nodes that are fields of a page. A collection's template is read separately: its nodes are
        // fields of each entry, not of the page.
        private static void CollectNodes(Transform t, List<(Component, string)> list)
        {
            var text = t.GetComponent<textNode>();
            if (text != null && !text.IsCopy) list.Add((text, "text")); // copies mirror a master -> no CMS entry
            foreach (var node in t.GetComponents<contentNode>()) list.Add((node, node.FieldType));
            var collection = t.GetComponent<collectionNode>();
            if (collection != null) list.Add((collection, "collection"));
            foreach (Transform child in t)
                if (collection == null || child.gameObject != collection.Template) CollectNodes(child, list);
        }

        // The shape of one entry, and an entry holding what the scene shows now.
        private static (Dict template, Dict entry) ReadTemplate(collectionNode collection, List<string> languages)
        {
            var shape = new Dict();
            var entry = new Dict();
            var root = collection.Template;
            if (root == null) { Debug.LogWarning("[CMS] collectionNode '" + collection.name + "' has no template child.", collection); return (shape, entry); }
            var nodes = new List<(Component, string)>();
            CollectNodes(root.transform, nodes);
            var labels = Labels(nodes, _ => root.transform);
            foreach (var (node, type) in nodes)
            {
                var name = page.EntryField(root.transform, node);
                if (shape.ContainsKey(name)) { Debug.LogWarning($"[CMS] Two nodes in the template of '{collection.name}' are both called '{name}'. Rename one.", node); continue; }
                var field = new Dict { ["id"] = IdOf(node), ["type"] = type, ["label"] = labels[node] };
                var born = new Dict { ["id"] = IdOf(node), ["type"] = type, ["label"] = labels[node], ["items"] = new List<object>() };
                if (type == "text")
                {
                    var tmp = node.GetComponent<TMP_Text>();
                    var value = new Dict();
                    foreach (var code in languages) value[code] = tmp != null ? tmp.text : "";
                    born["items"] = new List<object> { new Dict { ["value"] = value } };
                }
                else if (type == "collection")
                {
                    var (inner, innerEntry) = ReadTemplate((collectionNode)node, languages);
                    field["template"] = born["template"] = inner;
                    born["items"] = new List<object> { new Dict { ["fields"] = innerEntry } };
                }
                shape[name] = field;
                entry[name] = born;
            }
            return (shape, entry);
        }
    }
}
#endif
