"""Builds the bundled "call" icon pack from the Lucide SVGs in assets/lucide.

A headless Chrome or Edge draws all icons on one transparent sheet and ffmpeg cuts it into lossless WebP
images. Ids and dates are fixed, so the same icons always give the same pack.

Usage: python scripts/build-icon-pack.py <chrome.exe> <call.macroDeckIconPack>
Then:  macrodeck-plugin icon-pack add <call.macroDeckIconPack> --key call --source src/FuSan21.ZoomPlugin --force
"""

import json
import pathlib
import subprocess
import sys
import tempfile
import uuid
import zipfile

SIZE = 256
# Macro Deck stretches an icon over the whole button, so the margin belongs to the image.
MARGIN = 52
DATE = (2026, 12, 25, 0, 0, 0)
STAMP = "2026-12-25T00:00:00Z"
NAMESPACE = uuid.uuid5(uuid.NAMESPACE_URL, "https://github.com/FuSan21/Macro-Deck-Zoom-Plugin/icon-pack/call")
# White strokes for dark buttons, which is the default, and dark strokes for light ones.
SCHEMES = {"dark": "#ffffff", "light": "#1f2937"}


def draw_sheet(browser, sources, folder):
    icons = "".join(source.read_text(encoding="utf-8") for source in sources)
    style = (
        "html,body{margin:0;overflow:hidden}div{display:flex}"
        f"svg{{flex:none;box-sizing:border-box;width:{SIZE}px;height:{SIZE}px;padding:{MARGIN}px}}"
    )
    rows = "".join(f'<div style="color:{color}">{icons}</div>' for color in SCHEMES.values())
    page = folder / "sheet.html"
    page.write_text(f"<!doctype html><style>{style}</style>{rows}", encoding="utf-8")
    sheet = folder / "sheet.png"
    subprocess.run(
        [browser, "--headless=new", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=1",
         f"--user-data-dir={folder / 'profile'}", "--default-background-color=00000000",
         f"--window-size={SIZE * len(sources)},{SIZE * len(SCHEMES)}", f"--screenshot={sheet}", page.as_uri()],
        check=True, capture_output=True, timeout=60)
    return sheet


def cut(sheet, column, row, folder):
    image = folder / "icon.webp"
    subprocess.run(
        ["ffmpeg", "-loglevel", "error", "-y", "-i", str(sheet),
         "-vf", f"crop={SIZE}:{SIZE}:{column * SIZE}:{row * SIZE}",
         "-c:v", "libwebp", "-lossless", "1", "-pix_fmt", "bgra", str(image)],
        check=True, timeout=60)
    return image.read_bytes()


def describe(icon_id, name, **extra):
    return {
        "id": str(icon_id), "name": name, "width": SIZE, "height": SIZE, "isAnimated": False,
        "originalFileName": f"{name}.svg", "originalFormat": "Svg", "state": "Ready",
        "availableSizes": [], "createdAt": STAMP, "updatedAt": STAMP, **extra,
    }


def main(browser, output):
    sources = sorted((pathlib.Path(__file__).resolve().parent.parent / "assets" / "lucide").glob("*.svg"))
    icons, files = [], {}
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as temporary:
        folder = pathlib.Path(temporary)
        sheet = draw_sheet(browser, sources, folder)
        for column, source in enumerate(sources):
            name, appearances = source.stem, []
            icon_id = uuid.uuid5(NAMESPACE, name)
            for row, scheme in enumerate(SCHEMES):
                image = cut(sheet, column, row, folder)
                appearance_id = uuid.uuid5(NAMESPACE, f"{name}/{scheme}")
                files[f"icons/{appearance_id}/master.webp"] = image
                appearances.append(describe(appearance_id, name, traits={"colorScheme": scheme}))
                if row == 0:
                    files[f"icons/{icon_id}/master.webp"] = image
            icons.append(describe(icon_id, name, appearances=appearances))

    pack = {
        "id": str(uuid.uuid5(NAMESPACE, "pack")),
        "name": "Zoom call controls",
        "description": "Lucide icons (ISC license) used by the Zoom Plugin.",
        "author": "Lucide Icons and Contributors",
        "version": "1.70.0",
        "isDefault": False, "isReadOnly": False, "sourceType": "User",
        "createdAt": STAMP, "updatedAt": STAMP, "icons": icons,
        "ai": {"interaction": False, "generatedContent": False, "generatedAssets": False},
    }
    files["pack.json"] = json.dumps(pack, indent=2)
    with zipfile.ZipFile(output, "w", zipfile.ZIP_STORED) as archive:
        for path in sorted(files):
            archive.writestr(zipfile.ZipInfo(path, date_time=DATE), files[path])
    print(f"Wrote {len(icons)} icons to {output}")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2])
