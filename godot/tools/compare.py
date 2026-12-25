#!/usr/bin/env python3
"""Compares a picture from the browser version with one from Godot.

    python3 godot/tools/compare.py <web> <godot> [--out side.png] [--json] [--limit 0.10]

Prints numbers and, with --out, writes a sheet: web, Godot, difference. Exit code 1 if the mean linear
luminance differs by more than the limit (10 % by default), 2 if the pictures cannot be compared.

All ratios are Godot / web, so 1.10 means that Godot is 10 % brighter.
"""
import argparse
import json
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

LUMA = np.array([0.2126, 0.7152, 0.0722])
PERCENTILES = (5, 25, 50, 75, 95, 99)


def load(path):
    return Image.open(path).convert("RGB")


def to_linear(encoded):
    return np.where(encoded <= 0.04045, encoded / 12.92, ((encoded + 0.055) / 1.055) ** 2.4)


def ratio(b, a):
    """b / a; two (nearly) black values count as equal."""
    if max(a, b) < 1e-5:
        return 1.0
    return float(b / max(a, 1e-9))


def measure(web, godot):
    a, b = (np.asarray(p, dtype=np.float64) / 255 for p in (web, godot))
    la, lb = to_linear(a), to_linear(b)
    ya, yb = la @ LUMA, lb @ LUMA
    ea, eb = a @ LUMA, b @ LUMA
    colour_a, colour_b = la.mean((0, 1)), lb.mean((0, 1))
    brightness = ratio(yb.mean(), ya.mean())
    pa, pb = np.percentile(ea, PERCENTILES), np.percentile(eb, PERCENTILES)
    flat_a, flat_b = ea - ea.mean(), eb - eb.mean()
    spread = np.sqrt((flat_a**2).mean() * (flat_b**2).mean())
    tiles = [
        [ratio(tb.mean(), ta.mean()) for ta, tb in zip(np.array_split(ra, 4, 1), np.array_split(rb, 4, 1))]
        for ra, rb in zip(np.array_split(ya, 3, 0), np.array_split(yb, 3, 0))
    ]
    return {
        "luminance": {"web": float(ya.mean()), "godot": float(yb.mean()), "ratio": brightness},
        "srgb_mean": {"web": float(ea.mean()), "godot": float(eb.mean())},
        # Colour cast alone: brightness is divided out
        "colour_ratio": [ratio(y, x) / max(brightness, 1e-9) for x, y in zip(colour_a, colour_b)],
        "percentiles": {f"p{p}": [float(x), float(y)] for p, x, y in zip(PERCENTILES, pa, pb)},
        "contrast": {"web": float(ea.std()), "godot": float(eb.std())},
        "clipped_percent": [float((e > 0.98).mean() * 100) for e in (ea, eb)],
        "black_percent": [float((e < 0.01).mean() * 100) for e in (ea, eb)],
        "mean_difference_levels": float(np.abs(a - b).mean() * 255),
        "structure": float((flat_a * flat_b).mean() / spread) if spread > 1e-9 else 1.0,
        "tiles": tiles,
    }


def report(m, limit):
    y, s, k = m["luminance"], m["srgb_mean"], m["contrast"]
    verdict = "ok" if abs(y["ratio"] - 1) <= limit else f"OUTSIDE {limit:.0%}"
    print(f"luminance ratio   {y['ratio']:.3f}   ({verdict}; mean linear, web {y['web']:.4f}, godot {y['godot']:.4f})")
    print(f"mean sRGB         web {s['web']:.3f}   godot {s['godot']:.3f}")
    print("colour cast       " + "   ".join(f"{n} {v:.3f}" for n, v in zip("RGB", m["colour_ratio"])) + "   (1 = same hue)")
    print("percentiles sRGB  " + "   ".join(f"{n} {a:.3f}/{b:.3f}" for n, (a, b) in m["percentiles"].items()) + "   (web/godot)")
    print(f"contrast          web {k['web']:.3f}   godot {k['godot']:.3f}")
    print("white, black      web {:.1f} % {:.1f} %   godot {:.1f} % {:.1f} %".format(
        m["clipped_percent"][0], m["black_percent"][0], m["clipped_percent"][1], m["black_percent"][1]))
    print(f"mean difference   {m['mean_difference_levels']:.2f} of 255   structure {m['structure']:.3f}   (1 = same shapes in the same places)")
    print("ratio by region   " + "\n                  ".join("  ".join(f"{v:5.2f}" for v in row) for row in m["tiles"]))


def sheet(web, godot, m, path):
    """Web and Godot side by side, below them the difference (four times amplified) and both halves in one picture."""
    w, h = web.size
    bar = 34
    a, b = (np.asarray(p, dtype=np.int16) for p in (web, godot))
    difference = Image.fromarray(np.clip(128 + (b - a) * 4, 0, 255).astype(np.uint8))
    split = web.copy()
    split.paste(godot.crop((w // 2, 0, w, h)), (w // 2, 0))
    ImageDraw.Draw(split).line((w // 2, 0, w // 2, h), fill=(255, 160, 0))
    out = Image.new("RGB", (2 * w, 2 * (h + bar)), (24, 24, 24))
    draw, font = ImageDraw.Draw(out), ImageFont.load_default(20)
    cells = [
        (web, f"web   {m['luminance']['web']:.4f}"),
        (godot, f"godot   {m['luminance']['godot']:.4f}   ratio {m['luminance']['ratio']:.3f}"),
        (difference, "godot - web, x4 (grey = same)"),
        (split, "left web, right godot"),
    ]
    for i, (picture, title) in enumerate(cells):
        x, y = (i % 2) * w, (i // 2) * (h + bar)
        draw.text((x + 10, y + 5), title, fill=(255, 255, 255), font=font)
        out.paste(picture, (x, y + bar))
    out.save(path)


def main():
    parser = argparse.ArgumentParser(description="Compares a browser picture with a Godot picture.")
    parser.add_argument("web")
    parser.add_argument("godot")
    parser.add_argument("--out", help="write a side-by-side sheet")
    parser.add_argument("--json", action="store_true", help="print the numbers as JSON")
    parser.add_argument("--limit", type=float, default=0.10, help="allowed deviation of the luminance ratio (default 0.10)")
    args = parser.parse_args()
    try:
        web, godot = load(args.web), load(args.godot)
    except OSError as error:
        print(f"compare: {error}", file=sys.stderr)
        return 2
    if web.size != godot.size:
        print(f"compare: different sizes, web {web.size}, godot {godot.size}", file=sys.stderr)
        return 2
    m = measure(web, godot)
    if args.json:
        print(json.dumps(m, indent=1))
    else:
        report(m, args.limit)
    if args.out:
        sheet(web, godot, m, args.out)
    return 0 if abs(m["luminance"]["ratio"] - 1) <= args.limit else 1


if __name__ == "__main__":
    sys.exit(main())
