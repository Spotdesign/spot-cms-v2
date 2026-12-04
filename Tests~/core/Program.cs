using System;
using System.IO;
using System.Linq;
using SpotCMS;

var failed = 0;
void Check(bool ok, string what) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) failed++; }

var fixtures = Path.Combine(AppContext.BaseDirectory, "../../../../static-source/demo");
var dataText = File.ReadAllText(Path.Combine(fixtures, "data.json"));
var assetsText = File.ReadAllText(Path.Combine(fixtures, "assets.json"));

// --- content model
var doc = ContentDoc.Parse(dataText);
Check(doc != null, "fixture data.json parses");
Check(doc.Field("Attract-Title").Item().Value == "Welcome", "default item, default language");
doc.Lang = "cy";
Check(doc.Field("Attract-Title").Item().Value == "Croeso", "current language");
Check(doc.Field("Attract-Subtitle").Item().Value == "Touch to begin", "falls back to default language");
doc.Lang = "en";
Check(doc.Field("Attract-Background").Item("night").Value == "bg_night", "item by name");
var objects = doc.Field("Attract-Objects");
Check(objects.Count == 2 && objects.Item(1).Field("title").Item().Value == "Coin", "collection entry field");
Check(doc.Field("Nope-Nothing").Item(9).Field("x").Item().Value == "", "missing lookups read as empty");
Check(doc.ReferencedAssets().OrderBy(x => x).SequenceEqual(new[] { "bg_day", "bg_night", "coin", "pot" }), "referenced assets, nested");
Check(ContentDoc.Parse("<html>502</html>") == null && ContentDoc.Parse(dataText.Substring(0, 60)) == null
      && ContentDoc.Parse("{\"Attract\":{}}") == null, "junk, truncated and v1 content rejected");

// --- overlay: Unity structure, CMS content
var build = ContentDoc.Parse(@"{""format"":2,""settings"":{""a"":1,""b"":2},""pages"":{
  ""Attract"":{""fields"":{""Title"":{""type"":""text"",""items"":[{""value"":""seed""}]},
                          ""New"":{""type"":""text"",""items"":[{""value"":""born""}]},
                          ""Retyped"":{""type"":""image"",""items"":[]}}},
  ""Fresh"":{""fields"":{}}}}");
var synced = ContentDoc.Parse(@"{""format"":2,""settings"":{""a"":9},""pages"":{
  ""Attract"":{""fields"":{""Title"":{""type"":""text"",""items"":[{""value"":""edited""}]},
                          ""Retyped"":{""type"":""text"",""items"":[{""value"":""old""}]}}}}}");
var merged = ContentDoc.Overlay(build, synced);
Check(merged.Field("Attract-Title").Item().Value == "edited", "CMS value wins");
Check(merged.Field("Attract-New").Item().Value == "born", "new Unity field gets its seed");
Check(merged.Field("Attract-Retyped").Type == "image", "Unity owns field type");
Check(merged.Page("Fresh").Exists, "new Unity page added");
Check(JsonUtil.Str(merged.Settings, "a") == "9" && JsonUtil.Str(merged.Settings, "b") == "2", "settings overlay");

// --- renames, matched by id
ContentDoc Doc(string pages) => ContentDoc.Parse("{\"format\":2,\"pages\":" + pages + "}");
string T(string id, string value = "") => "{\"id\":\"" + id + "\",\"type\":\"text\"" + (value.Length > 0 ? ",\"items\":[{\"value\":\"" + value + "\"}]" : "") + "}";
string Read(ContentDoc d, string key) => d.Field(key).Item().Value;
var online = "{\"A\":{\"id\":\"pa\",\"fields\":{\"Background\":" + T("f1", "mine") + ",\"Other\":" + T("f2", "two") + "}},"
           + "\"Links\":{\"fields\":{\"go\":{\"type\":\"pageRef\",\"items\":[{\"value\":\"A\"}]}}}}";
