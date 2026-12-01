#!/usr/bin/env python3
"""Bake map layer SVGs into the PNGs the plugin actually loads.

The mod cannot parse SVG at runtime: the IL2CPP build of the game exposes
Unity.VectorGraphics.VectorUtils (tessellation) but not SVGParser.ImportSVG, so
every layer has to be a raster image. The SVGs stay in the repository as the
source of truth and this script turns them into PNGs at a chosen density.

One SVG unit is a world metre on most maps, but not on all: Labs draws at 4.9 units per metre and
Labyrinth at ~9.1. The zoom factor is therefore derived per map from its Bounds in the jsonc.

Usage:
    python tools/bake-maps.py --dry-run
    python tools/bake-maps.py --px-per-meter 2
    python tools/bake-maps.py --only labs --px-per-meter 5 --force

Requires resvg: https://github.com/linebender/resvg/releases
(PATH, --resvg, or %LOCALAPPDATA%\\hermes\\bin\\resvg.exe)
"""

from __future__ import annotations

import argparse
import os
import re
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MAPS = ROOT / "Plugin" / "Resources" / "Maps"

VIEWBOX = re.compile(r'viewBox\s*=\s*"([^"]+)"')
WIDTH = re.compile(r'\bwidth\s*=\s*"([\d.]+)(?:px)?"')
HEIGHT = re.compile(r'\bheight\s*=\s*"([\d.]+)(?:px)?"')
NUM = r"(-?[\d.]+)"
BOUNDS = re.compile(
    r'"Bounds"\s*:\s*\{\s*"Min"\s*:\s*\{\s*"x"\s*:\s*' + NUM + r'\s*,\s*"y"\s*:\s*' + NUM +
    r'\s*\}\s*,\s*"Max"\s*:\s*\{\s*"x"\s*:\s*' + NUM + r'\s*,\s*"y"\s*:\s*' + NUM
)


def find_resvg(explicit: str | None) -> str:
    candidates = [
        explicit,
        shutil.which("resvg"),
        os.path.join(os.environ.get("LOCALAPPDATA", ""), "hermes", "bin", "resvg.exe"),
        os.path.join(os.environ.get("LOCALAPPDATA", ""), "Programs", "resvg", "resvg.exe"),
    ]
    for c in candidates:
        if c and Path(c).is_file():
            return str(c)
    sys.exit("resvg not found. Download it from https://github.com/linebender/resvg/releases "
             "or pass --resvg PATH")


def svg_size(path: Path) -> tuple[float, float] | None:
    head = path.read_text(encoding="utf-8", errors="ignore")[:4096]

    m = VIEWBOX.search(head)
    if m:
        parts = m.group(1).replace(",", " ").split()
        if len(parts) == 4:
            try:
                w, h = float(parts[2]), float(parts[3])
                if w > 0 and h > 0:
                    return w, h
            except ValueError:
                pass

    w, h = WIDTH.search(head), HEIGHT.search(head)
    if w and h:
        return float(w.group(1)), float(h.group(1))

    return None


def map_world_size(map_dir: Path) -> tuple[float, float] | None:
    """Size of the map in metres, read from the jsonc next to the Layers folder."""
    for jsonc in sorted(map_dir.glob("*.jsonc")) + sorted(map_dir.glob("*.json")):
        m = BOUNDS.search(jsonc.read_text(encoding="utf-8-sig", errors="ignore"))
        if m:
            x1, y1, x2, y2 = (float(g) for g in m.groups())
            return abs(x2 - x1), abs(y2 - y1)
    return None


def png_size(path: Path) -> tuple[int, int] | None:
    try:
        with open(path, "rb") as f:
            header = f.read(26)
        if header[:8] != b"\x89PNG\r\n\x1a\n":
            return None
        return int.from_bytes(header[16:20], "big"), int.from_bytes(header[20:24], "big")
    except OSError:
        return None


def vram_mb(w: int, h: int) -> float:
    """RGBA32, plus a third for the mip chain the sprite keeps around."""
    return w * h * 4 / 1024 / 1024 * 1.33


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--px-per-meter", type=float, default=2.0, help="target density (default 2.0)")
    ap.add_argument("--only", default="", help="comma separated map folder substrings, e.g. woods,streets")
    ap.add_argument("--force", action="store_true", help="re-render even if the PNG is already at density")
    ap.add_argument("--dry-run", action="store_true", help="print what would change and exit")
    ap.add_argument("--include-combined", action="store_true", help="also bake Layers/SVG/*.svg (2D overviews)")
    ap.add_argument("--max-megapixels", type=float, default=40.0, help="refuse anything larger (default 40)")
    ap.add_argument("--resvg", default=None, help="path to resvg.exe")
    args = ap.parse_args()

    resvg = None if args.dry_run else find_resvg(args.resvg)
    only = [s.strip().lower() for s in args.only.split(",") if s.strip()]

    total_before = total_after = 0
    count = skipped = 0
    rows: list[str] = []

    for svg in sorted(MAPS.rglob("*.svg")):
        rel = svg.relative_to(MAPS)
        if not args.include_combined and rel.parent.name.lower() == "svg":
            continue
        if only and not any(o in str(rel).lower() for o in only):
            continue

        png = svg.with_suffix(".png")
        if not png.exists():
            rows.append(f"  ! {rel}: нет PNG рядом, пропуск")
            continue

        size = svg_size(svg)
        if not size:
            rows.append(f"  ! {rel}: не разобрал viewBox, пропуск")
            continue

        old = png_size(png)

        # layer folder is <Map>/Layers, so the map root is two levels up
        world = map_world_size(svg.parent.parent)
        if not world:
            rows.append(f"  ! {rel}: не нашёл Bounds в jsonc, пропуск")
            continue

        # sums instead of per-axis ratios: rotated maps swap width and height
        zoom = args.px_per_meter * (world[0] + world[1]) / (size[0] + size[1])
        target_w, target_h = round(size[0] * zoom), round(size[1] * zoom)
        if target_w * target_h / 1e6 > args.max_megapixels:
            rows.append(f"  ! {rel}: {target_w}x{target_h} больше --max-megapixels, пропуск")
            continue
        achieved = target_w / world[0]

        if old and not args.force and abs(old[0] - target_w) <= max(2, target_w * 0.02):
            skipped += 1
            continue

        before = png.stat().st_size
        if args.dry_run:
            after = before
        else:
            assert resvg is not None
            # resvg is a native Windows binary: it wants C:/style paths, not MSYS ones
            subprocess.run(
                [resvg, "-z", f"{zoom:.4f}", str(svg).replace("\\", "/"),
                 str(png).replace("\\", "/")],
                check=True,
            )
            after = png.stat().st_size

        total_before += before
        total_after += after
        count += 1
        rows.append(
            f"  {rel.parent.parent.name:24} {rel.name:34} "
            f"{old[0] if old else 0:5}px → {target_w:5}px  "
            f"{before/1024:7.0f} KB → {after/1024:7.0f} KB  VRAM {vram_mb(target_w, target_h):5.1f} MB"
        )

    print("\n".join(rows))
    verb = "будет перерендерено" if args.dry_run else "перерендерено"
    print(f"\n{verb}: {count}, без изменений: {skipped}")
    if count and not args.dry_run:
        print(f"вес PNG: {total_before/1024/1024:.1f} MB → {total_after/1024/1024:.1f} MB")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
