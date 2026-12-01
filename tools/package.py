"""Packs the release zip: BepInEx plugin + SPT server mod, no SVG sources.

Usage: python tools/package.py [--version 1.2.2]
"""

import argparse
import pathlib
import sys
import zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
PLUGIN_OUT = ROOT / "Plugin/bin/Release/net10.0/DynamicMaps.dll"
SERVER_OUT = ROOT / "Server/bin/Release/mpstark-dynamicmaps/mpstark-dynamicmaps.dll"
PLUGIN_RES = ROOT / "Plugin/Resources"
SERVER_CFG = ROOT / "Server/config.json"

PLUGIN_DIR = "BepInEx/plugins/mpstark-dynamicmaps"
SERVER_DIR = "SPT_Runtime/user/mods/DynamicMaps"


def collect() -> list[tuple[pathlib.Path, str]]:
    for path in (PLUGIN_OUT, SERVER_OUT, SERVER_CFG):
        if not path.is_file():
            sys.exit(f"missing build output: {path}")

    entries: list[tuple[pathlib.Path, str]] = [
        (PLUGIN_OUT, f"{PLUGIN_DIR}/DynamicMaps.dll"),
        (ROOT / "LICENSE", f"{PLUGIN_DIR}/LICENSE"),
        (SERVER_OUT, f"{SERVER_DIR}/mpstark-dynamicmaps.dll"),
        (SERVER_CFG, f"{SERVER_DIR}/config.json"),
        (ROOT / "LICENSE", f"{SERVER_DIR}/LICENSE"),
    ]

    for png in sorted((PLUGIN_RES / "Markers").glob("*.png")):
        entries.append((png, f"{PLUGIN_DIR}/Markers/{png.name}"))

    # maps ship as baked PNG + jsonc; the SVG sources stay in the repository
    for path in sorted((PLUGIN_RES / "Maps").rglob("*")):
        if path.is_file() and path.suffix.lower() != ".svg":
            rel = path.relative_to(PLUGIN_RES / "Maps").as_posix()
            entries.append((path, f"{PLUGIN_DIR}/Maps/{rel}"))

    return entries


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--version", default=(ROOT / "Plugin/VERSION.txt").read_text().strip())
    args = parser.parse_args()

    out_dir = ROOT / "Plugin/release"
    out_dir.mkdir(parents=True, exist_ok=True)
    out = out_dir / f"DynamicMaps-{args.version}.zip"

    entries = collect()
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as zf:
        for src, arc in entries:
            zf.write(src, arc)

    size = out.stat().st_size
    print(f"{out.name}: {len(entries)} files, {size / 1024 / 1024:.2f} MB ({size} bytes)")

    with zipfile.ZipFile(out) as zf:
        names = zf.namelist()
    assert all(n.startswith(("BepInEx/", "SPT_Runtime/")) for n in names), "unexpected root"
    assert f"{PLUGIN_DIR}/DynamicMaps.dll" in names
    assert f"{SERVER_DIR}/mpstark-dynamicmaps.dll" in names
    assert not any(n.endswith(".svg") for n in names), "SVG leaked into the archive"
    print("structure ok")


if __name__ == "__main__":
    main()
