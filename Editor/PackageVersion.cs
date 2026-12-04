// PackageVersion.cs — the Set Up line that says which version of this package a project uses, and
// offers a newer tagged one. Tags are the package's releases; nothing here updates by itself.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEditor;

namespace SpotCMS
{
    public static class PackageVersion
    {
        private static Task<List<string>> _tags;    // asked once per editor session, off the main thread

        public static SetupWindow.Item Item(Action refresh)
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(PackageVersion).Assembly);
            if (info == null) return new SetupWindow.Item { Name = "Package version", Detail = "Not installed as a package." };
            if (info.source != UnityEditor.PackageManager.PackageSource.Git)
                return new SetupWindow.Item { Name = "Package version", Detail = info.version + ", used from a folder on this computer." };

            var (url, wanted) = Split(info.packageId);
            if (_tags == null)
            {
                var root = GitSync.Root; // read on the main thread
                _tags = Task.Run(() => Tags(url));
                _tags.ContinueWith(_ => EditorApplication.delayCall += () => refresh());
            }
            return Describe(info.version, url, wanted, _tags.IsCompleted ? _tags.Result : null, !_tags.IsCompleted);
        }

        public static void CheckAgain() => _tags = null;

        /// <summary>"name@url#ref" as Unity reports it, into the url and the ref ("" when following the newest).</summary>
        public static (string url, string wanted) Split(string packageId)
        {
            var source = packageId.Substring(packageId.IndexOf('@') + 1);
            var hash = source.IndexOf('#');
            return hash < 0 ? (source, "") : (source.Substring(0, hash), source.Substring(hash + 1));
        }

        /// <summary>The line for a project that takes the package from git. <paramref name="tags"/> is newest
        /// first, or null if they couldn't be read.</summary>
        public static SetupWindow.Item Describe(string installed, string url, string wanted, List<string> tags, bool checking = false)
        {
            var item = new SetupWindow.Item { Name = "Package version" };
            var state = wanted.Length == 0 ? installed + ", not fixed: Update in Package Manager takes whatever is newest." : "Fixed to " + wanted + ".";
            if (checking) { item.Detail = state + " Looking for tagged versions…"; return item; }
            if (tags == null) { item.Detail = state + " Couldn't look for tagged versions."; return item; }
            if (tags.Count == 0) { item.Detail = state + " No tagged versions yet."; return item; }

            var latest = tags[0];
            if (wanted == latest) { item.Done = true; item.Detail = "Fixed to " + latest + ", the newest version."; return item; }
            var older = Number(wanted) != null && Number(wanted) < Number(latest);
            if (older) item.Done = false;
            item.Detail = state + " Newest tagged version: " + latest + ".";
            item.Button = (wanted.Length == 0 ? "Fix to " : "Switch to ") + latest;
            item.Fix = () =>
            {
                if (EditorUtility.DisplayDialog("Package version",
                        "Use Spot CMS " + latest + " in this project?\n\nUnity reloads the package. Commit Packages/manifest.json and packages-lock.json afterwards.",
                        "Use " + latest, "Cancel"))
                    UnityEditor.PackageManager.Client.Add(url + "#" + latest);
            };
            return item;
        }

        /// <summary>The version tags of a repository, newest first; null if it can't be read.</summary>
        public static List<string> Tags(string url)
        {
            // Unity's forms of a git address ("git+https://…", "…?path=sub") aren't git's.
            var address = url.StartsWith("git+", StringComparison.Ordinal) ? url.Substring(4) : url;
            var (ok, output) = GitSync.Run("ls-remote", "--tags", address.Split('?')[0]);
            return ok ? Newest(output) : null;
        }

        public static List<string> Newest(string lsRemote) =>
            Regex.Matches(lsRemote, @"refs/tags/(v?\d+(\.\d+){1,3})(?=\s|$)").Cast<Match>().Select(m => m.Groups[1].Value)
                .Distinct().OrderByDescending(Number).ToList();

        private static Version Number(string tag) => Version.TryParse(tag.TrimStart('v'), out var v) ? v : null;
    }
}
#endif
