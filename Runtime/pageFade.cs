// pageFade.cs — showing and hiding a page: switch on and fade in, fade out and switch off.
// Interface pages fade (with a CanvasGroup); anything else just switches. Afterwards every alpha and
// position is put back as authored, so a page switched on by hand is never left invisible.

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;

namespace SpotCMS
{
    public partial class page
    {
        [Header("Show and hide")]
        [Tooltip("Tick to give this page its own Fade Time. Otherwise it takes the content's \"fadeSpeed\" setting.")]
        public bool ownFadeTime;
        [Tooltip("Seconds to fade in or out when Own Fade Time is ticked. 0 switches at once.")]
        [Min(0)] public float fadeTime = 1f;
        [Tooltip("Seconds between one direct child fading in and the next. 0: the page fades as one.")]
        [Min(0)] public float stagger = 0.1f;
        [Tooltip("Slides in from this far away, and back out to it. Zero: no movement.")]
        public Vector2 slideFrom;
        [Tooltip("Count a view when this page is on screen in a session. Untick for containers that are always on.")]
        public bool countViews = true;
        public UnityEvent onShown = new UnityEvent();
        public UnityEvent onHidden = new UnityEvent();

        private sealed class Part { public CanvasGroup Group; public float Full, From, Delay; }

        private readonly Dictionary<CanvasGroup, float> _authored = new Dictionary<CanvasGroup, float>();
        private readonly List<Part> _parts = new List<Part>();       // [0] is the page itself
        private readonly List<(CanvasGroup group, bool ignored, bool taps)> _ignored = new List<(CanvasGroup, bool, bool)>();
        private Coroutine _running;
        private MonoBehaviour _runner;
        private bool _changing, _hiding, _taps;
        private Vector2 _home;

        private const float UsualFade = 1f;     // when the content has no "fadeSpeed"
        private float _fade;                    // this transition's, so an edit mid-way can't jar

        /// <summary>Seconds this page takes to fade: its own, or the content's "fadeSpeed".</summary>
        public float FadeSeconds
        {
            get
            {
                if (ownFadeTime) return fadeTime;
                var settings = appAdmin.instance != null ? appAdmin.instance.Settings : null;
                return Mathf.Max(0f, settings != null ? settings.GetFloat("fadeSpeed", UsualFade) : UsualFade);
            }
        }

        /// <summary>On screen, or on its way there.</summary>
        public bool IsShown => gameObject.activeSelf && !_hiding;

        /// <summary>Switch on and fade in, after <paramref name="delay"/> seconds.</summary>
        public void Show(float delay = 0f)
        {
            if (IsShown) return;
            var fresh = !gameObject.activeSelf;
            Interrupt();
            _hiding = false;
            Prepare();
            if (fresh)
            {
                foreach (var p in _parts) p.Group.alpha = 0f;
                if (Rect != null && slideFrom != Vector2.zero) Rect.anchoredPosition = _home + slideFrom;
            }
            gameObject.SetActive(true);
            Begin(true, delay);
        }

        /// <summary>Fade out, then switch off.</summary>
        public void Hide(float delay = 0f)
        {
            if (!gameObject.activeSelf || _hiding) return;
            Interrupt();
            _hiding = true;
            Prepare();
            AllowTaps(false); // nothing on a page that's leaving can be pressed
            Begin(false, delay);
        }

        /// <summary>Show this page and hide the other pages beside it (same parent).</summary>
        public void ShowOnly(float delay = 0f)
        {
            var beside = transform.parent != null
                ? transform.parent.Cast<Transform>().Select(t => t.GetComponent<page>())
                : gameObject.scene.GetRootGameObjects().Select(r => r.GetComponent<page>());
            foreach (var other in beside.ToList())
                if (other != null && other != this) other.Hide();
            Show(delay);
        }

        // Buttons wired in the Inspector can't pass an optional argument.
        public void ShowNow() => Show();
        public void HideNow() => Hide();

        private RectTransform Rect => transform as RectTransform;

        private CanvasGroup Group(GameObject on)
        {
            var group = on.GetComponent<CanvasGroup>();
            if (group == null) group = on.AddComponent<CanvasGroup>();
            // A page left at 0 in the editor still has to show; anything inside it set to 0 stays 0.
            if (!_authored.ContainsKey(group)) _authored[group] = on == gameObject && group.alpha <= 0f ? 1f : group.alpha;
            return group;
        }

        // Block (or give back) pointer events: on the page, and on ignored items, which don't follow it.
        private void AllowTaps(bool allow)
        {
            if (_parts.Count > 0 && _parts[0].Group != null) _parts[0].Group.blocksRaycasts = allow && _taps;
            foreach (var (group, _, taps) in _ignored) if (group != null) group.blocksRaycasts = allow && taps;
        }

