// ContentDoc.cs — read model over a v2 data.json (spec §2). Plain C#, no Unity.
//
//   { "format": 2, "defaultLanguage": "en", "languages": [...], "settings": {...},
//     "pages": { "Attract": { "fields": { "Title": { "type": "text", "items": [ { "name"?, "value" } ] } } } } }
//
// A collection field's items are inline pages: { "name"?, "fields": {...} }; the field also keeps a
// "template" ({ fieldName: { "type" } }) so an empty list still knows the child shape.
//
// Lookups never return null: a missing page/field/item reads as empty text.

using System.Collections.Generic;

namespace SpotCMS
{
    using Dict = Dictionary<string, object>;
    using List = List<object>;

    public static class JsonUtil
    {
        public static Dict Obj(object o) => o as Dict;
        public static Dict Child(Dict d, string key) => d != null && d.TryGetValue(key, out var v) ? v as Dict : null;
        public static List Array(Dict d, string key) => d != null && d.TryGetValue(key, out var v) ? v as List : null;
        public static string Str(Dict d, string key) => d != null && d.TryGetValue(key, out var v) && v != null
            ? System.Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : "";

        /// <summary>Parse a JSON object, or null if the text isn't one (truncated, HTML error page...).</summary>
        public static Dict ParseObject(string text)
        {
            try { return Json.Deserialize(text) as Dict; }
            catch { return null; }
        }

        /// <summary>A plain string, or a { lang: string } map resolved current → default.</summary>
        public static string Localised(object value, string lang, string defaultLang)
        {
            if (value is string s) return s;
            if (!(value is Dict map)) return "";
            var v = Str(map, lang);
            return v.Length > 0 ? v : Str(map, defaultLang);
        }
    }

    public sealed class ContentDoc
    {
        public const int Format = 2;

        public Dict Raw { get; }
        public string Lang { get; set; }
        public string DefaultLang { get; }

        private ContentDoc(Dict raw)
        {
            Raw = raw;
            var def = JsonUtil.Str(raw, "defaultLanguage");
            DefaultLang = def.Length > 0 ? def : "en";
            Lang = DefaultLang;
        }

        /// <summary>Null unless the text is a v2 content document.</summary>
        public static ContentDoc Parse(string text)
        {
            var raw = JsonUtil.ParseObject(text);
            return raw != null && JsonUtil.Str(raw, "format") == "2" && JsonUtil.Child(raw, "pages") != null
                ? new ContentDoc(raw) : null;
        }

        public static ContentDoc Empty() => new ContentDoc(new Dict { ["format"] = 2L, ["pages"] = new Dict() });

        public Dict Settings => JsonUtil.Child(Raw, "settings") ?? new Dict();

        public ContentPage Page(string handle) =>
            new ContentPage(this, JsonUtil.Child(JsonUtil.Child(Raw, "pages"), handle ?? ""));

        /// <summary>Field by "Page-Field" key.</summary>
        public ContentField Field(string key)
        {
            var dash = key?.IndexOf('-') ?? -1;
            return dash < 0 ? new ContentField(this, null)
                : Page(key.Substring(0, dash)).Field(key.Substring(dash + 1));
        }

        /// <summary>Every asset id referenced by image/video fields, at any depth.</summary>
        public HashSet<string> ReferencedAssets()
        {
            var ids = new HashSet<string>();
            foreach (var page in (JsonUtil.Child(Raw, "pages") ?? new Dict()).Values) CollectAssets(page as Dict, ids);
            return ids;
        }

        private static void CollectAssets(Dict page, HashSet<string> ids)
        {
            foreach (var o in (JsonUtil.Child(page, "fields") ?? new Dict()).Values)
            {
                var field = o as Dict;
                var type = JsonUtil.Str(field, "type");
                foreach (var i in JsonUtil.Array(field, "items") ?? new List())
                {
                    var item = i as Dict;
                    if (item == null) continue;
                    if (type == "collection") { CollectAssets(item, ids); continue; }
                    if (type != "image" && type != "video") continue;
                    item.TryGetValue("value", out var v);
                    if (v is string s && s.Length > 0) ids.Add(s);
                    else if (v is Dict map)
                        foreach (var l in map.Values) if (l is string ls && ls.Length > 0) ids.Add(ls);
                }
            }
        }

