// AssetRegistry.cs — assets.json (spec §2). Plain C#, no Unity.
//
//   { "format": 2, "assets": { "a1b2c3": { "id", "updated", "ext", "kind", "fileSize", "caption", ... } } }

using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SpotCMS
{
    using Dict = Dictionary<string, object>;

    public sealed class AssetRecord
    {
        public string Id { get; internal set; }
        public long Updated { get; internal set; }
        public string Ext { get; internal set; }
        public string Kind { get; internal set; }
        public long FileSize { get; internal set; }
        /// <summary>The whole record, including any custom keys.</summary>
        public Dict Raw { get; internal set; }

        /// <summary>Local name and remote name are the same: "{id}-{updated}{ext}".</summary>
        public string FileName => Id + "-" + Updated.ToString(CultureInfo.InvariantCulture) + Ext;

        public string Caption(string lang, string defaultLang) =>
            Raw.TryGetValue("caption", out var c) ? JsonUtil.Localised(c, lang, defaultLang) : "";
    }

    public static class AssetRegistry
    {
        // Ids and extensions become file names, so nothing that could leave contents/ gets through.
        private static readonly Regex SafeId = new Regex(@"^[A-Za-z0-9_-]+\z");
        private static readonly Regex SafeExt = new Regex(@"^\.[A-Za-z0-9]+\z");

        /// <summary>A publish writes the same "publish" number into data.json and assets.json. Differing
        /// numbers mean the two were fetched either side of a publish. Hand-written files have neither.</summary>
        public static bool SamePublish(string dataText, string assetsText) =>
            JsonUtil.Str(JsonUtil.ParseObject(dataText), "publish") == JsonUtil.Str(JsonUtil.ParseObject(assetsText), "publish");

        /// <summary>Null if the text isn't a valid registry. One bad record rejects the whole file,
        /// so a broken publish can never half-apply.</summary>
        public static Dictionary<string, AssetRecord> Parse(string text)
        {
            var root = JsonUtil.ParseObject(text);
            var assets = JsonUtil.Child(root, "assets");
            if (assets == null || JsonUtil.Str(root, "format") != "2") return null;

            var result = new Dictionary<string, AssetRecord>();
            foreach (var kv in assets)
            {
                var d = kv.Value as Dict;
                var ext = JsonUtil.Str(d, "ext");
                if (d == null || !SafeId.IsMatch(kv.Key) || JsonUtil.Str(d, "id") != kv.Key || !SafeExt.IsMatch(ext) ||
                    !long.TryParse(JsonUtil.Str(d, "updated"), NumberStyles.None, CultureInfo.InvariantCulture, out var updated))
                    return null;
                long.TryParse(JsonUtil.Str(d, "fileSize"), NumberStyles.None, CultureInfo.InvariantCulture, out var size);
                result[kv.Key] = new AssetRecord
                {
                    Id = kv.Key, Updated = updated, Ext = ext, Kind = JsonUtil.Str(d, "kind"), FileSize = size, Raw = d,
                };
            }
            return result;
        }
    }
}
