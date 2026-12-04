// Stats.cs — view and session counters whose size depends only on how many things are counted, never
// on how long the exhibit has run. Plain C#, no Unity.
//
//   spot-stats.json   { "format":1, "since": 0, "asOf": "2026-12-04",
//                       "sessions": tally, "sessionSeconds": tally,
//                       "items": { "<id>": { "name", "kind", "views": tally, "seconds": tally } } }
//   tally             { "total", "week", "lastWeek", "year", "lastYear", "months": [12, January first] }
//
// Counters roll over by date when they're next touched, so nothing has to run at midnight.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SpotCMS
{
    using Dict = Dictionary<string, object>;

    public sealed class Tally
    {
        public double Total, Week, LastWeek, Year, LastYear;
        /// <summary>The last twelve months, one slot per calendar month (January is 0).</summary>
        public readonly double[] Months = new double[12];

        public double Month(DateTime today) => Months[today.Month - 1];
        public double LastMonth(DateTime today) => Months[(today.Month + 10) % 12];

        internal void Add(double amount, DateTime today)
        {
            Total += amount; Week += amount; Year += amount; Months[today.Month - 1] += amount;
        }

        internal void Roll(DateTime from, DateTime to)
        {
            var weeks = (Monday(to) - Monday(from)).Days / 7;
            if (weeks > 0) { LastWeek = weeks == 1 ? Week : 0; Week = 0; }
            var years = to.Year - from.Year;
            if (years > 0) { LastYear = years == 1 ? Year : 0; Year = 0; }
            var months = years * 12 + to.Month - from.Month;
            for (var i = 1; i <= Math.Min(months, 12); i++) Months[(from.Month - 1 + i) % 12] = 0;
        }

        private static DateTime Monday(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));

        internal Dict ToDict() => new Dict
        {
            ["total"] = Round(Total), ["week"] = Round(Week), ["lastWeek"] = Round(LastWeek), ["year"] = Round(Year), ["lastYear"] = Round(LastYear),
            ["months"] = Months.Select(m => (object)Round(m)).ToList(),
        };

        private static double Round(double v) => Math.Round(v, 1);

        internal static Tally From(Dict d)
        {
            var t = new Tally { Total = Num(d, "total"), Week = Num(d, "week"), LastWeek = Num(d, "lastWeek"), Year = Num(d, "year"), LastYear = Num(d, "lastYear") };
            var months = JsonUtil.Array(d, "months");
            for (var i = 0; months != null && i < Math.Min(12, months.Count); i++)
                double.TryParse(Convert.ToString(months[i], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out t.Months[i]);
            return t;
        }

        private static double Num(Dict d, string key) =>
            double.TryParse(JsonUtil.Str(d, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }

    public sealed class StatItem
    {
        public string Name = "", Kind = "";
        public Tally Views = new Tally(), Seconds = new Tally();
    }

    public sealed class Stats
    {
        public const int MaxItems = 2000;   // names made up at run time mustn't grow the file for ever

        /// <summary>When the counting started: 0 in development, else the moment the project went live.</summary>
        public long Since;
        public DateTime AsOf;
        public Tally Sessions = new Tally(), SessionSeconds = new Tally();
        public readonly Dictionary<string, StatItem> Items = new Dictionary<string, StatItem>();

        public void Roll(DateTime today)
        {
            today = today.Date;
            if (AsOf == default) AsOf = today;
            // A date far behind means the clock was wrong before, not that a year has been un-lived.
            if (today < AsOf.AddDays(-370)) AsOf = today;
            if (today <= AsOf) return;   // a clock put back a little just counts into the current periods
            foreach (var t in new[] { Sessions, SessionSeconds }.Concat(Items.Values.SelectMany(i => new[] { i.Views, i.Seconds }))) t.Roll(AsOf, today);
            AsOf = today;
        }

        /// <summary>The counters for a thing, made if new; null once the file is as big as it may get.</summary>
        public StatItem Item(string key, string name, string kind)
        {
            if (!Items.TryGetValue(key, out var item))
            {
                if (Items.Count >= MaxItems) return null;
                Items[key] = item = new StatItem();
            }
            item.Name = name; item.Kind = kind;
            return item;
        }

        public string ToJson() => Json.Serialize(new Dict
        {
            ["format"] = 1, ["since"] = Since, ["asOf"] = AsOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["sessions"] = Sessions.ToDict(), ["sessionSeconds"] = SessionSeconds.ToDict(),
            ["items"] = Items.ToDictionary(p => p.Key, p => (object)new Dict
                { ["name"] = p.Value.Name, ["kind"] = p.Value.Kind, ["views"] = p.Value.Views.ToDict(), ["seconds"] = p.Value.Seconds.ToDict() }),
        });

        /// <summary>Null unless the text is a counters file.</summary>
        public static Stats Parse(string text)
        {
            var d = JsonUtil.ParseObject(text);
            if (d == null || JsonUtil.Str(d, "format") != "1") return null;
            var s = new Stats { Sessions = Tally.From(JsonUtil.Child(d, "sessions")), SessionSeconds = Tally.From(JsonUtil.Child(d, "sessionSeconds")) };
            long.TryParse(JsonUtil.Str(d, "since"), out s.Since);
            DateTime.TryParseExact(JsonUtil.Str(d, "asOf"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out s.AsOf);
            foreach (var p in JsonUtil.Child(d, "items") ?? new Dict())
                if (p.Value is Dict i)
                    s.Items[p.Key] = new StatItem { Name = JsonUtil.Str(i, "name"), Kind = JsonUtil.Str(i, "kind"), Views = Tally.From(JsonUtil.Child(i, "views")), Seconds = Tally.From(JsonUtil.Child(i, "seconds")) };
            return s;
        }

        /// <summary>The saved counters, or fresh ones if there are none, they're unreadable (set aside as .bad),
        /// or they were counted for a different <paramref name="since"/> (the project has gone live).</summary>
        public static Stats Load(string path, long since)
        {
            Stats found = null;
            if (File.Exists(path))
            {
                found = Parse(File.ReadAllText(path));
                if (found == null) { File.Delete(path + ".bad"); File.Move(path, path + ".bad"); }
            }
            return found != null && found.Since == since ? found : new Stats { Since = since };
        }

        // Written beside, then swapped in, so a power cut can't leave half a file.
        public void Save(string path)
        {
            File.WriteAllText(path + ".tmp", ToJson());
            if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
            else File.Move(path + ".tmp", path);
        }
    }

    /// <summary>spot-live.json, written by Spot Admin: has the project gone live, and is this PC being run as
    /// an exhibit? Without the file the app is in development.</summary>
    public struct LiveState
    {
        public long Since;
        public bool Exhibit;
        /// <summary>In development everything counts; once live, only exhibit running does, so a technician's
        /// testing doesn't skew the figures.</summary>
        public bool Counts => Since == 0 || Exhibit;

        public static LiveState Parse(string text)
        {
            var d = JsonUtil.ParseObject(text);
            var state = new LiveState();
            long.TryParse(JsonUtil.Str(d, "since"), out state.Since);
            state.Exhibit = string.Equals(JsonUtil.Str(d, "exhibit"), "true", StringComparison.OrdinalIgnoreCase);
            return state;
        }
    }

    public struct Visible
    {
        public string Key, Name, Kind;
        public Visible(string key, string name, string kind) { Key = key; Name = name; Kind = kind; }
    }

    /// <summary>Sessions and views. A session starts with somebody doing something and ends after a quiet
    /// spell. Something is viewed once it has stayed on screen for <see cref="Dwell"/> seconds of a
    /// session; time is counted up to the last thing the visitor did, so the quiet spell isn't.</summary>
    public sealed class Counting
    {
        public const double Dwell = 2;

        private sealed class On { public Visible What; public double Seconds, Pending; public bool Counted; }

        public Stats Stats;
        public double Timeout = 30;
        public bool InSession { get; private set; }
        /// <summary>There is something new to save.</summary>
        public bool Changed;
        public event Action Started, Ended;
        public event Action<string> Said;

        private readonly Dictionary<string, On> _on = new Dictionary<string, On>();
        private readonly List<On> _left = new List<On>();
        private double _quiet, _since;

        public Counting(Stats stats) { Stats = stats; }

        public void Activity(DateTime today)
        {
            _quiet = 0;
            Stats.Roll(today);
            if (InSession) { Commit(); return; }
            InSession = true; _since = 0; _on.Clear(); _left.Clear();
            Stats.Sessions.Add(1, Stats.AsOf);
            Changed = true;
            Said?.Invoke("session started");
            Started?.Invoke();
        }

        public void Tick(double seconds, IReadOnlyList<Visible> visible, DateTime today)
        {
            if (!InSession) return;
            _quiet += seconds;
            if (_quiet >= Timeout) { End(); return; }
            _since += seconds;
            var here = new HashSet<string>();
            foreach (var v in visible)
            {
                if (!here.Add(v.Key)) continue;
                if (!_on.TryGetValue(v.Key, out var on)) _on[v.Key] = on = new On();
                on.What = v; on.Seconds += seconds; on.Pending += seconds;
                if (!on.Counted && on.Seconds >= Dwell) { on.Counted = true; Count(v, today); }
            }
            foreach (var gone in _on.Keys.Where(k => !here.Contains(k)).ToList())
            {
                if (_on[gone].Counted) _left.Add(_on[gone]);
                _on.Remove(gone);
            }
        }

        /// <summary>Count one view now (a button, a video, a page that slides in). Only within a session.</summary>
        public void Count(Visible v, DateTime today)
        {
            if (!InSession) return;
            Stats.Roll(today);
            Stats.Item(v.Key, v.Name, v.Kind)?.Views.Add(1, Stats.AsOf);
            Changed = true;
            Said?.Invoke("view: " + v.Name);
        }

        public void End()
        {
            if (!InSession) return;
            InSession = false;
            _on.Clear(); _left.Clear();
            Said?.Invoke("session ended");
            Ended?.Invoke();
        }

        // The visitor did something: the time up to now was theirs.
        private void Commit()
        {
            if (_since <= 0) return;
            Stats.SessionSeconds.Add(_since, Stats.AsOf);
            _since = 0;
            foreach (var on in _on.Values.Where(o => o.Counted).Concat(_left))
            {
                Stats.Item(on.What.Key, on.What.Name, on.What.Kind)?.Seconds.Add(on.Pending, Stats.AsOf);
                on.Pending = 0;
            }
            _left.Clear();
            Changed = true;
        }
    }
}
