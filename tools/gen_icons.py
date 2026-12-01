#!/usr/bin/env python3
"""Renders application icons from src/KoradPanel.App/Assets/icon.svg.

Outputs (committed to the repository, so the CI build does not need these tools):
  src/KoradPanel.App/Assets/icon.png   - 256 px, window icon (Avalonia resource)
  src/KoradPanel.App/Assets/icon.ico   - multi-size, Windows executable icon
  packaging/linux/icons/<N>.png        - hicolor theme icons for the .deb package

Requires: pip install cairosvg pillow
"""
from io import BytesIO
from pathlib import Path

import cairosvg
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "src" / "KoradPanel.App" / "Assets"
SVG = ASSETS / "icon.svg"
LINUX_ICONS = ROOT / "packaging" / "linux" / "icons"

HICOLOR_SIZES = [16, 24, 32, 48, 64, 128, 256, 512]
ICO_SIZES = [16, 24, 32, 48, 64, 128, 256]


def render(size: int) -> Image.Image:
    png = cairosvg.svg2png(url=str(SVG), output_width=size, output_height=size)
    return Image.open(BytesIO(png)).convert("RGBA")


def main() -> None:
    LINUX_ICONS.mkdir(parents=True, exist_ok=True)
    images = {size: render(size) for size in sorted(set(HICOLOR_SIZES + ICO_SIZES))}

    for size in HICOLOR_SIZES:
        images[size].save(LINUX_ICONS / f"{size}.png", optimize=True)

    images[256].save(ASSETS / "icon.png", optimize=True)
    images[256].save(ASSETS / "icon.ico", sizes=[(s, s) for s in ICO_SIZES],
                     append_images=[images[s] for s in ICO_SIZES])
    print(f"Icons written to {ASSETS} and {LINUX_ICONS}")


if __name__ == "__main__":
    main()