var r1 = ContentDoc.Overlay(Doc("{\"Home\":{\"id\":\"pa\",\"fields\":{\"Backdrop\":" + T("f1", "seed") + ",\"Other\":" + T("f2") + "}}}"), Doc(online));
Check(Read(r1, "Home-Backdrop") == "mine" && !r1.Page("A").Exists && !r1.Field("Home-Background").Exists, "renamed page and field keep their content");
Check(Read(r1, "Links-go") == "Home", "page links follow a renamed page");
var r2 = ContentDoc.Overlay(Doc("{\"A\":{\"id\":\"pa\",\"fields\":{\"Background\":" + T("new", "fresh") + "}},\"B\":{\"fields\":{\"Moved\":" + T("f1") + ",\"Other\":" + T("f2") + "}}}"), Doc(online));
Check(Read(r2, "B-Moved") == "mine" && Read(r2, "B-Other") == "two" && Read(r2, "A-Background") == "fresh", "fields move between pages; a new object may take the old name");
var r3 = ContentDoc.Overlay(Doc("{\"A\":{\"fields\":{\"Background\":" + T("f2") + ",\"Other\":" + T("f1") + "}}}"), Doc(online));
Check(Read(r3, "A-Background") == "two" && Read(r3, "A-Other") == "mine", "swapped names swap content");
var legacy = ContentDoc.Overlay(Doc("{\"A\":{\"id\":\"pa\",\"fields\":{\"Title\":" + T("t9") + "}}}"), Doc("{\"A\":{\"fields\":{\"Title\":{\"type\":\"text\",\"items\":[{\"value\":\"old\"}]}}}}"));
Check(Read(legacy, "A-Title") == "old" && Json.Serialize(legacy.Raw).Contains("t9"), "content without ids adopts them by name");
var older = ContentDoc.Overlay(Doc(online), r1);
Check(Read(older, "A-Background") == "mine", "an older build reads content published under newer names");
string Cards(string name) => "{\"A\":{\"fields\":{\"List\":{\"id\":\"c\",\"type\":\"collection\",\"template\":{\"" + name + "\":" + T("e1") + "},\"items\":[{\"fields\":{\"title\":" + T("e1", "one") + "}},{\"fields\":{\"title\":" + T("e1", "two") + "}}]}}}}";
var cards = ContentDoc.Overlay(Doc(Cards("heading").Replace("\"title\":", "\"unused\":")), Doc(Cards("title")));
Check(cards.Field("A-List").Item(1).Field("heading").Item().Value == "two" && !cards.Field("A-List").Item(1).Field("title").Exists, "renamed card field follows in every entry");

// --- registry
var assets = AssetRegistry.Parse(assetsText);
Check(assets != null && assets.Count == 4, "fixture assets.json parses");
Check(assets["pot"].FileName == "pot-1764720000.png", "file name is {id}-{updated}{ext}");
Check(assets["bg_day"].Caption("cy", "en") == "The north gallery", "caption language fallback");
string Bad(string id, string ext, string updated = "1") =>
    "{\"format\":2,\"assets\":{\"" + id + "\":{\"id\":\"" + id + "\",\"ext\":\"" + ext + "\",\"updated\":" + updated + "}}}";
Check(AssetRegistry.Parse(Bad("ok", ".jpg")) != null, "minimal record accepted");
Check(AssetRegistry.Parse(Bad("../x", ".jpg")) == null && AssetRegistry.Parse(Bad("x", "/../..")) == null
      && AssetRegistry.Parse(Bad("x", ".jpg", "\"../1\"")) == null, "path traversal rejected");

Check(AssetRegistry.SamePublish("{\"publish\":3}", "{\"publish\":3}") && AssetRegistry.SamePublish(dataText, assetsText), "matching publish pair, and files without one");
Check(!AssetRegistry.SamePublish("{\"publish\":3}", "{\"publish\":4}") && !AssetRegistry.SamePublish("{\"publish\":3}", "{}"), "mismatched publish pair rejected");

// --- config
var cfg = BootConfig.Parse("{\"contentUrl\":\"https://h/content/\",\"handle\":\"My App\"}", "/tmp");
Check(cfg.ContentFileUrl("data.json") == "https://h/content/My%20App/data.json", "content url is handle-namespaced");
Check(cfg.MediaUrl(assets["pot"]) == "https://h/content/My%20App/media/pot-1764720000.png", "media base defaults to content base");
cfg.mediaBaseUrl = "http://nas/m";
Check(cfg.MediaUrl(assets["pot"]) == "http://nas/m/My%20App/media/pot-1764720000.png", "media base relocatable");
var folder = BootConfig.Parse("{\"contentUrl\":\"src\",\"handle\":\"demo\"}", "/tmp/a b");
Check(folder.ContentFileUrl("data.json") == "file:///tmp/a%20b/src/demo/data.json", "relative folder source");
Check(BootConfig.Parse("", "/").IsLocalOnly && BootConfig.Parse("{\"contentUrl\":\"x\",\"handle\":\"d\",\"mode\":\"local\"}", "/").IsLocalOnly, "local-only modes");
Check(BootConfig.Parse(cfg.ToJson(), "/").mediaBaseUrl == "http://nas/m", "config round-trips");

