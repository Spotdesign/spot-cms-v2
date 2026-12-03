// RuntimeLog.cs — warnings and errors from a built app, one JSON object per line, in
// persistentDataPath/spot-log.jsonl. Spot Admin sends them on, so problems on a screen can be seen
// remotely. Nothing to add or call: Debug.LogWarning / LogError and exceptions are picked up.

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SpotCMS
{
    public static class RuntimeLog
    {
        private const int MaxPerRun = 500;          // an error every frame mustn't fill the disk
        private const long MaxBytes = 1000000;
        private static readonly object Gate = new object();
        private static string _path, _last;
        private static int _written;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Start()
        {
            if (Application.isEditor) return;
            _path = Path.Combine(Application.persistentDataPath, "spot-log.jsonl");
            try { if (File.Exists(_path) && new FileInfo(_path).Length > MaxBytes) File.Delete(_path); }
            catch (Exception) { }
            Application.logMessageReceivedThreaded += Write;
        }

        private static void Write(string message, string stack, LogType type)
        {
            if (type == LogType.Log) return;
            lock (Gate)
            {
                if (_written >= MaxPerRun || message == _last) return;
                _last = message;
                _written++;
                try { File.AppendAllText(_path, Line(message, stack, type, DateTimeOffset.UtcNow.ToUnixTimeSeconds()) + "\n"); }
                catch (Exception) { /* logging must never break the exhibit */ }
            }
        }

        public static string Line(string message, string stack, LogType type, long at)
        {
            if (type != LogType.Warning && !string.IsNullOrEmpty(stack))
            {
                var lines = stack.Split('\n');
                message += "\n" + string.Join("\n", lines, 0, Math.Min(6, lines.Length)).TrimEnd();
            }
            if (message.Length > 1500) message = message.Substring(0, 1500);
            var level = type == LogType.Warning ? "warning" : type == LogType.Exception ? "crash" : "error";
            // The serialiser indents with real newlines; text newlines are escaped, so removing them is safe.
            return Json.Serialize(new Dictionary<string, object> { ["at"] = at, ["level"] = level, ["message"] = message }).Replace("\n", "");
        }
    }
}
