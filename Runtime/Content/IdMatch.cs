// IdMatch.cs — carries content across renames. Pages and fields carry an "id" given to them in Unity;
// before content is laid over a build's structure, anything whose id the build knows is moved to the
// build's name for it (a renamed page or field, one moved to another page, a renamed field inside a
// collection card). Content with no id, or an unknown one, stays put and adopts the id found under
// its name. Plain C#, no Unity. The web editor has the same rule (document.ts): keep them in step.

using System.Collections.Generic;
using System.Linq;

namespace SpotCMS
{
    using Dict = Dictionary<string, object>;
    using List = List<object>;

    public static class IdMatch
    {
        private sealed class Slot { public string page, name, type; public object field; public bool matched; }

        /// <summary>Rearrange <paramref name="synced"/>'s pages to the names <paramref name="build"/> uses. Mutates synced.</summary>
        public static void Apply(Dict build, Dict synced)
        {
            var built = JsonUtil.Child(build, "pages") ?? new Dict();
            var have = JsonUtil.Child(synced, "pages");
            if (have == null) return;

            var pageById = new Dictionary<string, string>();
            var fieldById = new Dictionary<string, Slot>();
            foreach (var p in built)
            {
                var id = JsonUtil.Str(p.Value as Dict, "id");
                if (id.Length > 0 && !pageById.ContainsKey(id)) pageById[id] = p.Key;
                Index(fieldById, JsonUtil.Child(p.Value as Dict, "fields"), p.Key);
            }

            // Where each page, then each field, belongs now.
            var renamed = new Dictionary<string, string>();
            var pages = new Dict();
            var hadFields = new HashSet<string>();
            var slots = new List<Slot>();
            foreach (var p in have)
            {
                var page = p.Value as Dict;
                var id = JsonUtil.Str(page, "id");
                var known = id.Length > 0 && pageById.ContainsKey(id);
                var target = known ? pageById[id] : p.Key;
                if (target != p.Key) renamed[p.Key] = target;
                if (page == null) { pages[target] = p.Value; continue; }

                if (!(pages.TryGetValue(target, out var o) && o is Dict into))
                {
                    pages[target] = into = new Dict();
                    foreach (var kv in page) into[kv.Key] = kv.Value;
                    into["fields"] = new Dict();
                }
                else if (known)
                    foreach (var kv in page) if (kv.Key != "fields") into[kv.Key] = kv.Value;

                var fields = JsonUtil.Child(page, "fields") ?? new Dict();
                if (fields.Count > 0) hadFields.Add(target);
                slots.AddRange(fields.Select(f => Place(fieldById, target, f.Key, f.Value)));
            }

            foreach (var slot in Winners(slots))
            {
                if (!(pages.TryGetValue(slot.page, out var o) && o is Dict page)) pages[slot.page] = page = new Dict { ["fields"] = new Dict() };
                JsonUtil.Child(page, "fields")[slot.name] = slot.field;
            }

            // A page that was only emptied by its fields moving elsewhere goes with them.
            var result = new Dict();
            foreach (var p in pages)
                if (!(hadFields.Contains(p.Key) && !built.ContainsKey(p.Key) && JsonUtil.Child(p.Value as Dict, "fields")?.Count == 0))
                    result[p.Key] = p.Value;
            synced["pages"] = result;

            if (renamed.Count > 0)
                foreach (var page in result.Values) Relink(page as Dict, renamed);

            foreach (var p in built)
            {
                var page = JsonUtil.Child(result, p.Key);
                if (page == null) continue;
                var id = JsonUtil.Str(p.Value as Dict, "id");
                if (id.Length > 0) page["id"] = id;
                Label(p.Value as Dict, page);
                Adopt(JsonUtil.Child(p.Value as Dict, "fields"), JsonUtil.Child(page, "fields"));
            }
        }

        private static void Index(Dictionary<string, Slot> byId, Dict fields, string page)
        {
            foreach (var f in fields ?? new Dict())
            {
                var id = JsonUtil.Str(f.Value as Dict, "id");
                if (id.Length > 0 && !byId.ContainsKey(id)) byId[id] = new Slot { page = page, name = f.Key, type = JsonUtil.Str(f.Value as Dict, "type") };
            }
        }

        private static Slot Place(Dictionary<string, Slot> byId, string page, string name, object field)
        {
            var id = JsonUtil.Str(field as Dict, "id");
            var matched = id.Length > 0 && byId.TryGetValue(id, out var to) && to.type == JsonUtil.Str(field as Dict, "type");
            return matched
                ? new Slot { page = byId[id].page, name = byId[id].name, field = field, matched = true }
                : new Slot { page = page, name = name, field = field };
        }

        // One field per place, in original order; a match by id beats whatever merely had the name.
        private static IEnumerable<Slot> Winners(List<Slot> slots)
        {
            var winners = new Dictionary<(string, string), Slot>();
            foreach (var s in slots)
                if (!winners.TryGetValue((s.page, s.name), out var w) || (s.matched && !w.matched)) winners[(s.page, s.name)] = s;
            return slots.Where(s => winners[(s.page, s.name)] == s);
        }

        // Matching fields take the build's id and collection shape, and each entry is matched the same way.
        private static void Adopt(Dict built, Dict have)
        {
            foreach (var f in built ?? new Dict())
            {
                var b = f.Value as Dict;
                var field = JsonUtil.Child(have, f.Key);
                if (field == null || JsonUtil.Str(field, "type") != JsonUtil.Str(b, "type")) continue;
                var id = JsonUtil.Str(b, "id");
                if (id.Length > 0) field["id"] = id;
                Label(b, field);
                var template = JsonUtil.Child(b, "template");
                if (template == null) continue;
                field["template"] = template;
                foreach (var entry in (JsonUtil.Array(field, "items") ?? new List()).OfType<Dict>()) Entry(template, entry);
            }
        }

        // Unity's labels win: they describe its objects.
        private static void Label(Dict built, Dict have)
        {
            var label = JsonUtil.Str(built, "label");
            if (label.Length > 0) have["label"] = label;
        }

        private static void Entry(Dict template, Dict entry)
        {
            var have = JsonUtil.Child(entry, "fields");
            if (have == null) return;
            var byId = new Dictionary<string, Slot>();
            Index(byId, template, "");
            var fields = new Dict();
            foreach (var s in Winners(have.Select(f => Place(byId, "", f.Key, f.Value)).ToList())) fields[s.name] = s.field;
            entry["fields"] = fields;
            Adopt(template, fields);
        }

        // Page links follow a renamed page.
        private static void Relink(Dict page, Dictionary<string, string> renamed)
        {
            foreach (var field in (JsonUtil.Child(page, "fields") ?? new Dict()).Values.OfType<Dict>())
                foreach (var item in (JsonUtil.Array(field, "items") ?? new List()).OfType<Dict>())
                {
                    var type = JsonUtil.Str(field, "type");
                    if (type == "collection") Relink(item, renamed);
                    else if (type == "pageRef" && item.TryGetValue("value", out var v) && v is string name && renamed.TryGetValue(name, out var to))
                        item["value"] = to;
                }
        }
    }
}