// --- handle from git origin
string Git(string url) => "[core]\n\tbare = false\n[remote \"upstream\"]\n\turl = https://github.com/Other/Wrong.git\n[remote \"origin\"]\r\n\turl = " + url + "\r\n\tfetch = +refs/*\n";
foreach (var url in new[] { "https://github.com/Spotdesign/My-Exhibit.git", "git@github.com:Spotdesign/My-Exhibit.git",
                            "https://user@github.com/Spotdesign/My-Exhibit", "ssh://git@ssh.github.com:443/Spotdesign/My-Exhibit.git" })
    Check(BootConfig.GitHubOrigin(Git(url)) == ("Spotdesign", "My-Exhibit"), "origin parsed: " + url);
Check(BootConfig.GitHubOrigin(Git("https://bitbucket.org/a/b.git")).repo == "" && BootConfig.GitHubOrigin("").repo == "", "no GitHub origin, no handle");
Check(BootConfig.HandleFor("My-Exhibit") == "my-exhibit", "handle is the lowercased repo");

// --- store
var tmp = Directory.CreateTempSubdirectory("spotcms").FullName;
var store = new ContentStore(Path.Combine(tmp, "live"));
store.Seed(fixtures);
Check(store.LoadContent() != null && !store.IsComplete(), "seeded with media missing is incomplete");
Check(store.Missing(assets).Count == 4, "all media missing on first run");
foreach (var a in assets.Values) File.Copy(Path.Combine(fixtures, "media", a.FileName), store.FilePath(a));
Check(store.IsComplete(), "complete once media present (manual pack)");
File.WriteAllText(store.FilePath(assets["pot"]), "x");
Check(store.Missing(assets).Single().Id == "pot", "wrong-size file counts as missing");
File.WriteAllText(Path.Combine(store.ContentsDir, "old-1.jpg"), "x");
File.WriteAllText(Path.Combine(store.ContentsDir, "pot-1.png.part"), "x");
Check(store.CollectGarbage(assets) == 2 && Directory.GetFiles(store.ContentsDir).Length == 4, "orphans and partials collected");
File.WriteAllText(store.DataPath, "{\"format\":2,\"pages\":{}}");
store.Seed(fixtures);
Check(store.LoadContent().ReferencedAssets().Count == 0, "seed never overwrites");
Directory.CreateDirectory(store.StagingDir);
File.Copy(Path.Combine(fixtures, "data.json"), Path.Combine(store.StagingDir, "data.json"));
File.Copy(Path.Combine(fixtures, "assets.json"), Path.Combine(store.StagingDir, "assets.json"));
store.Commit();
Check(store.LoadContent().ReferencedAssets().Count == 4, "commit replaces the live set");
var textOnly = new ContentStore(Path.Combine(tmp, "text"));
Directory.CreateDirectory(textOnly.ContentsDir);
File.WriteAllText(textOnly.DataPath, "{\"format\":2,\"pages\":{}}");
Check(textOnly.IsComplete(), "text-only content needs no registry");
File.WriteAllText(textOnly.DataPath, dataText);
Check(!textOnly.IsComplete(), "media referenced with no registry is incomplete");
Directory.Delete(tmp, true);

// ---- counting
var day = new DateTime(2026, 12, 4);                       // a Friday
var c = new Counting(new Stats()) { Timeout = 30 };
var home = new[] { new Visible("p1", "Home", "page") };
var none = Array.Empty<Visible>();
c.Tick(5, home, day);
Check(c.Stats.Items.Count == 0 && c.Stats.Sessions.Total == 0, "nothing counts without a session");
c.Activity(day);
c.Tick(1.5, home, day); c.Tick(0.1, none, day); c.Tick(1.5, home, day);
Check(c.Stats.Items.Count == 0, "flicking past isn't a view");
c.Tick(1, home, day); c.Tick(1, home, day);
var seen = c.Stats.Items["p1"];
Check(seen.Views.Total == 1 && seen.Name == "Home", "two seconds on screen is a view, once");
c.Activity(day);                                            // they touch again: the time so far was theirs
var upTo = seen.Seconds.Total;
Check(upTo >= 3.4 && c.Stats.SessionSeconds.Total >= 5, "time counted up to the last touch");
c.Tick(20, home, day); c.Tick(15, home, day);
Check(!c.InSession && seen.Seconds.Total == upTo && c.Stats.Sessions.Total == 1, "the quiet spell ends the session and isn't counted");
c.Activity(day); c.Tick(2.5, home, day); c.Tick(3, none, day); c.Activity(day);
Check(seen.Views.Total == 2 && Math.Abs(seen.Seconds.Total - upTo - 2.5) < 0.01, "time on a page that has since gone still counts");
c.Count(new Visible("tag:film", "film", "tag"), day);
c.End(); c.Count(new Visible("tag:film", "film", "tag"), day);
Check(c.Stats.Items["tag:film"].Views.Total == 1, "manual counts only within a session");

