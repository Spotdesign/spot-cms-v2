// GitSync.cs — keeps GitHub in step with Unity: commits exactly the files an export wrote, pushes, and
// says what a release would be leaving behind. Never forces, never pulls, never commits anything else.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace SpotCMS
{
    using Dict = Dictionary<string, object>;

    public static class GitSync
    {
        private const string DataFile = "Assets/StreamingAssets/data.json";

        private static string _root;
        public static string Root => _root ?? (_root = Path.GetFullPath(Path.Combine(Application.dataPath, "..")));

        // ------------------------------------------------------------ what an export wrote

        /// <summary>The files an export is responsible for: its own, the open scenes that hold the node ids,
        /// the build's scene list, and the .meta files that go with them.</summary>
        public static List<string> ExportPaths()
        {
            var paths = new List<string> { DataFile, "Assets/StreamingAssets/config.json", "Assets/StreamingAssets/assets.json", "app.json", ".gitignore", "ProjectSettings/EditorBuildSettings.asset" };
            paths.AddRange(BuildScenes.Open().Where(s => s.path.StartsWith("Assets/", StringComparison.Ordinal)).Select(s => s.path));
            foreach (var path in paths.Where(p => p.StartsWith("Assets/", StringComparison.Ordinal)).ToList())
                for (var p = path; p.Length > "Assets".Length; p = p.Substring(0, p.LastIndexOf('/')))
                    paths.Add(p + ".meta");
            return paths.Distinct().ToList();
        }

        /// <summary>"CMS export: app (2 added, 1 renamed)", counted against the last commit.</summary>
        public static string ExportMessage()
        {
            var scenes = string.Join(", ", BuildScenes.Open().Select(s => s.name).Where(n => n.Length > 0));
            var (ok, before) = Run("show", "HEAD:" + DataFile);
            var path = Path.Combine(Root, DataFile);
            var changes = Changes(ok ? before : "", File.Exists(path) ? File.ReadAllText(path) : "");
            return "CMS export" + (scenes.Length > 0 ? ": " + scenes : "") + " (" + changes + ")";
        }

        /// <summary>Fields added, renamed (same id, new key) and removed between two data.json texts.</summary>
        public static string Changes(string before, string after)
        {
            var was = Fields(before);
            var now = Fields(after);
            var renamed = now.Where(n => n.Value.Length > 0 && !was.ContainsKey(n.Key) && was.ContainsValue(n.Value)).ToList();
            var added = now.Keys.Count(k => !was.ContainsKey(k)) - renamed.Count;
            var removed = was.Count(w => !now.ContainsKey(w.Key) && !(w.Value.Length > 0 && now.ContainsValue(w.Value)));
            var parts = new List<string>();
            if (added > 0) parts.Add(added + " added");
            if (renamed.Count > 0) parts.Add(renamed.Count + " renamed");
            if (removed > 0) parts.Add(removed + " removed");
            return parts.Count > 0 ? string.Join(", ", parts) : "content updated";
        }

        // "page-field" -> id
        private static Dictionary<string, string> Fields(string text)
        {
            var found = new Dictionary<string, string>();
            foreach (var page in JsonUtil.Child(JsonUtil.ParseObject(text), "pages") ?? new Dict())
                foreach (var field in JsonUtil.Child(page.Value as Dict, "fields") ?? new Dict())
                    found[page.Key + "-" + field.Key] = JsonUtil.Str(field.Value as Dict, "id");
            return found;
        }

        // ------------------------------------------------------------ git

        /// <summary>Uncommitted files (all, or among <paramref name="paths"/>). Finder's .DS_Store doesn't count.</summary>
        public static List<string> Uncommitted(IEnumerable<string> paths = null)
        {
            var args = new List<string> { "status", "--porcelain", "-z", "--untracked-files=all" };
            if (paths != null) { args.Add("--"); args.AddRange(paths); }
            var (ok, output) = Run(args.ToArray());
            if (!ok) throw new InvalidOperationException("git status failed: " + output);
            var files = new List<string>();
            var entries = output.Split('\0');
            for (var i = 0; i < entries.Length; i++)
            {
                if (entries[i].Length < 4) continue;
                files.Add(entries[i].Substring(3));
                if (entries[i][0] == 'R' || entries[i][0] == 'C') files.Add(entries[++i]); // the old name follows
            }
            return files.Where(f => Path.GetFileName(f) != ".DS_Store").ToList();
        }

        /// <summary>Commit just these files. Anything else, staged or not, is left as it is.</summary>
        public static void Commit(List<string> files, string message)
        {
            var (added, why) = Run(new[] { "add", "-A", "--" }.Concat(files).ToArray());
            if (!added) throw new InvalidOperationException("git add failed: " + why);
            var (ok, output) = Run(new[] { "commit", "-m", message, "--" }.Concat(files).ToArray());
            if (!ok) throw new InvalidOperationException("git commit failed: " + output);
        }

        /// <summary>"" when GitHub's branch is exactly the last commit here; otherwise what's wrong.</summary>
        public static string Unpushed(string token)
        {
            var (_, branch) = Run("rev-parse", "--abbrev-ref", "HEAD");
            var (_, head) = Run("rev-parse", "HEAD");
            var (ok, remote) = Run(Auth(token), "ls-remote", "origin", "refs/heads/" + branch.Trim());
            if (!ok) return "GitHub couldn't be reached: " + remote.Trim();
            var there = remote.Split('\t')[0].Trim();
            if (there == head.Trim()) return "";
            if (there.Length == 0) return "The branch \"" + branch.Trim() + "\" isn't on GitHub yet.";
            return Run("merge-base", "--is-ancestor", there, "HEAD").ok
                ? "Your latest commits aren't on GitHub yet."
                : "GitHub has commits this computer doesn't: pull in GitHub Desktop first.";
        }

        /// <summary>Push the current branch (with any earlier unpushed commits). Returns "" or why not.</summary>
        public static string Push(string token)
        {
            var (ok, output) = Run(Auth(token), "push", "origin", "HEAD");
            return ok ? "" : output.Trim();
        }

        // The release token signs GitHub requests for this one command, so it works whatever account git
        // itself is signed in to. Passed in the environment: never on a command line or in a file.
        private static Dictionary<string, string> Auth(string token)
        {
            var (_, url) = Run("remote", "get-url", "origin");
            if (string.IsNullOrEmpty(token) || !url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) return null;
            return new Dictionary<string, string>
            {
                ["GIT_CONFIG_COUNT"] = "2",
                ["GIT_CONFIG_KEY_0"] = "credential.helper", ["GIT_CONFIG_VALUE_0"] = "",
                ["GIT_CONFIG_KEY_1"] = "http.https://github.com/.extraheader",
                ["GIT_CONFIG_VALUE_1"] = "AUTHORIZATION: basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes("x-access-token:" + token)),
            };
        }

        public static (bool ok, string output) Run(params string[] args) => Run(null, args);

        private static (bool ok, string output) Run(Dictionary<string, string> environment, params string[] args)
        {
            try
            {
                var info = new ProcessStartInfo("git", string.Join(" ", new[] { "-c", "core.quotepath=false" }.Concat(args).Select(Quote)))
                {
                    WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                };
                info.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0"; // fail rather than wait for a password
                if (environment != null) foreach (var kv in environment) info.EnvironmentVariables[kv.Key] = kv.Value;
                using (var process = Process.Start(info))
                {
                    var errors = process.StandardError.ReadToEndAsync();
                    var output = process.StandardOutput.ReadToEndAsync();
                    if (!process.WaitForExit(120000)) { process.Kill(); return (false, "git took too long."); }
                    return process.ExitCode == 0 ? (true, output.Result.TrimEnd('\n')) : (false, errors.Result + output.Result);
                }
            }
            catch (Exception e) { return (false, "git couldn't be run: " + e.Message); }
        }

        private static string Quote(string arg) => "\"" + arg.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        // ------------------------------------------------------------ everything, for a release

        private const long GitHubFileLimit = 100L * 1024 * 1024;

        /// <summary>Why everything shouldn't be committed as it stands; "" if it can be.</summary>
        public static string Blockers(List<string> files, string token)
        {
            var (ok, conflicts) = Run("diff", "--name-only", "--diff-filter=U");
            if (!ok) return "git couldn't be read: " + conflicts.Trim();
            if (conflicts.Trim().Length > 0) return "These files have merge conflicts to sort out first:\n" + conflicts.Trim();
            var big = files.Where(f => File.Exists(Path.Combine(Root, f)) && new FileInfo(Path.Combine(Root, f)).Length > GitHubFileLimit).ToList();
            if (big.Count > 0) return "GitHub won't take files over 100 MB. Move these out of the project, or add them to .gitignore:\n" + string.Join("\n", big.Take(10));
            var behind = Unpushed(token);
            return behind.StartsWith("GitHub has commits", StringComparison.Ordinal) || behind.StartsWith("GitHub couldn't", StringComparison.Ordinal) ? behind : "";
        }

        /// <summary>Commit every change in the project (except Finder's .DS_Store; .gitignore applies as usual).</summary>
        public static void CommitAll(string message)
        {
            var (added, why) = Run("add", "-A", "--", ".", ":(exclude,glob)**/.DS_Store");
            if (!added) throw new InvalidOperationException("git add failed: " + why);
            var (ok, output) = Run("commit", "-m", message);
            if (!ok) throw new InvalidOperationException("git commit failed: " + output);
        }

        /// <summary>A numbered release is built from what's on this computer, so it all goes to GitHub first:
        /// ask once, commit everything and push. False if the release shouldn't go ahead.</summary>
        public static bool CommitAllForRelease(string message, string token)
        {
            if (Application.isBatchMode) return true; // nobody to ask: the release check still applies
            try
            {
                AssetDatabase.SaveAssets();
                var files = Uncommitted();
                var behind = files.Count == 0 ? Unpushed(token) : "";
                if (files.Count == 0 && behind.Length == 0) return true;
                var blocked = Blockers(files, token);
                if (blocked.Length > 0) { EditorUtility.DisplayDialog("Not released", blocked, "OK"); Debug.LogWarning("[CMS] " + blocked); return false; }
                var ask = files.Count > 0
                    ? "So the release matches GitHub, everything changed in this project is committed as \"" + message + "\" and pushed:\n\n"
                      + string.Join("\n", files.Take(25)) + (files.Count > 25 ? "\n… and " + (files.Count - 25) + " more" : "")
                    : behind + "\n\nPush them now?";
                if (!EditorUtility.DisplayDialog("Commit and push everything?", ask, files.Count > 0 ? "Commit, push and release" : "Push and release", "Cancel")) return false;
                if (files.Count > 0) CommitAll(message);
                var problem = Push(token);
                if (problem.Length == 0) { Debug.Log("[CMS] Committed and pushed: " + message); return true; }
                EditorUtility.DisplayDialog("Not released", (files.Count > 0 ? "The commit is saved on this computer, but " : "") + "the push failed. Pull and push in GitHub Desktop, then release again.\n\n" + problem, "OK");
                return false;
            }
            catch (Exception e)
            {
                Debug.LogError("[CMS] " + e.Message);
                EditorUtility.DisplayDialog("Not released", e.Message, "OK");
                return false;
            }
        }

        // ------------------------------------------------------------ asking

        /// <summary>Ask, then commit these files and push. Says what happened; never throws.</summary>
        public static void OfferCommitAndPush(string message)
        {
            if (Application.isBatchMode) return;
            try
            {
                AssetDatabase.SaveAssets(); // the build's scene list reaches disk
                if (!Run("rev-parse", "--git-dir").ok) { Debug.LogWarning("[CMS] Not a git checkout, so nothing was committed."); return; }
                var files = Uncommitted(ExportPaths());
                var token = BuildPublishWindow.ReadToken();
                var behind = files.Count == 0 ? Unpushed(token) : "";
                if (files.Count == 0 && behind.Length == 0) { Debug.Log("[CMS] Nothing to commit: GitHub is up to date with this export."); return; }
                var ask = files.Count > 0
                    ? "\"" + message + "\"\n\n" + string.Join("\n", files.Take(20)) + (files.Count > 20 ? "\n… and " + (files.Count - 20) + " more" : "")
                      + "\n\nOnly these files are committed. Earlier commits not yet on GitHub go up too."
                    : behind + "\n\nPush now?";
                if (!EditorUtility.DisplayDialog("Commit and push this export?", ask, files.Count > 0 ? "Commit and push" : "Push", "Not now")) return;
                if (files.Count > 0) Commit(files, message);
                var problem = Push(token);
                if (problem.Length == 0) Debug.Log("[CMS] Committed and pushed: " + message);
                else EditorUtility.DisplayDialog("Not pushed",
                    (files.Count > 0 ? "The commit is saved on this computer. " : "") + "Pull and push in GitHub Desktop.\n\n" + problem, "OK");
            }
            catch (Exception e)
            {
                Debug.LogError("[CMS] " + e.Message);
                EditorUtility.DisplayDialog("Commit and push", e.Message, "OK");
            }
        }
    }
}
#endif
