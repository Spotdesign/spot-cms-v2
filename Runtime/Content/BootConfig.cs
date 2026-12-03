// BootConfig.cs — config.json beside the build (spec §4): where content and media come from.
// Plain C#, no Unity.

using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace SpotCMS
{
    public sealed class BootConfig
    {
        /// <summary>Where published content lives unless a project says otherwise. Export Content writes it
        /// into a config with no address; use "mode": "local" to run without a server.</summary>
        public const string DefaultContentUrl = "https://cms.spotd.uk/content";

        public string contentUrl = "";
        public string mediaBaseUrl = "";   // empty = same as contentUrl
        public string handle = "";
        public string apiKey = "";         // not sent in Phase 1 (static files)
        public float delay = 0f;           // seconds before syncing
        public string mode = "auto";       // auto | local
        public int timeout = 10;           // seconds to fetch each JSON file
        public int stallTimeout = 30;      // seconds a media download may go without receiving anything

        /// <summary>Directory that relative local-folder sources resolve against.</summary>
        public string baseDir = "";

        public bool IsLocalOnly => mode == "local" || contentUrl.Length == 0 || handle.Length == 0;

        public static BootConfig Parse(string text, string baseDir)
        {
            var c = new BootConfig { baseDir = baseDir };
            var d = JsonUtil.ParseObject(text);
            if (d == null) return c;
            string S(string key, string fallback) => d.ContainsKey(key) ? JsonUtil.Str(d, key).Trim() : fallback;
            float F(string key, float fallback) =>
                float.TryParse(JsonUtil.Str(d, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : fallback;
            c.contentUrl = S("contentUrl", c.contentUrl);
            c.mediaBaseUrl = S("mediaBaseUrl", c.mediaBaseUrl);
            c.handle = S("handle", c.handle);
            c.apiKey = S("apiKey", c.apiKey);
            c.mode = S("mode", c.mode).ToLowerInvariant();
            c.delay = Math.Max(0, F("delay", c.delay));
            c.timeout = (int)Math.Max(1, F("timeout", c.timeout));
            c.stallTimeout = (int)Math.Max(1, F("stallTimeout", c.stallTimeout));
            return c;
        }

        public string ToJson() => Json.Serialize(new System.Collections.Generic.Dictionary<string, object>
        {
            ["contentUrl"] = contentUrl, ["mediaBaseUrl"] = mediaBaseUrl, ["handle"] = handle, ["apiKey"] = apiKey,
            ["delay"] = delay, ["mode"] = mode, ["timeout"] = timeout, ["stallTimeout"] = stallTimeout,
        });

        /// <summary>Owner and repo of the GitHub "origin" remote in the text of a .git/config; empty if none.
        /// The app handle is the repo name, lowercased (see HandleFor).</summary>
        public static (string owner, string repo) GitHubOrigin(string gitConfig)
        {
            var m = Regex.Match(gitConfig ?? "",
                @"\[remote ""origin""\][^\[]*?\burl\s*=\s*\S*github\.com[^:/\s]*[:/]+(?:\d+/)?([^/\s]+)/([^/\s]+?)(?:\.git)?/?\s*$",
                RegexOptions.Multiline | RegexOptions.IgnoreCase);
            return m.Success ? (m.Groups[1].Value, m.Groups[2].Value) : ("", "");
        }

        /// <summary>The one identity of an app: content folder, database record, releases.</summary>
        public static string HandleFor(string repo) => (repo ?? "").ToLowerInvariant();

        /// <summary>&lt;contentUrl&gt;/&lt;handle&gt;/data.json</summary>
        public string ContentFileUrl(string file) => Url(contentUrl, file);

        /// <summary>&lt;mediaBaseUrl&gt;/&lt;handle&gt;/media/{id}-{updated}{ext}</summary>
        public string MediaUrl(AssetRecord a) =>
            Url(mediaBaseUrl.Length > 0 ? mediaBaseUrl : contentUrl, "media", a.FileName);

        // A base is either a URL or a local folder (absolute, or relative to config.json).
        private string Url(string root, params string[] parts)
        {
            if (!root.Contains("://"))
                root = new Uri(Path.GetFullPath(Path.Combine(baseDir, root))).AbsoluteUri;
            var url = root.TrimEnd('/') + "/" + Uri.EscapeDataString(handle);
            foreach (var p in parts) url += "/" + Uri.EscapeDataString(p);
            return url;
        }
    }
}
