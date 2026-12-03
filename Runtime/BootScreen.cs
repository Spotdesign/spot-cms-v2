// BootScreen.cs — drop-in "please wait" screen: a view of appAdmin's boot state, nothing more.
// Add it to its own empty GameObject and it builds a full-screen overlay; or assign your own UI.
// Hidden once content is Ready, shown again if you reboot. On failure it says what to do.

using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SpotCMS
{
    public class BootScreen : MonoBehaviour
    {
        [Header("Your own UI (leave empty for the built-in overlay)")]
        [Tooltip("Shown while booting, hidden when Ready. Must not be this GameObject.")]
        public GameObject root;
        public TMP_Text status;
        [Tooltip("Progress fill: its horizontal anchors are driven from 0 to 1.")]
        public RectTransform bar;

        [Header("Look and wording")]
        public Color background = new Color(0.07f, 0.07f, 0.09f);
        public Color accent = new Color(0.9f, 0.34f, 0.25f);
        [TextArea] public string failedMessage = "No content on this machine.\nConnect to the network or install the content pack.";

        private GameObject _track; // built-in overlay only

        void Awake()
        {
            if (root == null && status == null && bar == null) Build();
        }

        void Update()
        {
            var admin = appAdmin.instance;
            if (admin == null) return;

            var show = !admin.IsReady;
            if (root != null && root != gameObject && root.activeSelf != show) root.SetActive(show);
            if (!show) return;

            var failed = admin.State == BootState.Failed;
            var progress = admin.CurrentProgress;
            if (status != null)
                status.text = failed ? failedMessage + "\n\n<size=55%>" + admin.Error : Describe(admin.State, progress);

            if (bar == null) return;
            var barObject = _track != null ? _track : bar.gameObject;
            if (barObject.activeSelf == failed) barObject.SetActive(!failed);
            if (admin.State == BootState.SyncingMedia && progress.filesTotal > 0)
                SetBar(0f, progress.Fraction);
            else
            {
                var from = Mathf.PingPong(Time.unscaledTime * 0.6f, 0.75f); // unknown length: keep moving
                SetBar(from, from + 0.25f);
            }
        }

        private void SetBar(float from, float to)
        {
            bar.anchorMin = new Vector2(from, bar.anchorMin.y);
            bar.anchorMax = new Vector2(to, bar.anchorMax.y);
        }

        private static string Describe(BootState state, SyncProgress p)
        {
            if (state == BootState.SyncingContent) return "Checking for new content…";
            if (state != BootState.SyncingMedia || p.filesTotal == 0) return "Loading…";
            return p.bytesTotal > 0
                ? "Downloading " + Size(p.bytesDone) + " of " + Size(p.bytesTotal) + "…"
                : "Downloading file " + Mathf.Min(p.filesDone + 1, p.filesTotal) + " of " + p.filesTotal + "…";
        }

        private static string Size(long bytes) =>
            bytes >= 1L << 30 ? (bytes / (double)(1L << 30)).ToString("0.0") + " GB"
            : bytes >= 1L << 20 ? (bytes / (double)(1L << 20)).ToString("0") + " MB"
            : System.Math.Ceiling(bytes / 1024.0).ToString("0") + " KB";

        private void Build()
        {
            root = new GameObject("BootScreen canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            Box("Background", root.transform, background, Vector2.zero, Vector2.one);

            var text = new GameObject("Status", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            Place(text.rectTransform, root.transform, new Vector2(0.1f, 0.5f), new Vector2(0.9f, 0.8f));
            text.alignment = TextAlignmentOptions.Bottom;
            text.fontSize = 40;
            text.color = Color.white;
            status = text;

            var track = Box("Track", root.transform, new Color(1, 1, 1, 0.15f), new Vector2(0.3f, 0.45f), new Vector2(0.7f, 0.458f));
            _track = track.gameObject;
            bar = Box("Fill", track, accent, Vector2.zero, new Vector2(0, 1));
        }

        private static RectTransform Box(string name, Transform parent, Color color, Vector2 min, Vector2 max)
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            image.color = color;
            Place(image.rectTransform, parent, min, max);
            return image.rectTransform;
        }

        private static void Place(RectTransform rect, Transform parent, Vector2 min, Vector2 max)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
