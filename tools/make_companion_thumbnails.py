"""Crop the companion-card thumbnails from current production renders.

Inputs are the offscreen renders written by qa/BreedChecks.exe
(qa/breeds/westie-threequarter.png and qa/breeds/corgi-idle.png).
Outputs are the small embedded card images in assets/.
Requires Pillow; the desktop pet itself never runs this script.
"""
from pathlib import Path
import sys

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
SIZE = 112
# (source render, square crop box in source pixels, output)
JOBS = [
    ("qa/breeds/westie-threequarter.png", (228, 72, 428, 272), "assets/companion-westie.png"),
    ("qa/breeds/corgi-idle.png", (138, 26, 342, 230), "assets/companion-corgi.png"),
]


def main() -> int:
    for source, box, output in JOBS:
        path = ROOT / source
        if not path.exists():
            print(f"missing render: {path} (run qa/run.ps1 -CorgiOnly first)")
            return 1
        image = Image.open(path).convert("RGBA").crop(box)
        image = image.resize((SIZE, SIZE), Image.LANCZOS)
        # Flatten onto the card colour so the rounded thumbnail has no fringe.
        card = Image.new("RGBA", image.size, (236, 241, 233, 255))
        card.alpha_composite(image)
        card.convert("RGB").save(ROOT / output, optimize=True)
        print(f"wrote {output} from {source} {box}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
