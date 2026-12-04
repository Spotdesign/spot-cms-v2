// appAdminCounting.cs — views and sessions, counted by themselves (Content/Stats.cs has the rules).
//
// A session starts at the first touch, click or key and ends after the content's "timeOutLength"
// seconds of nothing. Pages (and the entry a Single collection shows) that stay on screen for two
// seconds of a session are viewed. Add your own with Count("name") or page.View().

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
#if SPOT_INPUTSYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SpotCMS
{
    public partial class appAdmin
    {
        [Header("Counting views and sessions")]
        public bool countViews = true;
        [Tooltip("Show each session and view in the Console while playing in the editor.")]
        public bool logViewsInEditor = true;

        public event Action SessionStarted;
        /// <summary>The visitor has gone: a good moment to return to the attract screen.</summary>
        public event Action SessionEnded;
        public bool InSession => _counting != null && _counting.InSession;
        /// <summary>This run's counters.</summary>
        public Stats Counts => Counter.Stats;

        private const float SaveEvery = 60f, CheckLiveEvery = 30f;
        private static string StatsPath => Path.Combine(Application.persistentDataPath, "spot-stats.json");
        private static string LivePath => Path.Combine(Application.persistentDataPath, "spot-live.json");

        private Counting _counting;
        private LiveState _live;
        private float _nextSave, _nextLive;
        private readonly List<Visible> _visible = new List<Visible>();

        private Counting Counter
        {
            get
            {
                if (_counting != null) return _counting;
                _live = ReadLive();
                // The editor counts in memory only: pressing Play mustn't add to a build's figures.
                _counting = new Counting(Application.isEditor ? new Stats { Since = _live.Since } : Stats.Load(StatsPath, _live.Since));
                _counting.Said += what => { if (Application.isEditor && logViewsInEditor) Debug.Log("[CMS] " + what); };
                _counting.Started += () => Raise(SessionStarted, h => ((Action)h)());
                _counting.Ended += () => { SaveCounts(); Raise(SessionEnded, h => ((Action)h)()); };
                if (Application.isEditor && logViewsInEditor)
                    Debug.Log(Allowed ? "[CMS] counting views: click in the Game view to start a session."
                                      : "[CMS] not counting views here (Count Views is off, or the project is live and this isn't exhibit mode).");
                return _counting;
            }
        }

        private bool Allowed => countViews && _live.Counts;

        /// <summary>The visitor is doing something this component can't see (hand tracking, a sensor), or
        /// watching something long: starts or keeps up the session.</summary>
        public void Activity()
        {
            var counter = Counter;
            counter.Timeout = Mathf.Max(5f, Settings != null ? Settings.GetFloat("timeOutLength", 30f) : 30f);
            if (Allowed) counter.Activity(DateTime.Now);
        }

        public void EndSession() => _counting?.End();

        /// <summary>Count something that isn't a page, e.g. Count("play film"). Only within a session.</summary>
        public void Count(string name)
        {
            if (!string.IsNullOrEmpty(name) && Allowed) Counter.Count(new Visible("tag:" + name, name, "tag"), DateTime.Now);
        }

        internal void CountPage(page p)
        {
            if (p != null && Allowed) Counter.Count(Describe(p), DateTime.Now);
        }

        void Update()
        {
            var counter = Counter;
            if (Time.unscaledTime >= _nextLive)
            {
                _nextLive = Time.unscaledTime + CheckLiveEvery;
                var now = ReadLive();
                if (now.Since != _live.Since) { counter.End(); counter.Stats = new Stats { Since = now.Since }; counter.Changed = true; } // gone live: start again
                _live = now;
            }
            if (_booting || !Allowed) return;
            if (Pressed()) Activity();
            if (counter.InSession) counter.Tick(Time.unscaledDeltaTime, OnScreen(), DateTime.Now);
            if (counter.Changed && Time.unscaledTime >= _nextSave) SaveCounts();
        }

        void OnApplicationPause(bool paused) { if (paused) SaveCounts(); }
        void OnApplicationQuit() => SaveCounts();

        private void SaveCounts()
        {
            _nextSave = Time.unscaledTime + SaveEvery;
            if (Application.isEditor || _counting == null || !_counting.Changed) return;
            try { _counting.Stats.Save(StatsPath); _counting.Changed = false; }
            catch (Exception e) { Debug.LogWarning("[CMS] Couldn't save the view counts: " + e.Message); }
        }

        private static LiveState ReadLive() => LiveState.Parse(ContentStore.Read(LivePath));

        private static Visible Describe(page p) => new Visible(
            p.Stable.id.Length > 0 ? p.Stable.id : "name:" + p.Category,
            p.label.Length > 0 ? p.label : page.CleanName(p.name), "page");

        private List<Visible> OnScreen()
        {
            _visible.Clear();
            foreach (var p in page.Live)
                if (p != null && p.countViews && p.IsShown && entryScope.Of(p.transform) == null) _visible.Add(Describe(p));
            // The one entry a Single collection is showing counts as a view of that entry.
            foreach (var c in collectionNode.Live)
            {
                if (c == null || !c.TryCurrent(out var entry)) continue;
                var owner = c.GetComponentInParent<page>();
                if (owner != null && (!owner.countViews || !owner.IsShown)) continue;
                var id = c.Stable.id.Length > 0 ? c.Stable.id : "name:" + c.Key;
                _visible.Add(new Visible(id + "/" + entry.Name, (c.label.Length > 0 ? c.label : page.CleanName(c.name)) + " / " + entry.Label, "entry"));
            }
            return _visible;
        }

#if SPOT_INPUTSYSTEM && ENABLE_INPUT_SYSTEM
        private static bool Down(UnityEngine.InputSystem.Controls.ButtonControl button) => button.isPressed || button.wasPressedThisFrame;
#endif

        private static bool Pressed()
        {
#if SPOT_INPUTSYSTEM && ENABLE_INPUT_SYSTEM
            // "this frame" too: a quick tap can go down and up between two frames.
            if (Touchscreen.current != null && Down(Touchscreen.current.primaryTouch.press)) return true;
            if (Mouse.current != null && (Down(Mouse.current.leftButton) || Down(Mouse.current.rightButton))) return true;
            if (Keyboard.current != null && Down(Keyboard.current.anyKey)) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.anyKey || Input.anyKeyDown || Input.touchCount > 0) return true;
#endif
            return false;
        }
    }
}
