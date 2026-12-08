// ContentStore.cs — the local copy (spec §3) and the file rules of a sync (§5). Plain C#.
//
//   <root>/data.json, assets.json     last committed set
//   <root>/contents/{id}-{updated}{ext}
//   <root>/.incoming/                 freshly fetched JSON, waiting for its media

using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpotCMS
{
    public sealed class ContentStore
    {
        public string Root { get; }
        public ContentStore(string root) { Root = root; }

        public string DataPath => Path.Combine(Root, "data.json");
        public string AssetsPath => Path.Combine(Root, "assets.json");
        public string ContentsDir => Path.Combine(Root, "contents");
        public string StagingDir => Path.Combine(Root, ".incoming");
        /// <summary>Holds the publish number of content brought in by hand (ContentDrop).</summary>
        public string DroppedPath => Path.Combine(Root, "dropped.txt");
        public string FilePath(AssetRecord a) => Path.Combine(ContentsDir, a.FileName);

        public ContentDoc LoadContent() => ContentDoc.Parse(Read(DataPath));
        public Dictionary<string, AssetRecord> LoadAssets() => AssetRegistry.Parse(Read(AssetsPath));

        public static string Read(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path) : ""; }
            catch (IOException) { return ""; }
        }

        /// <summary>First run only: copy the build's JSON in. Existing local files are never touched.</summary>
        public void Seed(string buildDir)
        {
            Directory.CreateDirectory(ContentsDir);
            // A manual pack or an earlier sync already provides data.json: don't mix sets.
            if (File.Exists(DataPath)) return;
            foreach (var name in new[] { "assets.json", "data.json" })
            {
                var from = Path.Combine(buildDir, name);
                if (File.Exists(from)) File.Copy(from, Path.Combine(Root, name), true);
            }
        }

        public bool Has(AssetRecord a)
        {
            var f = new FileInfo(FilePath(a));
            return f.Exists && (a.FileSize <= 0 || f.Length == a.FileSize);
        }

        public List<AssetRecord> Missing(Dictionary<string, AssetRecord> assets) =>
            assets.Values.Where(a => !Has(a)).ToList();

        /// <summary>Can the app run on what is on disk right now?</summary>
        public bool IsComplete()
        {
            var content = LoadContent();
            if (content == null) return false;
            var assets = LoadAssets();
            // No registry at all is fine for a text-only exhibit, not for one that references media.
            if (assets == null) return !File.Exists(AssetsPath) && content.ReferencedAssets().Count == 0;
            return Missing(assets).Count == 0;
        }

        /// <summary>Make the staged JSON the live set. Call only once its media is all present.</summary>
        public void Commit()
        {
            // ponytail: two renames, not one transaction. A power cut exactly between them leaves new
            // assets.json with old data.json until the next successful sync; old media is still on disk.
            Replace(Path.Combine(StagingDir, "assets.json"), AssetsPath);
            Replace(Path.Combine(StagingDir, "data.json"), DataPath);
        }

        private static void Replace(string from, string to)
        {
            if (File.Exists(to)) File.Replace(from, to, null);
            else File.Move(from, to);
        }

        /// <summary>Delete cached files the registry no longer references. Returns how many.</summary>
        public int CollectGarbage(Dictionary<string, AssetRecord> assets)
        {
            var keep = new HashSet<string>(assets.Values.Select(a => a.FileName));
            var n = 0;
            foreach (var file in Directory.GetFiles(ContentsDir))
            {
                if (keep.Contains(Path.GetFileName(file))) continue;
                try { File.Delete(file); n++; }
                catch (IOException) { /* in use; next boot gets it */ }
            }
            return n;
        }
    }
}
