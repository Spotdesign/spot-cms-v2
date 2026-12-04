# Spot CMS 2 (`uk.co.spotdesign.cms2`)

Content system for Unity museum exhibits: typed content, a media registry and a local-first boot/sync.
Separate from Spot CMS 1.x — install only one of the two in a project.

## Setup
1. Publish the project to GitHub (the lowercased repo name is the app handle) and add the package.
2. Open your scene and run **`Tools > CMS > Set Up`**: a checklist with a button for anything missing
   (app name, TextMeshPro essentials, an `appAdmin` and loading screen, the build's scene list, content
   address), and directions for Windows build support, the release token and the web editor.
3. Put **page** on containers, and on content **textNode** (TMP text), **mediaNode** (Image / RawImage),
   **videoNode** (VideoPlayer) or **collectionNode** (a repeating child layout).
4. **`Tools > CMS > Export Content`**, then **Build & Publish Release**.

The content address is `https://cms.spotd.uk/content` unless changed in `config.json` (a URL or a
folder), or set `"mode": "local"` to run on the build's content. The source holds
`<handle>/data.json`, `<handle>/assets.json`, `<handle>/media/`.

## Keeping GitHub in step
- **Export Content** saves the open scene (node ids live in it), offers to make it the build's start
  scene if the CMS isn't in the build yet, then offers to **commit and push** only what the export is
  responsible for: the content files, `app.json`, `.gitignore`, the open scenes and the build's scene
  list. The message is written for you. Earlier unpushed commits go up too.
- **Build & Publish Release** needs the CMS scene open and in the build, exports, and offers the same.
  A numbered release is built from the files on your computer, so it asks once to **commit
  everything changed in the project and push** (message "CMS release 1.1"); `.gitignore` applies, and
  files over 100 MB or merge conflicts stop it. Replacing the current release only offers the export's
  files, and warns about the rest.
- It never pulls or forces. If GitHub is ahead, the commit stays local: pull and push in GitHub Desktop.
- The release token (`~/.spot-release-token.txt`) signs the push, whatever account git is signed in to.

## Versions
Releases of this package are git tags. An exhibit fixes one in its package address
(`…/spot-cms-v2.git#2.0.0`); with no `#tag`, **Update** in Package Manager takes the newest commit.
**Set Up** shows which the project uses and offers a newer tag. Nothing updates by itself.

To make a release: raise `version` in `package.json`, note it in `CHANGELOG.md`, commit, tag that commit
with the same number and push the tag.

## Showing and hiding pages
Every **page** registers itself, hidden ones included, so scripts need no lists of objects:
```csharp
appAdmin.instance.Show("woodSamples");        // switch on and fade in (optional delay in seconds)
appAdmin.instance.Hide("woodSamples");        // fade out and switch off
appAdmin.instance.ShowOnly("results");        // show it, hide the pages beside it (same parent)
appAdmin.instance.Page("results").Show(0.5f); // or hold the page itself
```
Pages fade over the content setting **`fadeSpeed`** (seconds, 1 for new apps), so editors can change the
pace of the whole app; tick **Own Fade Time** on a page that should differ.
On the **page**: a wait before showing, a **stagger** between its switched-on direct children (0.1 s by
default; 0 fades the page as one), **slide from** an offset, and *On Shown* / *On Hidden* events. For
buttons, `ShowNow` and `HideNow`.

**Invisible click areas need nothing:** fading never changes a child's own alpha, so a graphic or group
set to 0 stays at 0 and still receives clicks. While a page is leaving, nothing on it can be pressed.
Only the exceptions need **pageItem** on a child: **Ignore** (the fade leaves it exactly as set, so
something visible stays solid until the page switches off) or **Delay**. Interface pages fade; other
objects simply switch on and off. Alphas and positions are put back afterwards, so switching a page on
yourself still works.

## Views and sessions
Counted by themselves; no names to type.
- A **session** starts at the first touch, click or key and ends after `timeOutLength` seconds (a content
  setting, 30 by default) of nothing. `appAdmin.instance.SessionEnded` is a good moment to go back to
  your attract screen.
- A **view** is a **page**, or the entry a **Single** collection shows, staying on screen for two seconds
  of a session. Time on it is counted up to the visitor's last touch.
- Untick **Count Views** on a page that is only a container. For a page that slides or scrolls in while
  staying on, call `page.View()`. Count anything else with `appAdmin.instance.Count("play film")`.
- If the visitor does something Unity's input can't see (hand tracking, a sensor) or is watching something
  long, call `appAdmin.instance.Activity()` while it goes on.
- In the editor each session and view is written to the Console, and nothing is saved.

A build keeps `spot-stats.json` in `persistentDataPath`: all-time, this and last week and year, and the
last twelve months, per page, so it stays the same size for years. Pages are keyed by their hidden id,
so renaming keeps their history. `spot-live.json` beside it (`since`, `exhibit`; written by Spot Admin)
restarts the counts when a project goes live, after which only exhibit running counts. Only counts are
kept: nothing about visitors.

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
- **Set Up**: the project checklist.
- **Page Handles**: a cheat sheet of the open scene's pages and fields, with search and copy buttons for
  the handle, the key or the line of code. **Copy sheet** takes the lot.
- **Open Web Editor**: this app's page in the web editor (sign in if asked).
- **Export Content**: scene text, image and video fields into `data.json`; offers to remove unused keys, then to commit and push.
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
