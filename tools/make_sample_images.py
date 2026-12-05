"""Draws an original test character (a one-eyed capsule bot) on a busy blurred background, front and back,
so the pack pipeline can be tested end to end without anyone's real character art."""

import random
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

OUT = Path(__file__).resolve().parent / "samples"
W, H = 520, 860


def background(seed: int) -> Image.Image:
    rng = random.Random(seed)
    img = Image.new("RGB", (W, H), (70, 80, 95))
    d = ImageDraw.Draw(img)
    for _ in range(60):
        x, y = rng.randrange(W), rng.randrange(H)
        r = rng.randrange(20, 120)
        c = tuple(rng.randrange(60, 200) for _ in range(3))
        d.ellipse((x - r, y - r, x + r, y + r), fill=c)
    return img.filter(ImageFilter.GaussianBlur(18))


def bot(img: Image.Image, back: bool) -> None:
    d = ImageDraw.Draw(img)
    body, dark, glow = (236, 120, 70), (50, 45, 60), (255, 230, 120)
    # legs + wheels
    for x in (200, 320):
        d.rounded_rectangle((x - 28, 560, x + 28, 720), 20, fill=dark)
        d.ellipse((x - 40, 700, x + 40, 780), fill=dark)
        d.ellipse((x - 18, 722, x + 18, 758), fill=glow)
    # capsule body
    d.rounded_rectangle((140, 160, 380, 600), 120, fill=body)
    if back:
        d.rounded_rectangle((190, 300, 330, 470), 30, fill=dark)
        d.ellipse((235, 350, 285, 400), fill=glow)
    else:
        d.ellipse((190, 230, 330, 370), fill=(250, 250, 250))
        d.ellipse((235, 275, 285, 325), fill=dark)
        d.arc((210, 400, 310, 470), 20, 160, fill=dark, width=8)
    # arms
    d.line((140, 380, 90, 470), fill=dark, width=26)
    d.line((380, 380, 430, 300), fill=dark, width=26)
    d.ellipse((410, 250, 470, 310), fill=glow)


for name, back, seed in (("front", False, 1), ("back", True, 2)):
    img = background(seed)
    bot(img, back)
    OUT.mkdir(exist_ok=True)
    img.save(OUT / f"{name}.png")
print("written", OUT)
