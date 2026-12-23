#!/usr/bin/env python3
"""Distant trees for the season packs, from SPT 4.1's own pictures of each tree in each season.

SPT 5.0 only has autumn pictures of its distant trees (impostors). 4.1 has one per season of the same models, seen from the
same kind of grid of directions: 5 x 5 views there, 4 x 4 in 5.0. Each 5.0 view gets the 4.1 view nearest to it, moved and
scaled so that the two autumn outlines cover each other, so bare winter branches and colours are the game's own.

Where 4.1's picture for a season is just its autumn one, 5.0's own stays. But 4.1 has one picture of two hedges for the whole
year, a green one, and 5.0 made theirs again in autumn orange: those get 4.1's outside of autumn, as they had there.

  far_trees.py --spt41 DIR --spt50 DIR PACK...     rewrites each <season>.swpack in place
"""
import argparse
import os
import re
import sys
from concurrent.futures import ProcessPoolExecutor

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import make_season_pack as M

VIEWS_41, VIEWS_50 = 5, 4
EDGE = 1000
FOLDER = "StreamingAssets/Windows/assets/gpuinstancer/prototypedata/treeprefabs/impostors"


def key(name):
    return re.sub(r"( albedo)$", "", name.lower())


def picture_41(folder, tree, ending):
    import numpy as np
    import UnityPy
    for t in (tree, tree.replace("_impostor", "")):
        path = os.path.join(folder, t + "_albedoalpha" + ending)
        if os.path.isfile(path):
            for o in UnityPy.load(path).objects:
                if o.type.name == "Texture2D":
                    return np.asarray(o.read().image.convert("RGBA")).astype(np.float32) / 255
    return None


def outline(alpha):
    import numpy as np
    ys, xs = np.where(alpha > 0.5)
    return (xs.min(), ys.min(), xs.max() + 1, ys.max() + 1) if len(xs) > 8 else None


def same_hue(a, b):
    """The leaves of two pictures: the same colour, brighter or darker."""
    a, b = (p[p[..., 3] > 0.5][:, :3].mean(0) for p in (a, b))
    return abs(a / a.sum() - b / b.sum()).max() < 0.1


def spread(rgb, solid):
    """Colours carried out over the empty part, so that edges and small mips don't darken."""
    import numpy as np
    rgb, solid = rgb * solid[..., None], solid.astype(np.float32)
    for step in (1, 1, 2, 2, 4, 4, 8, 16, 32, 64):
        s, n = np.zeros_like(rgb), np.zeros_like(solid)
        for dy, dx in ((0, step), (0, -step), (step, 0), (-step, 0), (step, step), (-step, -step), (step, -step), (-step, step)):
            n += np.roll(solid, (dy, dx), (0, 1))
            s += np.roll(rgb, (dy, dx), (0, 1)) * np.roll(solid, (dy, dx), (0, 1))[..., None]
        new = (solid < 0.5) & (n > 0)
        rgb[new] = s[new] / n[new][..., None]
        solid[new] = 1
    return rgb


def fit(own, autumn, season):
    """own: 5.0's autumn picture; autumn, season: 4.1's. All top row first, sRGB. The new picture, linear + alpha."""
    import numpy as np
    from PIL import Image
    h, w = own.shape[:2]
    out = np.zeros((h, w, 4), np.float32)
    H, W = autumn.shape[:2]
    lin = np.concatenate([M.to_linear(season[..., :3]) * season[..., 3:], season[..., 3:]], -1)
    planes = [Image.fromarray(lin[..., i]) for i in range(4)]
    for r in range(VIEWS_50):
        for c in range(VIEWS_50):
            y0, y1, x0, x1 = r * h // VIEWS_50, (r + 1) * h // VIEWS_50, c * w // VIEWS_50, (c + 1) * w // VIEWS_50
            R, C = (round(v * (VIEWS_41 - 1) / (VIEWS_50 - 1)) for v in (r, c))
            Y0, Y1, X0, X1 = R * H / VIEWS_41, (R + 1) * H / VIEWS_41, C * W / VIEWS_41, (C + 1) * W / VIEWS_41
            a = outline(own[y0:y1, x0:x1, 3])
            b = outline(autumn[round(Y0):round(Y1), round(X0):round(X1), 3])
            if a is None or b is None:
                continue
            sx, sy = (b[2] - b[0]) / (a[2] - a[0]), (b[3] - b[1]) / (a[3] - a[1])
            left, top = round(X0) + b[0] - a[0] * sx, round(Y0) + b[1] - a[1] * sy
            box = (left, top, left + (x1 - x0) * sx, top + (y1 - y0) * sy)
            # this view's own cell with an empty border, so nothing of the views next to it gets in
            cell = (round(X0), round(Y0), round(X1), round(Y1))
            pad = [Image.new("F", (cell[2] - cell[0] + 2 * EDGE, cell[3] - cell[1] + 2 * EDGE)) for _ in planes]
            for p, q in zip(pad, planes):
                p.paste(q.crop(cell), (EDGE, EDGE))
            box = (box[0] - cell[0], box[1] - cell[1], box[2] - cell[0], box[3] - cell[1])
            out[y0:y1, x0:x1] = np.stack([np.asarray(p.resize((x1 - x0, y1 - y0), Image.BOX if sx > 1 else Image.BILINEAR,
                                                             tuple(v + EDGE for v in box))) for p in pad], -1)
    out[..., :3] /= np.maximum(out[..., 3:], 1e-4)
    return out


