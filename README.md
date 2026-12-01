# SPT-DynamicMaps (SPT 5.0 port)

Replaces the stock Escape From Tarkov map screen with a custom one: a full-screen out-of-raid map
with a map selector, and an in-raid map with player, boss, scav, quest, extract, airdrop, BTR,
corpse, backpack, container and wishlist-loot markers, plus an optional mini-map.

This is a fork of [acidphantasm / mpstark's DynamicMaps](https://github.com/acidphantasm/SPT-DynamicMaps)
ported to **SPT 5.0** (BepInEx 6 / IL2CPP, .NET 10).

## Requirements

| | |
|---|---|
| SPT | 5.0.0 |
| EFT | 1.3.5.1 (build 48982) |
| Loader | BepInXDX 6.0.0-be.59 (BepInEx 6 IL2CPP) |
| Client core | SPTushonka (`com.sptushonka.core`) |

A different game build does not block loading: the mod logs a warning and continues, so a patch that
no longer matches costs one feature and one log line instead of the whole plugin.

## Install

```
EscapeFromTarkov/
├─ BepInEx/plugins/mpstark-dynamicmaps/     ← DynamicMaps.dll, Maps/, Markers/
└─ SPT_Runtime/user/mods/DynamicMaps/       ← server part
```

Config: `BepInEx/config/com.mpstark.dynamicmaps.cfg`. Logs: `BepInEx/LogOutput.log`, the mod writes
under the `DynamicMaps` tag.

## Build

```
dotnet build Plugin/DynamicMaps.csproj -c Release
```

The post-build step copies the plugin into `E:\EscapeFromTarkov` and packs
`Plugin/release/DynamicMaps-<version>.zip` (override paths with `-p:TarkovDir=...`).

While the game is running it locks the plugin dll, so use:

```
dotnet build Plugin/DynamicMaps.csproj -c Release -p:SkipDeploy=true
```

## Map images

Layers ship as PNG because the game cannot parse SVG at runtime: the IL2CPP build exposes
`Unity.VectorGraphics.VectorUtils` but not `SVGParser.ImportSVG`, so the original in-game SVG
loader cannot be restored. The SVGs are kept next to their PNGs as the source of truth and
`tools/bake-maps.py` re-renders them at any density:

```
python tools/bake-maps.py --dry-run            # what changes at 2 px/m
python tools/bake-maps.py --px-per-meter 2     # re-render every layer
python tools/bake-maps.py --only woods,streets --px-per-meter 3
```

One SVG unit equals one world metre, so `--px-per-meter` is literally the resvg zoom factor.
Needs [resvg](https://github.com/linebender/resvg/releases). Every layer now ships at 2 px/m, up from
1.3–1.5 px/m for the big maps (Labs and Labyrinth were already denser at 4.9 and 12.2).

## Custom loot icons

Drop a PNG into `BepInEx/plugins/mpstark-dynamicmaps/Markers/Custom/`, named either by template id
(`6a31824878450ec91c0ea1ae.png`) or by item type (`Info.png`). Lookup order: template → type →
`wishlist.png` → game icon → dot.

Icons are white silhouettes with transparency: the marker colour (`Loot marker color` in the config)
is multiplied over them, so a coloured picture loses everything outside the red channel.

Shipped defaults:

- `wishlist.png` — marker for wishlisted loot
- `level_arrow.png` — above/below indicator, shown on every marker that is on another floor

## Repository layout

```
Plugin/            client plugin (patches, markers, UI, map resources)
Server/            SPT server part (/dynamicmaps/load)
analysis/          porting notes, crash reports and release notes
```

## Credits and licence

Original mod © Michael P. Starkweather, MIT — see `LICENSE`. Map images come from
[TarkovData](https://github.com/TarkovTracker/tarkovdata/) and
[TarkovDev](https://github.com/the-hideout/tarkov-dev). SPT 5.0 / IL2CPP port by
[Peppper74](https://github.com/Peppper74).
