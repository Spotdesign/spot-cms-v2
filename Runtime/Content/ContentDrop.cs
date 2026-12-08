// ContentDrop.cs — content brought to a PC by hand: a zip exported by Spot Admin (data.json, and
// optionally assets.json + media/), or a lone data.json. Left in the "import" folder, it is taken in at
// the next start. Plain C#, no Unity; Spot Admin reads the same files with this.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace SpotCMS
{
    using Dict = Dictionary<string, object>;

    public sealed class ContentDrop : IDisposable
    {
        public const string Folder = "import";

        public Dict Data { get; private set; }
        /// <summary>Records for the files the drop knows about; empty for text only.</summary>
        public Dictionary<string, AssetRecord> Assets { get; private set; } = new Dictionary<string, AssetRecord>();
        private ZipArchive _zip;

        /// <summary>Make the import folder, saying what it is for, so people on site can see where to put things.</summary>
        public static void Prepare(string root)
        {
            try
            {
                var dir = Path.Combine(root, Folder);
                Directory.CreateDirectory(dir);
                var note = Path.Combine(dir, "READ ME.txt");
                if (!File.Exists(note)) File.WriteAllText(note, "Put an exported content zip, or an edited data.json, in this folder and restart.\r\n");
            }
            catch (Exception) { /* a read-only folder: nothing can be dropped there anyway */ }
        }

        /// <summary>The next thing waiting in <paramref name="root"/>'s import folder, or null.</summary>
        public static string Find(string root)
        {
            var dir = Path.Combine(root, Folder);
            if (!Directory.Exists(dir)) return null;
            var zip = Directory.GetFiles(dir, "*.zip").OrderBy(f => File.GetLastWriteTimeUtc(f)).FirstOrDefault();
            if (zip != null) return zip;
            var loose = Path.Combine(dir, "data.json");
            return File.Exists(loose) ? loose : null;
        }

        /// <summary>Open and check a drop for the app <paramref name="handle"/>. Throws with a reason a
        /// person on site can act on.</summary>
        public static ContentDrop Open(string path, string handle)
        {
            var drop = new ContentDrop();
            try
            {
                string data, registry = null;
                if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    drop._zip = new ZipArchive(File.OpenRead(path), ZipArchiveMode.Read);
                    data = drop.Text("data.json") ?? throw new InvalidDataException("There's no data.json in the zip.");
                    registry = drop.Text("assets.json");
                }
                else data = File.ReadAllText(path);

                var doc = ContentDoc.Parse(data) ?? throw new InvalidDataException("data.json isn't valid. Check for a missing comma, quote or bracket.");
                var other = JsonUtil.Str(doc.Raw, "handle");
                if (other.Length > 0 && handle.Length > 0 && !string.Equals(other, handle, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("This content is for \"" + other + "\", not \"" + handle + "\".");
                drop.Data = doc.Raw;
                if (registry != null)
                    drop.Assets = AssetRegistry.Parse(registry) ?? throw new InvalidDataException("assets.json in the zip is damaged.");
                return drop;
            }
            catch { drop.Dispose(); throw; }
        }

        private string Text(string name)
        {
            var entry = _zip.GetEntry(name);
            if (entry == null) return null;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8)) return reader.ReadToEnd();
        }

        private ZipArchiveEntry Media(AssetRecord a)
        {
            var entry = _zip?.GetEntry("media/" + a.FileName);
            return entry != null && (a.FileSize <= 0 || entry.Length == a.FileSize) ? entry : null;
        }

        /// <summary>Ids the content uses whose file is neither in the drop nor already in <paramref name="folder"/>.</summary>
        public List<string> Missing(ContentDoc content, Dictionary<string, AssetRecord> known, string folder) =>
            content.ReferencedAssets().Where(id =>
            {
                if (Assets.TryGetValue(id, out var brought) && Media(brought) != null) return false;
                if (!known.TryGetValue(id, out var here)) return true;
                return !File.Exists(Path.Combine(folder, here.FileName));
            }).OrderBy(id => id, StringComparer.Ordinal).ToList();

        /// <summary>Put the drop's files into <paramref name="folder"/>. Names come from checked records,
        /// never from the zip, so nothing can land elsewhere.</summary>
        public void Extract(string folder)
        {
            Directory.CreateDirectory(folder);
            foreach (var asset in Assets.Values)
            {
                var entry = Media(asset);
                var target = Path.Combine(folder, asset.FileName);
                if (entry == null || File.Exists(target) && new FileInfo(target).Length == entry.Length) continue;
                var part = target + ".part";
                using (var from = entry.Open())
                using (var to = File.Create(part)) from.CopyTo(to);
                if (File.Exists(target)) File.Delete(target);
                File.Move(part, target);
            }
        }

        public void Dispose() => _zip?.Dispose();

        /// <summary>Taken: a zip is removed (its media is now on the PC); a lone data.json is kept, renamed.</summary>
        public static void Finish(string path, DateTime now)
        {
            if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) File.Delete(path);
            else File.Move(path, Path.Combine(Path.GetDirectoryName(path),
                "data.imported-" + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".json"));
            if (File.Exists(path + ".problem.txt")) File.Delete(path + ".problem.txt");
        }

        public static void Problem(string path, string why)
        {
            try { File.WriteAllText(path + ".problem.txt", Path.GetFileName(path) + " wasn't used.\n\n" + why + "\n"); }
            catch (Exception) { /* read-only folder: the log has it */ }
        }

        // ------------------------------------------------------------ into the app's own copy

        /// <summary>Merge a drop into the app's local copy. Anything it doesn't include keeps its current
        /// value. All or nothing: throws, and changes nothing the app runs on, if a file is missing.</summary>
        public static void Take(ContentStore store, string path, string handle, DateTime now)
        {
            using (var drop = Open(path, handle))
            {
                var current = store.LoadContent();
                var known = store.LoadAssets() ?? new Dictionary<string, AssetRecord>();
                var publish = Math.Max(Number(current?.Raw), Number(drop.Data));
                var merged = ContentDoc.Overlay(current, ContentDoc.Parse(Json.Serialize(drop.Data)));
                var missing = drop.Missing(merged, known, store.ContentsDir);
                if (missing.Count > 0)
                    throw new InvalidDataException("These images or videos aren't on this PC: " + string.Join(", ", missing) +
                                                   ". Export \"text and media\" instead.");

                drop.Extract(store.ContentsDir);
                var registry = new Dict();
                foreach (var a in known.Values.Concat(drop.Assets.Values)) registry[a.Id] = a.Raw;
                merged.Raw["publish"] = publish;
                Directory.CreateDirectory(store.StagingDir);
                File.WriteAllText(Path.Combine(store.StagingDir, "assets.json"),
                    Json.Serialize(new Dict { ["format"] = 2L, ["publish"] = publish, ["assets"] = registry }));
                File.WriteAllText(Path.Combine(store.StagingDir, "data.json"), Json.Serialize(merged.Raw));
                store.Commit();
                // Only a newer publish from the source replaces this from now on.
                File.WriteAllText(store.DroppedPath, publish.ToString(CultureInfo.InvariantCulture));
            }
            Finish(path, now);
        }

        public static long Number(Dict data) =>
            long.TryParse(JsonUtil.Str(data, "publish"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }
}
