// videoNode.cs — put this next to a VideoPlayer that should play a CMS video. It points the player
// at the local file; "Play On Awake" on the player means play as soon as it's set.

using System.IO;
using UnityEngine;
using UnityEngine.Video;

namespace SpotCMS
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VideoPlayer))]
    public class videoNode : contentNode
    {
        private VideoSource _placeholderSource;
        private string _placeholderUrl;
        private bool _assigned;

        public override string FieldType => "video";

        protected override void Apply(appAdmin admin, AssetRecord asset)
        {
            var player = GetComponent<VideoPlayer>();
            var path = asset != null ? admin.GetFilePath(asset.Id) : "";
            if (path.Length > 0 && !File.Exists(path)) path = "";

            if (path.Length == 0)
            {
                if (!_assigned) return;
                _assigned = false;
                player.Stop();
                player.url = _placeholderUrl;
                player.source = _placeholderSource;
                return;
            }
            // Same file (e.g. a language change on a shared video): don't restart it.
            if (_assigned && player.url == path) return;
            if (!_assigned) { _placeholderSource = player.source; _placeholderUrl = player.url; _assigned = true; }
            player.Stop();
            player.source = VideoSource.Url;
            player.url = path;
            if (player.playOnAwake && player.isActiveAndEnabled) player.Play();
        }
    }
}