// ---- rolling over by date
var s1 = new Stats();
void Visit(Stats s, DateTime on) { var k = new Counting(s); k.Activity(on); }
Visit(s1, day); Visit(s1, day.AddDays(2));                  // Sunday: same week
Check(s1.Sessions.Week == 2, "week runs Monday to Sunday");
Visit(s1, day.AddDays(3));                                  // Monday
Check(s1.Sessions.Week == 1 && s1.Sessions.LastWeek == 2 && s1.Sessions.Month(day) == 3, "new week, last week kept");
Visit(s1, new DateTime(2027, 1, 20));
Check(s1.Sessions.Week == 1 && s1.Sessions.LastWeek == 0 && s1.Sessions.Year == 1 && s1.Sessions.LastYear == 3 && s1.Sessions.LastMonth(new DateTime(2027, 1, 20)) == 3, "new year; a skipped week leaves nothing as last week");
Visit(s1, new DateTime(2027, 12, 1));
Check(s1.Sessions.Months[11] == 1 && s1.Sessions.Months[0] == 1 && s1.Sessions.Total == 5, "a month a year old is overwritten");
Visit(s1, new DateTime(2027, 11, 28));
Check(s1.Sessions.Total == 6 && s1.AsOf == new DateTime(2027, 12, 1), "a clock put back a little loses nothing");
Visit(s1, new DateTime(2035, 1, 1)); Visit(s1, new DateTime(2027, 12, 2));
Check(s1.AsOf == new DateTime(2027, 12, 2) && s1.Sessions.Total == 8, "a wildly wrong clock doesn't freeze the counters");

// ---- the file
var statsDir = Directory.CreateTempSubdirectory("spotstats").FullName;
var file = Path.Combine(statsDir, "spot-stats.json");
c.Stats.Save(file); c.Stats.Save(file);
var back = Stats.Load(file, 0);
Check(back.Items["p1"].Views.Total == 2 && back.Items["p1"].Seconds.Total == Math.Round(seen.Seconds.Total, 1) && back.Sessions.Total == 2 && back.AsOf == day, "saved and read back");
Check(Stats.Load(file, 500).Items.Count == 0 && Stats.Load(file, 500).Since == 500, "going live starts the counts again");
var long1 = new Stats();
for (var i = 0; i < 800; i++) { var k = new Counting(long1); k.Activity(day.AddDays(i)); k.Tick(3, home, day.AddDays(i)); k.Activity(day.AddDays(i)); }
var long2 = long1.ToJson().Length;
for (var i = 800; i < 4000; i++) { var k = new Counting(long1); k.Activity(day.AddDays(i)); k.Tick(3, home, day.AddDays(i)); k.Activity(day.AddDays(i)); }
Check(long1.ToJson().Length < long2 + 100 && long2 < 2000, "the file doesn't grow with time (" + long1.ToJson().Length + " bytes after ten years)");
var many = new Stats();
for (var i = 0; i < Stats.MaxItems + 50; i++) many.Item("k" + i, "n", "tag");
Check(many.Items.Count == Stats.MaxItems, "made-up names can't grow it without limit");
File.WriteAllText(file, "{\"format\":1,");
Check(Stats.Load(file, 0).Items.Count == 0 && File.Exists(file + ".bad"), "a damaged file is set aside");
Check(LiveState.Parse("").Counts && LiveState.Parse("{\"since\":0}").Counts && !LiveState.Parse("{\"since\":9}").Counts && LiveState.Parse("{\"since\":9,\"exhibit\":true}").Counts, "development counts everything; live only exhibit running");
Directory.Delete(statsDir, true);

Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
return failed == 0 ? 0 : 1;
