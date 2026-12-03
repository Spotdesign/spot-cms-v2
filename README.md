# Spot CMS 2 (`uk.co.spotdesign.cms2`)

Content system for Unity museum exhibits: typed content, a media registry and a local-first boot/sync.
Separate from Spot CMS 1.x — install only one of the two in a project.

## Setup
1. Add the package, put **appAdmin** on your controller object, **page** on containers, and on content:
   **textNode** (TMP text), **mediaNode** (Image / RawImage), **videoNode** (VideoPlayer),
   **collectionNode** (a repeating child layout).
   Optionally add **BootScreen** to an empty object for the loading/progress screen.
2. Open the project from its git checkout with a GitHub `origin`: the lowercased repo name is the app handle.
   `Tools > CMS > Export Content` (creates `data.json` and `config.json` the first time).
3. The first export fills `config.json` with the standard content address (`https://cms.spotd.uk/content`)
   and adds the project-root copy to `.gitignore`. Change `contentUrl` for another source (a URL or a
   folder), or set `"mode": "local"` to run on the build's content.
   The source holds `<handle>/data.json`, `<handle>/assets.json`, `<handle>/media/`.

## Collections
Put **collectionNode** on a container; its first child is the template, laid out with the nodes above.
`Export Content` records the template's shape (a new collection starts with one entry holding what the
scene shows); the CMS then adds, orders and fills entries. **List** layout copies the template per
entry; **Single** shows one, chosen with `Show(index)` or `Show("name")`. In List layout
`Entry("name")` returns that entry's copy (names are exact, and authored in the CMS).

The Inspector offers the names found in this project's content beside **Item Name** (mediaNode,
videoNode) and **Entry Name** (collectionNode); press Play once to sync new ones, then reselect.

## Labels, handles and renaming
**Export Content** gives each page and node a **handle** (used in keys: `getText("attract-title")`) and
a hidden id, stored on the components, so commit your scenes with `data.json`. Renaming an object only
changes its **label** in the editor (or type a Label on the component). Change a Handle only on purpose:
content follows it, scripts need editing. Entry and media item handles are made in the editor from
their first label.

## Menu (`Tools > CMS`)
- **Export Content**: scene text, image and video fields into `data.json`; offers to remove unused keys.
- **Reset Local Content**: delete this machine's local copy so the next Play starts fresh.
- **Build & Publish Release…**: includes the app handle (`app.json`).

## Use
```csharp
appAdmin.instance.OnReady += StartExperience;   // safe before or after Ready
appAdmin.instance.getText("attract-title");   // page handle - field handle
var id = appAdmin.instance.GetField("Attract-Background").Item("night").Value;
appAdmin.instance.GetTexture(id);               // GetFilePath(id) for VideoPlayer.url
appAdmin.instance.GetField("Attract-Objects").Item(1).Field("title").Item().Value;
```

## Tests
- Core, no Unity: `cd Tests~/core && dotnet run`
- Boot scenarios: PlayMode tests in the `spot-cms-v2-test` project (serve `Tests~/static-source` on :8099).

Standalone Windows/macOS/Linux only (StreamingAssets is read with `File`).

## Not yet built
`page.Show`, page auto-detect, the admin app/dashboard and the hub.
