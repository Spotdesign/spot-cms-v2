// BootSync.cs — one sync pass (spec §5): fetch JSON into staging → download missing media →
// commit → collect garbage. Nothing the app is running on changes unless every step succeeds.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace SpotCMS
{
    public enum BootState { Idle, Seeding, SyncingContent, SyncingMedia, Loading, Ready, OfflineReady, Failed }

    public struct SyncProgress
    {
        public long bytesDone, bytesTotal;   // over the files that were missing this pass
        public int filesDone, filesTotal;
        public string currentFile;
        public float Fraction => bytesTotal > 0 ? Mathf.Clamp01((float)((double)bytesDone / bytesTotal))
            : filesTotal > 0 ? (float)filesDone / filesTotal : 0f;
    }

    internal sealed class BootSync
    {
        private readonly ContentStore _store;
        private readonly BootConfig _config;
        private readonly Action<BootState> _state;
        private readonly Action<SyncProgress> _progress;

        public bool Synced { get; private set; }
        public string Error { get; private set; }

        public BootSync(ContentStore store, BootConfig config, Action<BootState> state, Action<SyncProgress> progress)
        {
            _store = store; _config = config; _state = state; _progress = progress;
        }

        /// <summary>Runs the pass; any exception (disk full, locked file) becomes Error.</summary>
        public IEnumerator Run()
        {
            var steps = Steps();
            while (true)
            {
                try { if (!steps.MoveNext()) yield break; }
                catch (Exception e) { Error = e.Message; yield break; }
                yield return steps.Current;
            }
        }

        private IEnumerator Steps()
        {
            if (_config.IsLocalOnly) yield break;
            if (_config.delay > 0) yield return new WaitForSecondsRealtime(_config.delay);

            // ---- content
            _state(BootState.SyncingContent);
            if (Directory.Exists(_store.StagingDir)) Directory.Delete(_store.StagingDir, true);
            Directory.CreateDirectory(_store.StagingDir);

            Dictionary<string, AssetRecord> assets = null;
            var names = new[] { "data.json", "assets.json" };
            var texts = new string[2];
            for (var attempt = 1; ; attempt++)
            {
                for (var i = 0; i < names.Length; i++)
                {
                    var url = _config.ContentFileUrl(names[i]);
                    using (var request = UnityWebRequest.Get(url))
                    {
                        request.timeout = _config.timeout;
                        yield return request.SendWebRequest();
                        if (request.result != UnityWebRequest.Result.Success) { Error = url + ": " + request.error; yield break; }
                        texts[i] = request.downloadHandler.text;
                    }
                    var valid = i == 0 ? ContentDoc.Parse(texts[i]) != null : (assets = AssetRegistry.Parse(texts[i])) != null;
                    if (!valid) { Error = url + ": not a valid v2 " + names[i]; yield break; }
                }
                if (AssetRegistry.SamePublish(texts[0], texts[1])) break;
                // Caught a publish half-way: give it a moment and fetch the pair once more.
                if (attempt == 2) { Error = "data.json and assets.json come from different publishes."; yield break; }
                yield return new WaitForSecondsRealtime(2f);
            }
            // Content brought in by hand stays until the source publishes something newer.
            var dropped = ContentStore.Read(_store.DroppedPath);
            if (long.TryParse(dropped, out var held) && ContentDrop.Number(JsonUtil.ParseObject(texts[0])) <= held)
            {
                Synced = true;
                yield break;
            }
            for (var i = 0; i < names.Length; i++) File.WriteAllText(Path.Combine(_store.StagingDir, names[i]), texts[i]);

            // ---- media
            _state(BootState.SyncingMedia);
            var missing = _store.Missing(assets);
            var progress = new SyncProgress { filesTotal = missing.Count, bytesTotal = missing.Sum(a => a.FileSize) };
            _progress(progress);
            long completed = 0;

            // ponytail: one file at a time. Download a few in parallel if first runs prove too slow.
            foreach (var asset in missing)
            {
                var url = _config.MediaUrl(asset);
                var target = _store.FilePath(asset);
                var part = target + ".part";
                progress.currentFile = asset.FileName;
                string failure = null;

                using (var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET))
                {
                    // Straight to disk: videos never pass through memory.
                    request.downloadHandler = new DownloadHandlerFile(part) { removeFileOnAbort = true };
                    var operation = request.SendWebRequest();
                    ulong seen = 0;
                    var lastData = Time.realtimeSinceStartup;
                    while (!operation.isDone)
                    {
                        // No overall timeout (big files take as long as they take), only a stall limit.
                        if (request.downloadedBytes != seen) { seen = request.downloadedBytes; lastData = Time.realtimeSinceStartup; }
                        else if (Time.realtimeSinceStartup - lastData > _config.stallTimeout) request.Abort();
                        progress.bytesDone = completed + Math.Min((long)seen, asset.FileSize);
                        _progress(progress);
                        yield return null;
                    }
                    if (request.result != UnityWebRequest.Result.Success) failure = request.error;
                }

                if (failure == null)
                {
                    var length = new FileInfo(part).Length;
                    if (asset.FileSize > 0 && length != asset.FileSize) failure = "got " + length + " bytes, expected " + asset.FileSize;
                }
                if (failure != null)
                {
                    if (File.Exists(part)) File.Delete(part);
                    Error = url + ": " + failure;
                    yield break;
                }
                if (File.Exists(target)) File.Delete(target);
                File.Move(part, target);

                completed += asset.FileSize;
                progress.bytesDone = completed;
                progress.filesDone++;
                _progress(progress);
            }

            // ---- swap in, then clean up
            _store.Commit();
            File.Delete(_store.DroppedPath);
            _store.CollectGarbage(assets);
            Synced = true;
        }
    }
}
