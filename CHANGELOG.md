# Changelog

## 1.2.3-spt5 — 2026-12-01

### Fixed

- The first peek/mini-map of a raid no longer shows a dark square. `BeginMiniMap` entered the mini
  mode before `MapScreen.Show()`, while the map view was still inactive; a frame that had not been
  laid out yet left a deferred request that `LateUpdate` could never retry on an inactive object, so
  the map kept the full-screen zoom inside the 275×275 frame. The mini limits are applied after
  `Show()` now, which also overrides the main-map zoom a freshly loaded map applies.

### Changed

- The diagnostic build no longer takes screenshots: `Texture2D.ReadPixels` ran outside the drawing
  frame and crashed the game natively (0xC0000005, `UnityPlayer.dll+0xE47876`). The render dump is
  text only, and `Diagnostics.Enabled` is switched by dropping a `diag.on` file next to the dll.

## 1.2.2-spt5 — 2026-12-01

### Fixed

- Mini map no longer collapses the map. Entering peek mode before its frame was laid out produced a
  zero zoom range, that range was stored as the main view limits, and the map was clamped to a zero
  scale — invisible, while the markers floated on an empty screen. Zero ranges are rejected now and
  the limits are re-derived from the full screen mask.
- Wishlist markers work in a scav raid. The scav profile carries its own empty wishlist and no
  hideout, so nothing matched and the intel centre lookup threw. The last non-empty (PMC) wishlist is
  remembered and reused, and the intel lookup tolerates a missing hideout.

### Changed

- The wishlist star and the floor arrow are ordinary markers now: `Markers/wishlist.png` and
  `Markers/level_arrow.png`, 30×30, tinted by `Loot marker color`, no outline. `Markers/Custom/` is gone.
- The floor arrow sits closer to the marker.
- A marker icon missing on disk is reported in the log at startup.

## 1.2.1-spt5 — 2026-11-30

Port of DynamicMaps 1.2.1 to SPT 5.0 (BepInEx 6 / IL2CPP, .NET 10) and EFT 1.3.5.1 (build 48982).

### Compatibility

- Menu hook moved from `MainMenuShowOperation.Init()` to `Execute()`; the server marker config is
  requested again, so player, boss and scav markers work.
- `CheckIfAlreadyBuilt` is inlined into `IsSameBuild` now — patched there instead.
- Reload-in-place flow was rewritten by the game; the per-grid probes are gone, swapping still works.
- `EFT.CameraControl.OpticRetrice` was removed from the game — the reticle guard is dropped.
- Build version is `48982`; a mismatched build only warns and keeps loading.
- Every patch is enabled in isolation, so one changed signature costs one feature instead of the mod.
- `UnityEngine.Color` config entries get a TOML converter — BepInXDX 6.0.0-be.59 rejects the type and
  the plugin failed to load without it.

### Markers

- Boss detection by role (`boss*` plus the event roles) instead of a fixed enum list, so new bosses such
  as `bossZryachiy` are classified correctly.
- Wishlist loot: markers are cleared on map open (no stale ghosts), a visibility line reports how many
  markers are live, and missing item icons fall back to a dot instead of an invisible marker.
- Container loot, corpses, backpacks and quest markers keep their own providers and now survive view
  changes.
- Duplicate "no sprite" warnings are logged once per template.

### Look

- Wishlisted loot is drawn with a white star (`Markers/wishlist.png`) tinted by the marker colour, at the
  same 30×30 as every other marker, with no outline.
- Floor indicator uses an arrow (`Markers/level_arrow.png`): up for above, flipped for below, on every
  marker category, tinted like the marker itself.
- Custom per-item icons are gone: the wishlist star behaves like a stock marker.
- Loot markers on other floors are drawn at 80% opacity instead of 55%.

### Mini-map

- Zoom limits are computed from the mini-map frame instead of the full-screen mask, so `Mini map zoom`
  matches the setting (0.33 no longer looks fully zoomed in).

### Housekeeping

- Render/UI diagnostics are behind a single `Diagnostics.Enabled` switch (off by default).
- `-p:SkipDeploy=true` builds without touching the game folder.
