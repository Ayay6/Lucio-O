"""Turn one or two character images into a Lucio-O character pack.

    tools/.venv/Scripts/python tools/make_pack.py --front FRONT.png [--back BACK.png] --name NAME

The pack is a folder under packs/NAME with trimmed transparent PNGs and a manifest.json that maps
the pet's motion states to frames. Backgrounds are removed with rembg unless the image already has
transparency (or --keep-background is given). Missing animation frames are filled in by the pet at
runtime (bob while skating, lean, squash, afterimages), so a single still per side is enough to run.

Setup once:  python -m venv tools/.venv && tools/.venv/Scripts/python -m pip install "rembg[cpu]" pillow
"""

from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

from PIL import Image

PROJECT_ROOT = Path(__file__).resolve().parent.parent
FRAME_HEIGHT_PX = 320
ALPHA_THRESHOLD = 16
MARGIN_PX = 4


def has_transparency(image: Image.Image) -> bool:
    if image.mode != "RGBA":
        return False
    alpha = image.getchannel("A")
    transparent = sum(alpha.histogram()[:250])
    return transparent > 0.05 * image.width * image.height


def cut_out(path: Path, keep_background: bool) -> Image.Image:
    image = Image.open(path).convert("RGBA")
    if keep_background or has_transparency(image):
        return image
    from rembg import remove  # imported lazily: slow to load and only needed here

    return remove(image)


def trim_and_scale(image: Image.Image) -> Image.Image:
    mask = image.getchannel("A").point(lambda a: 255 if a > ALPHA_THRESHOLD else 0)
    box = mask.getbbox()
    if box is None:
        raise SystemExit("Background removal left nothing; try --keep-background with a pre-cut PNG.")
    left, top, right, bottom = box
    image = image.crop((max(0, left - MARGIN_PX), max(0, top - MARGIN_PX),
                        min(image.width, right + MARGIN_PX), min(image.height, bottom + MARGIN_PX)))
    width = round(image.width * FRAME_HEIGHT_PX / image.height)
    return image.resize((width, FRAME_HEIGHT_PX), Image.LANCZOS)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--front", required=True, type=Path, help="Image of the character seen from the front.")
    parser.add_argument("--back", type=Path, help="Optional image from behind; used while airborne.")
    parser.add_argument("--name", required=True, help="Pack name; output goes to packs/NAME.")
    parser.add_argument("--out", type=Path, default=PROJECT_ROOT / "packs", help="Parent folder for packs.")
    parser.add_argument("--faces", choices=["left", "right"], default="right",
                        help="Which way the front image looks; the pet flips it to match travel direction.")
    parser.add_argument("--height", type=float, default=2.6,
                        help="On-screen height in body radii (the default frog is about 2).")
    parser.add_argument("--keep-background", action="store_true", help="Skip background removal.")
    args = parser.parse_args()

    out_dir = args.out / args.name
    out_dir.mkdir(parents=True, exist_ok=True)

    frames: dict[str, Path] = {"front": args.front}
    if args.back:
        frames["back"] = args.back

    for label, source in frames.items():
        print(f"{label}: {source} -> cutting out...", flush=True)
        trim_and_scale(cut_out(source, args.keep_background)).save(out_dir / f"{label}.png")

    airborne = "back.png" if args.back else "front.png"
    manifest = {
        "format": 1,
        "name": args.name,
        "faces": args.faces,
        "height": args.height,
        "fps": 8,
        "procedural_bob": True,
        "animations": {
            "wall_ride": ["front.png"],
            "landing": ["front.png"],
            "dragged": ["front.png"],
            "airborne": [airborne],
        },
    }
    (out_dir / "manifest.json").write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    print(f"Pack written to {out_dir}")
    print(f"Run it (PowerShell):  .\\run.cmd --pack {out_dir}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
