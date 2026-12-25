#!/usr/bin/env python3
"""Compares pictures in linear light: browser version (tools/shipweb.mjs) and dev/ship.tscn.

    python3 godot/game/dev/compare_hdr.py <web folder> <godot folder> <out folder> [view ...]

Only pixels that Godot has drawn count, so sky and planet of the browser version do not matter. Both get the exposure of
the browser version. The sheet shows web, Godot and the difference (grey = same).
"""
import json
import pathlib
import sys

import numpy as np
from PIL import Image

LUMA = np.array([0.2126, 0.7152, 0.0722])


def load(path, bottom_first):
    a = np.fromfile(path, dtype=np.float16).reshape(720, 1280, 4).astype(np.float64)[..., :3]
    return a[::-1] if bottom_first else a


def show(a, k):
    x = np.clip(a * k, 0, None)
    x = x * (1 + x / 9) / (1 + x)
    return (np.clip(x, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8)


def main():
    web, godot, out = map(pathlib.Path, sys.argv[1:4])
    out.mkdir(parents=True, exist_ok=True)
    names = sys.argv[4:] or sorted(p.stem for p in godot.glob("*.rgba16f"))
    for name in names:
        a, b = load(web / f"{name}.rgba16f", True), load(godot / f"{name}.rgba16f", False)
        state = json.loads((web / f"{name}.json").read_text())
        k = state["exposure"]["value"] * state["pipeline"]["exposureBias"] * state["pipeline"]["sceneGain"]
        la, lb = a @ LUMA, b @ LUMA
        mask = lb > 1e-9
        if name.startswith("cockpit"):
            # Behind the windows only the browser version shows something: judge the desk
            mask[:440] = False
        ratio = lb[mask].mean() / max(la[mask].mean(), 1e-12)
        both = np.median(np.clip(lb[mask], 1e-9, None) / np.clip(la[mask], 1e-9, None))
        lit = la * k
        dark, bright = mask & (lit < 0.05), mask & (lit > 0.3)
        part = lambda m: lb[m].mean() / max(la[m].mean(), 1e-12) if m.sum() > 500 else float("nan")
        shift = [b[..., c][mask].mean() / max(a[..., c][mask].mean(), 1e-12) / ratio for c in range(3)]
        print(f"{name:14s} mean {ratio:.3f}  median {both:.3f}  dark {part(dark):.3f}  bright {part(bright):.3f}  colour {shift[0]:.3f} {shift[1]:.3f} {shift[2]:.3f}  drawn {mask.mean() * 100:.0f} %")
        pa, pb = show(np.where(mask[..., None], a, a * 0.25), k), show(b, k)
        d = np.clip(128 + (pb.astype(int) - pa.astype(int)) * 2, 0, 255) * mask[..., None]
        Image.fromarray(np.vstack([pa, pb, d.astype(np.uint8)])).save(out / f"{name}.png")


main()