        // Which groups take part, and when. Remembers what has to be put back.
        private void Prepare()
        {
            if (Rect == null) return;
            if (!_changing) _home = Rect.anchoredPosition;
            var delays = new Dictionary<GameObject, float>();
            var items = GetComponentsInChildren<pageItem>(true).Where(i => i.gameObject != gameObject && i.transform.parent.GetComponentInParent<page>(true) == this).ToList();
            if (stagger > 0f)
            {
                var n = 0;
                foreach (Transform child in transform)
                    if (child.gameObject.activeSelf && child is RectTransform && !(child.GetComponent<pageItem>() is pageItem i && i.ignore)) delays[child.gameObject] = stagger * n++;
            }
            foreach (var item in items)
                if (!item.ignore && item.delay > 0f) delays[item.gameObject] = (delays.TryGetValue(item.gameObject, out var d) ? d : 0f) + item.delay;

            _parts.Clear();
            foreach (var pair in new[] { new KeyValuePair<GameObject, float>(gameObject, 0f) }.Concat(delays))
            {
                var group = Group(pair.Key);
                _parts.Add(new Part { Group = group, Full = _authored[group], Delay = pair.Value });
            }
            if (!_changing) _taps = _parts[0].Group.blocksRaycasts;
            foreach (var item in items.Where(i => i.ignore))
            {
                var group = Group(item.gameObject);
                if (_ignored.Any(s => s.group == group)) continue;
                _ignored.Add((group, group.ignoreParentGroups, group.blocksRaycasts));
                group.ignoreParentGroups = true; // its alpha is its own while the page fades
            }
            _changing = true;
        }

        private void Begin(bool show, float delay)
        {
            // appAdmin runs the fade because it stays active whatever the page's parents are doing.
            _runner = appAdmin.instance != null && appAdmin.instance.isActiveAndEnabled ? appAdmin.instance
                : isActiveAndEnabled ? (MonoBehaviour)this : null;
            var longest = show && _parts.Count > 0 ? _parts.Max(p => p.Delay) : 0f;
            _fade = FadeSeconds;
            var length = delay + longest + (Rect != null ? _fade : 0f);
            if (length <= 0f || _runner == null || (!show && !gameObject.activeInHierarchy)) { Finish(show); return; }
            foreach (var p in _parts) p.From = p.Group.alpha;
            _running = _runner.StartCoroutine(Run(show, delay, length));
        }

        private IEnumerator Run(bool show, float delay, float length)
        {
            var from = Rect != null ? Rect.anchoredPosition : Vector2.zero;
            for (var elapsed = 0f; elapsed < length; elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.1f))
            {
                for (var i = 0; i < _parts.Count; i++)
                {
                    var p = _parts[i];
                    if (!show && i > 0) break; // leaving, the page fades as one
                    if (p.Group != null) p.Group.alpha = Mathf.Lerp(p.From, show ? p.Full : 0f, Progress(elapsed - delay - p.Delay));
                }
                if (Rect != null && slideFrom != Vector2.zero)
                    Rect.anchoredPosition = Vector2.Lerp(from, show ? _home : _home + slideFrom, Progress(elapsed - delay));
                yield return null;
            }
            _running = null;
            Finish(show);
        }

        private float Progress(float since) => _fade <= 0f ? (since >= 0f ? 1f : 0f) : Mathf.SmoothStep(0f, 1f, since / _fade);

        private void Finish(bool show)
        {
            if (show) { Restore(); onShown.Invoke(); return; }
            gameObject.SetActive(false);
            Restore();
            onHidden.Invoke();
        }

        private void Interrupt()
        {
            if (_running != null && _runner != null) _runner.StopCoroutine(_running);
            _running = null;
            if (_changing && _hiding) AllowTaps(true);
        }

        // Everything back as authored.
        private void Restore()
        {
            _hiding = false;
            if (!_changing) return;
            _changing = false;
            foreach (var p in _parts) if (p.Group != null) p.Group.alpha = p.Full;
            AllowTaps(true);
            foreach (var (group, ignored, _) in _ignored) if (group != null) group.ignoreParentGroups = ignored;
            _ignored.Clear();
            if (Rect != null && slideFrom != Vector2.zero) Rect.anchoredPosition = _home;
        }

        /// <summary>Pages switched on right now, for counting views.</summary>
        internal static readonly HashSet<page> Live = new HashSet<page>();

        /// <summary>Count a view now: for a page that arrives by sliding or scrolling while it stays on.</summary>
        public void View() { if (appAdmin.instance != null) appAdmin.instance.CountPage(this); }

        private void OnEnable() => Live.Add(this);

        // Switched off by something else part-way through: drop the fade.
        private void OnDisable()
        {
            Live.Remove(this);
            if (_running == null) return;
            Interrupt();
            Restore();
        }
    }
}