        /// <summary>
        /// "Unity owns structure; the CMS owns content." Returns the synced document, renamed fields
        /// matched by id, with anything
        /// the build knows about and the CMS doesn't yet (new page / field / setting) filled in from
        /// the build's seed values, and fields whose type Unity has changed replaced by the build's.
        /// Mutates and returns <paramref name="synced"/>.
        /// </summary>
        public static ContentDoc Overlay(ContentDoc build, ContentDoc synced)
        {
            if (build == null) return synced;
            if (synced == null) return build;

            foreach (var key in new[] { "defaultLanguage", "languages" })
                if (!synced.Raw.ContainsKey(key) && build.Raw.TryGetValue(key, out var v)) synced.Raw[key] = v;

            var settings = JsonUtil.Child(synced.Raw, "settings");
            if (settings == null) synced.Raw["settings"] = settings = new Dict();
            foreach (var kv in build.Settings)
                if (!settings.ContainsKey(kv.Key)) settings[kv.Key] = kv.Value;

            IdMatch.Apply(build.Raw, synced.Raw); // renamed in Unity: bring the content along first

            var pages = JsonUtil.Child(synced.Raw, "pages");
            foreach (var bp in JsonUtil.Child(build.Raw, "pages") ?? new Dict())
            {
                var page = JsonUtil.Child(pages, bp.Key);
                if (page == null) { pages[bp.Key] = bp.Value; continue; }
                var fields = JsonUtil.Child(page, "fields");
                if (fields == null) page["fields"] = fields = new Dict();
                foreach (var bf in JsonUtil.Child(bp.Value as Dict, "fields") ?? new Dict())
                {
                    var field = JsonUtil.Child(fields, bf.Key);
                    var built = bf.Value as Dict;
                    if (field == null || JsonUtil.Str(field, "type") != JsonUtil.Str(built, "type"))
                        fields[bf.Key] = bf.Value;
                    else if (built != null && built.TryGetValue("template", out var t))
                        field["template"] = t;
                }
            }
            return new ContentDoc(synced.Raw);
        }
    }

    /// <summary>A page, or one entry of a collection (same shape).</summary>
    public readonly struct ContentPage
    {
        private readonly ContentDoc _doc;
        private readonly Dict _raw;
        public ContentPage(ContentDoc doc, Dict raw) { _doc = doc; _raw = raw; }
        public bool Exists => _raw != null;
        public string Name => JsonUtil.Str(_raw, "name");
        public ContentField Field(string name) =>
            new ContentField(_doc, JsonUtil.Child(JsonUtil.Child(_raw, "fields"), name ?? ""));
    }

    public readonly struct ContentField
    {
        private readonly ContentDoc _doc;
        private readonly Dict _raw;
        public ContentField(ContentDoc doc, Dict raw) { _doc = doc; _raw = raw; }
        public bool Exists => _raw != null;
        public string Type => JsonUtil.Str(_raw, "type");
        public int Count => JsonUtil.Array(_raw, "items")?.Count ?? 0;

        /// <summary>Item by position; 0 is the default.</summary>
        public ContentItem Item(int index = 0)
        {
            var items = JsonUtil.Array(_raw, "items");
            return new ContentItem(_doc, items != null && index >= 0 && index < items.Count ? items[index] as Dict : null);
        }

        /// <summary>Item by name/handle.</summary>
        public ContentItem Item(string name)
        {
            foreach (var o in JsonUtil.Array(_raw, "items") ?? new List())
                if (o is Dict d && JsonUtil.Str(d, "name") == name) return new ContentItem(_doc, d);
            return new ContentItem(_doc, null);
        }
    }

    public readonly struct ContentItem
    {
        private readonly ContentDoc _doc;
        private readonly Dict _raw;
        public ContentItem(ContentDoc doc, Dict raw) { _doc = doc; _raw = raw; }
        public bool Exists => _raw != null;
        /// <summary>The handle scripts use.</summary>
        public string Name => JsonUtil.Str(_raw, "name");
        /// <summary>What editors called it; the handle if they didn't.</summary>
        public string Label => JsonUtil.Str(_raw, "label").Length > 0 ? JsonUtil.Str(_raw, "label") : Name;

        /// <summary>Text, asset id or page handle for the current language.</summary>
        public string Value => _raw != null && _raw.TryGetValue("value", out var v)
            ? JsonUtil.Localised(v, _doc.Lang, _doc.DefaultLang) : "";

        /// <summary>This item as a collection entry.</summary>
        public ContentPage Page => new ContentPage(_doc, _raw);
        public ContentField Field(string name) => Page.Field(name);
    }
}
