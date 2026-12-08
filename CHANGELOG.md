# Changelog

## [Unreleased]

## [2.4.0] - 2026-12-08
### Added
- **Page Handles** lists the entry handles editors have set in the CMS, from the published content.

## [2.3.0] - 2026-12-08
### Added
- Content can be carried to a PC by hand: a zip exported by Spot Admin, or an edited `data.json`, left in
  the `import` folder beside an app that has no Spot Admin is taken in at the next start. It stays until
  the source publishes something newer. A file that can't be used is left, with the reason in a `.problem.txt` beside it.
### Changed
- A numbered release offers to commit and push the whole project, instead of stopping and listing files.
- Pages fade over the content setting `fadeSpeed` unless **Own Fade Time** is ticked; default 1 s.
- New pages stagger their switched-on children by 0.1 s. Pages already in a scene keep their saved stagger.

## [2.2.1] - 2026-12-04
The same code as tag 2.2.0, with the version number set.

### Fixed
- A tap that went down and up within one frame didn't start a session.

### Added
- Views and sessions counted automatically into a fixed-size `spot-stats.json`: pages, the entry a Single
  collection shows, `Count(name)`, `page.View()`, `Activity()`, `SessionStarted` / `SessionEnded`.

## [2.1.0] - 2026-12-04
### Added
- `Tools > CMS > Page Handles`: the scene's handles and keys, ready to copy into scripts.
- `appAdmin.Show / Hide / ShowOnly / Page(handle)`: pages fade in and out by handle, with delay,
  stagger and slide on the page and **pageItem** for exceptions.

## [2.0.0] to [2.0.2] - 2026-12-04
### Added
- `Tools > CMS > Open Web Editor`, straight to this app.
- `Tools > CMS > Set Up` checklist, including the package version in use and any newer tagged one. Export Content and Build & Publish keep GitHub in step (commit and
  push the export; a numbered release must match a commit) and keep the CMS scene in the build.
- Phase 1: v2 `data.json` / `assets.json`, `config.json`, local-first boot/sync with incremental
  media download, staged commit and orphan cleanup, late-safe Ready, content and media API.
- The kiosk rejects a `data.json` / `assets.json` pair from different publishes.
- Built apps write warnings and errors to `spot-log.jsonl`; `app.json` is marked `"cms": 2`.
- Export Content fills in the default content address and ignores the local `config.json` in git.
- Label, fixed handle and hidden id on pages and nodes: renaming objects changes labels only.
- `collectionNode`: child layouts defined in the scene, listed or shown one at a time; `Entry("name")`.
- Inspector list of item / entry names found in the project's content.
- `mediaNode`, `videoNode` and a drop-in `BootScreen`; export creates image and video fields.
- Text key export and Build & Publish carried over from Spot CMS 1.0.7, reworked for v2 files.
- The app handle is the lowercased GitHub repo name; Build & Publish blocks a mismatching `config.json`.
- `Tools > CMS` reduced to Export Content, Reset Local Content and Build & Publish Release.