def cover(alpha, wanted):
    """alpha scaled so that this share of it passes the shader's half-way test."""
    import numpy as np
    if wanted <= 0:
        return alpha
    level = float(np.quantile(alpha, 1 - min(wanted, 0.999)))
    return np.clip(alpha * (0.5 / level), 0, 1) if level > 0.02 else np.clip(alpha * 4, 0, 1)


def encode(px, w, h, covers):
    import etcpak
    import numpy as np
    rgb, a = px[..., :3], px[..., 3]
    rgb = spread(rgb.copy(), a > 0.35)
    out = []
    for wanted in covers:
        new = np.concatenate([M.to_srgb(rgb), cover(a, wanted)[..., None]], -1)[::-1]
        new = np.pad(new, ((0, max(0, 4 - h)), (0, max(0, 4 - w)), (0, 0)), mode="edge")
        new = np.ascontiguousarray(np.rint(np.clip(new, 0, 1) * 255).astype(np.uint8))
        out.append(etcpak.compress_bc7(new.tobytes(), new.shape[1], new.shape[0]))
        half = lambda v: v.reshape(max(1, h // 2), min(2, h), max(1, w // 2), min(2, w), *v.shape[2:])
        m = np.maximum(a, 0.02)
        rgb = half(rgb * m[..., None]).sum((1, 3)) / half(m).sum((1, 3))[..., None]
        a = half(a).mean((1, 3))
        w, h = max(1, w // 2), max(1, h // 2)
    return b"".join(out)


def trees_50(job):
    """5.0's autumn pictures in one file, as they are in it."""
    import UnityPy
    data_root, fname = job
    out = []
    for o in UnityPy.load(os.path.join(data_root, fname)).objects:
        if o.type.name == "Texture2D" and (o.peek_name() or "").endswith(" Albedo"):
            d = o.read()
            data = M.read_stream(data_root, d)
            if int(d.m_TextureFormat) == M.BC7 and len(data) == M.raw_size(d.m_Width, d.m_Height, d.m_MipCount, M.BC7):
                out.append((o.peek_name(), d.m_ColorSpace == 0, d.m_Width, d.m_Height, d.m_MipCount, data))
    return out


def one(job):
    import numpy as np
    (name, linear, w, h, mips, data), folder, seasons = job
    done, tree = [], key(name)
    own = M.decode(data[:w * h], w, h, M.BC7)[::-1]
    autumn, summer = picture_41(folder, tree, "_autumn"), picture_41(folder, tree, "")
    if autumn is None or summer is None:
        print(f"  (no 4.1 picture of {tree})")
        return done
    # 5.0's own cover on every mip; each season has as much more or less of it as in 4.1
    covers, pos, mw, mh = [], 0, w, h
    for _ in range(mips):
        n = M.raw_size(mw, mh, 1, M.BC7)
        covers.append(float((M.decode(data[pos:pos + n], max(mw, 4), max(mh, 4), M.BC7)[:mh, :mw, 3] > 0.5).mean()))
        pos, mw, mh = pos + n, max(1, mw // 2), max(1, mh // 2)
    base = float((autumn[..., 3] > 0.5).mean())
    for season in seasons:
        px = summer if season == "summer" else picture_41(folder, tree, M.ENDINGS[season])
        if px is None or px.shape == autumn.shape and np.abs(px - autumn).mean() < 0.002 and (season == "autumn_late" or same_hue(own, autumn)):
            continue
        part = float((px[..., 3] > 0.5).mean()) / max(base, 1e-4)
        done.append((season, name, linear, w, h, mips, encode(fit(own, autumn, px), w, h, [c * part for c in covers])))
    return done


def main():
    ap = argparse.ArgumentParser(description="Put 4.1's own distant trees in the season packs.")
    ap.add_argument("--spt41", required=True)
    ap.add_argument("--spt50", required=True)
    ap.add_argument("packs", nargs="+")
    a = ap.parse_args()
    root41, root50 = M.data_dir(a.spt41), M.data_dir(a.spt50)
    packs = {os.path.basename(p).split(".")[0]: p for p in a.packs}
    new = {s: {} for s in packs}
    with ProcessPoolExecutor(min(8, os.cpu_count() or 1)) as pool:
        files = [(root50, f) for f in M.IMPOSTOR_FILES_50 if os.path.isfile(os.path.join(root50, f))]
        trees = {t[0]: t for part in pool.map(trees_50, files) for t in part}
        jobs = [(t, os.path.join(root41, FOLDER), list(packs)) for t in trees.values()]
        for part in pool.map(one, jobs):
            for season, name, linear, w, h, mips, data in part:
                new[season].setdefault(name, M.Entry(M.KIND_IMPOSTOR, name, M.BC7, linear, -1, 1, w, h, mips, data))
    for season, path in packs.items():
        entries = M.read_pack(path, True)
        kept = [e for e in entries if e.kind != M.KIND_IMPOSTOR]
        M.write_pack(path, kept + list(new[season].values()))
        own = sorted(set(trees) - set(new[season]))
        print(f"{season}: {len(new[season])} distant trees from 4.1; 5.0's own stay: {', '.join(own) or 'none'}")


if __name__ == "__main__":
    main()
