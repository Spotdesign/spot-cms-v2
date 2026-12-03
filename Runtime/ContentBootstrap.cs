// ContentBootstrap.cs — where things live on this machine.
//
//   StreamingAssets/        data.json (+ assets.json, config.json) shipped in the build: seed only.
//   persistentDataPath/     the local copy the app runs on. Updates never touch it.
//   config.json             beside the build (project root in the editor): the sync source.
//
// NOTE: reads StreamingAssets with File.ReadAllText (Windows/macOS/Linux standalone).

using System;
using System.IO;
using UnityEngine;

namespace SpotCMS
{
    public static class ContentBootstrap
    {
        public static string BuildDir => Application.streamingAssetsPath;
        public static string LiveDir => Application.persistentDataPath;

        public static string ConfigDir => Path.GetFullPath(Path.Combine(
            Application.dataPath, Application.platform == RuntimePlatform.OSXPlayer ? "../.." : ".."));
        public static string ConfigPath => Path.Combine(ConfigDir, "config.json");

        /// <summary>Read config.json, writing it from the build's default on first run.</summary>
        public static BootConfig LoadConfig()
        {
            var text = ContentStore.Read(ConfigPath);
            if (!File.Exists(ConfigPath))
            {
                text = ContentStore.Read(Path.Combine(BuildDir, "config.json"));
                if (text.Length == 0) text = new BootConfig().ToJson();
                try { File.WriteAllText(ConfigPath, text); }
                catch (Exception e) { Debug.LogWarning("[CMS] Couldn't write " + ConfigPath + ": " + e.Message); }
            }
            else if (JsonUtil.ParseObject(text) == null)
                Debug.LogError("[CMS] " + ConfigPath + " isn't valid JSON; running on local content only.");
            return BootConfig.Parse(text, ConfigDir);
        }
    }
}
