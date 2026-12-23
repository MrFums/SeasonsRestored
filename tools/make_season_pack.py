#!/usr/bin/env python3
"""Build SeasonsRestored's season texture packs from game files the user already has.

The packs ship in the mod's release zip. This tool reads the textures from game installs and writes one pack file that the
client plugin loads from BepInEx/plugins/SeasonsRestored/packs/<season>.swpack.

SPT 5.0's own files hold every season's trees, plants, rocks and most painted ground, and the plugin reads those there
(tools/make_season_table.py). A pack is what is only in older builds, all of it the game's own pictures, unchanged:
  the ground of the terrain maps (summer's is in 5.0), and three earth slopes and the swamps.
The distant trees go in afterwards, with tools/far_trees.py.

  --season S     winter (default), summer, spring, spring_early or autumn_late.

Sources (give at least one):
  --rip DIR      An AssetRipper export of an EFT build that still has the season's terrain (Customs' terrain set). DIR is
                 the export root, its Assets/Texture2DArray folder, or any folder holding
                 MicroSplatConfig_<season>_diff_tarray.png and MicroSplatConfig_<season>_normSAO_tarray.png.
  --spt41 DIR    An SPT 4.1 install (or its EscapeFromTarkov_Data folder): slopes and swamps; with --terrain41 also its
                 winter terrain layers (used when no --rip is given).
  --keep PACK    An earlier pack to take the ground and the distant trees from.

Checks (optional):
  --check135 DIR An SPT 5.0 install (or its EscapeFromTarkov_Data). Only read, to check that the pack's terrain
                 arrays have the size, layer count and mip count of 1.3.5's terrain arrays.

Other:
  --list PACK    Print what a pack holds.
Needs: Python 3.10+, UnityPy, Pillow, numpy, etcpak (rip and distant trees), texture2ddecoder (comes with UnityPy).

Pack format (version 2, little-endian), documented in the mod's Client/WinterPack.cs too. A pack without distant trees
is written as version 1, which is the same.
  header : char[4] "SWPK", u32 version, u32 entryCount, u32 reserved (0)
  entry  : u8 kind (1 = terrain array slice, 2 = texture by name, 3 = distant tree (impostor) picture)
           u8 format (Unity TextureFormat: 10 = DXT1, 12 = DXT5, 25 = BC7)
           u8 flags (bit 0: linear, not sRGB; a hint, the plugin follows the texture it replaces)
           u8 reserved (0)
           u16 nameLength, UTF-8 name
               kind 1: the terrain material property (_Diffuse or _NormalSAO)
               kind 2: the texture's own name in the game (swamp_winter), as in Client/SeasonTable.Data.cs
               kind 3: the impostor picture's own name in the game (birch01 Albedo)
           i32 slice (kind 1: layer 0-11; others: -1)
           i32 depth (kind 1: layers in the array; others: 1)
           u32 width, u32 height, u32 mipCount
           u32 dataLength, then the data: Unity's raw layout (mip 0 first, 4x4 blocks, bottom row first)
  A terrain property may hold fewer slices than its depth: the plugin keeps the game's own layer for the missing ones.
"""

import argparse
import os
import struct
import sys

MAGIC = b"SWPK"
VERSION = 2
KIND_TERRAIN = 1
KIND_TEXTURE = 2
KIND_IMPOSTOR = 3
DXT1 = 10
DXT5 = 12
BC7 = 25
BC5 = 27
FORMAT_NAMES = {DXT1: "DXT1", DXT5: "DXT5", BC7: "BC7", BC5: "BC5"}
FLAG_LINEAR = 1

TERRAIN_PNGS = {
    "_Diffuse": "MicroSplatConfig_winter_diff_tarray.png",
    "_NormalSAO": "MicroSplatConfig_winter_normSAO_tarray.png",
}
TERRAIN41 = {
    "_Diffuse": "MicroSplatConfig_winter_diff_tarray",
    "_NormalSAO": "MicroSplatConfig_winter_normSAO_tarray",
}
# 4.1's winter only changed these layers (grass, forest ground, sand/soil grass); the rest were autumn's.
TERRAIN41_SLICES = "0,3,11"
GRAPHICS_DXT = {96: DXT1, 97: DXT1, 100: DXT5, 101: DXT5}

ENDINGS = {"summer": "", "winter": "_winter", "spring": "_spring", "spring_early": "_spring_early", "autumn_late": "_autumn_late"}
# Slope and swamp pictures 5.0 no longer has, in the seasons it doesn't. 4.1's winter has none for the slopes: it leaves
# summer's under the snow.
SLOPES = ("Ravine_01_D", "Ravine_01_G", "Ravine_01_N", "Ravine_02_D", "Ravine_02_G", "Ravine_02_N")
SLOPES_50 = ("Ravine_08_D", "Ravine_08_G", "Ravine_08_N")     # summer's are in 5.0
SWAMPS = ("swamp", "swamp_nrm3", "T_Swamp_A", "T_Swamp_N2")
SLOPE_TOP = "grass_new01_nrm_psd"                             # summer's grass on Ravine_02
FILES_41 = ("sharedassets15.assets", "sharedassets25.assets", "sharedassets38.assets")
IMPOSTOR_FILES_50 = ("sharedassets5.assets", "sharedassets17.assets", "sharedassets19.assets", "sharedassets25.assets",
                     "sharedassets43.assets", "sharedassets138.assets", "sharedassets193.assets",
                     "sharedassets221.assets", "sharedassets234.assets")


def fail(msg):
    print("error: " + msg, file=sys.stderr)
    sys.exit(1)


def data_dir(path):
    """EscapeFromTarkov_Data inside an install, or the folder itself."""
    inner = os.path.join(path, "EscapeFromTarkov_Data")
    if os.path.isdir(inner):
        return inner
    if os.path.isfile(os.path.join(path, "globalgamemanagers")):
        return path
    fail(f"no EscapeFromTarkov_Data in {path}")


def block_bytes(fmt):
    return 8 if fmt == DXT1 else 16


def raw_size(w, h, mips, fmt):
    total = 0
    for _ in range(mips):
        total += max(1, (w + 3) // 4) * max(1, (h + 3) // 4) * block_bytes(fmt)
        w, h = max(1, w // 2), max(1, h // 2)
    return total


# ---------------------------------------------------------------- pack writing / reading

class Entry:
    def __init__(self, kind, name, fmt, linear, slice_, depth, w, h, mips, data):
        self.kind, self.name, self.fmt, self.linear = kind, name, fmt, linear
        self.slice, self.depth, self.w, self.h, self.mips, self.data = slice_, depth, w, h, mips, data

    def check(self):
        want = raw_size(self.w, self.h, self.mips, self.fmt)
        if len(self.data) != want:
            fail(f"{self.name} slice {self.slice}: {len(self.data)} bytes, expected {want}")


def write_pack(path, entries):
    tmp = path + ".tmp"
    with open(tmp, "wb") as f:
        version = VERSION if any(e.kind == KIND_IMPOSTOR for e in entries) else 1
        f.write(MAGIC + struct.pack("<III", version, len(entries), 0))
        for e in entries:
            e.check()
            name = e.name.encode("utf-8")
            f.write(struct.pack("<BBBBH", e.kind, e.fmt, FLAG_LINEAR if e.linear else 0, 0, len(name)))
            f.write(name)
            f.write(struct.pack("<iiIIII", e.slice, e.depth, e.w, e.h, e.mips, len(e.data)))
            f.write(e.data)
    os.replace(tmp, path)


def read_pack(path, with_data=False):
    entries = []
    with open(path, "rb") as f:
        magic, version, count, _ = struct.unpack("<4sIII", f.read(16))
        if magic != MAGIC or not 1 <= version <= VERSION:
            fail(f"{path} is not a SeasonsRestored pack this tool knows")
        for _ in range(count):
            kind, fmt, flags, _, nlen = struct.unpack("<BBBBH", f.read(6))
            name = f.read(nlen).decode("utf-8")
            slice_, depth, w, h, mips, dlen = struct.unpack("<iiIIII", f.read(24))
            if with_data:
                data = f.read(dlen)
            else:
                f.seek(dlen, 1)
                data = b""
            entries.append(Entry(kind, name, fmt, bool(flags & FLAG_LINEAR), slice_, depth, w, h, mips, data))
    return entries


def list_pack(path):
    entries = read_pack(path)
    size = os.path.getsize(path)
    terrain = {}
    for e in entries:
        if e.kind == KIND_TERRAIN:
            terrain.setdefault(e.name, []).append(e)
    for prop, es in terrain.items():
        e = es[0]
        print(f"terrain {prop}: {e.w}x{e.h}, {len(es)}/{e.depth} layers {sorted(x.slice for x in es)}, "
              f"{FORMAT_NAMES[e.fmt]}, {e.mips} mips")
    for e in entries:
        if e.kind == KIND_TEXTURE:
            print(f"texture {e.name}: {e.w}x{e.h} {FORMAT_NAMES[e.fmt]} {e.mips} mips "
                  f"{'linear' if e.linear else 'sRGB'}")
    for e in entries:
        if e.kind == KIND_IMPOSTOR:
            print(f"distant tree {e.name}: {e.w}x{e.h} {FORMAT_NAMES[e.fmt]} {e.mips} mips")
    print(f"{len(entries)} entries, {size / 1e6:.1f} MB")


# ---------------------------------------------------------------- terrain from the rip (PNG -> BC3 with mips)

def find_rip_png(root, name):
    for sub in ("", "Texture2DArray", os.path.join("Assets", "Texture2DArray"),
                os.path.join("ExportedProject", "Assets", "Texture2DArray")):
        p = os.path.join(root, sub, name)
        if os.path.isfile(p):
            return p
    fail(f"{name} not found in {root} (give the folder that holds it)")


def downsample(img):
    """Box filter to half size (float32, HxWx4)."""
    h, w = img.shape[:2]
    if h == 1 and w == 1:
        return img
    h2, w2 = max(1, h // 2), max(1, w // 2)
    if h == 1:
        return img.reshape(1, w2, 2, 4).mean(axis=2)
    if w == 1:
        return img.reshape(h2, 2, 1, 4).mean(axis=1)
    return img.reshape(h2, 2, w2, 2, 4).mean(axis=(1, 3))


def bc3_from_decoded(px):
    """Re-encode an image that is itself a decoded BC3 texture (the rip's PNGs are), nearly losslessly.

    Each 4x4 block of a decoded BC3 image holds at most 4 colours on a line and 8 alpha levels. The two colours
    furthest apart are (almost always) the block's own endpoints, so taking them back and picking the nearest
    palette entry per pixel gives the original block. A general encoder (etcpak) loses 1-8 levels per channel here.
    px: HxWx4 uint8 RGBA, H and W multiples of 4.
    """
    import numpy as np
    h, w = px.shape[:2]
    blk = px.reshape(h // 4, 4, w // 4, 4, 4).transpose(0, 2, 1, 3, 4).reshape(-1, 16, 4)
    step = 8192  # blocks per batch: keeps the pairwise distances to ~25 MB
    return b"".join(_bc3_blocks(blk[i:i + step].astype(np.int32)) for i in range(0, blk.shape[0], step))


def _bc3_blocks(blk):
    import numpy as np
    n = blk.shape[0]
    rgb, alpha = blk[:, :, :3], blk[:, :, 3]
    rows = np.arange(n)

    # colour: the farthest pair of pixels are the endpoints
    d = ((rgb[:, :, None, :] - rgb[:, None, :, :]) ** 2).sum(-1).reshape(n, 256)
    far = d.argmax(1)
    e0, e1 = rgb[rows, far // 16], rgb[rows, far % 16]

    def to565(c):
        r, g, b = (c[:, 0] * 31 + 127) // 255, (c[:, 1] * 63 + 127) // 255, (c[:, 2] * 31 + 127) // 255
        return (r << 11) | (g << 5) | b, np.stack([(r << 3) | (r >> 2), (g << 2) | (g >> 4), (b << 3) | (b >> 2)], 1)

    c0, p0 = to565(e0)
    c1, p1 = to565(e1)
    # BC3's colour block always uses the 4-colour palette; keep c0 > c1 so BC1-style decoders agree
    swap = c0 < c1
    c0, c1 = np.where(swap, c1, c0), np.where(swap, c0, c1)
    p0, p1 = np.where(swap[:, None], p1, p0), np.where(swap[:, None], p0, p1)
    pal = np.stack([p0, p1, (2 * p0 + p1) // 3, (p0 + 2 * p1) // 3], 1)  # n x 4 x 3
    ci = ((rgb[:, :, None, :] - pal[:, None, :, :]) ** 2).sum(-1).argmin(2)  # n x 16
    ci = np.where((c0 == c1)[:, None], 0, ci)
    cbits = (ci.astype(np.uint64) << (2 * np.arange(16, dtype=np.uint64))).sum(1)

    # alpha: max and min are the endpoints (8-level mode, a0 > a1)
    a0, a1 = alpha.max(1), alpha.min(1)
    w0 = np.array([7, 0, 6, 5, 4, 3, 2, 1])
    apal = (w0[None, :] * a0[:, None] + (7 - w0)[None, :] * a1[:, None]) // 7  # n x 8, index order of BC3
    ai = np.abs(alpha[:, :, None] - apal[:, None, :]).argmin(2)
    ai = np.where((a0 == a1)[:, None], 0, ai)
    abits = (ai.astype(np.uint64) << (3 * np.arange(16, dtype=np.uint64))).sum(1)

    out = np.zeros((n, 16), np.uint8)
    out[:, 0], out[:, 1] = a0, a1
    for i in range(6):
        out[:, 2 + i] = (abits >> np.uint64(8 * i)) & np.uint64(0xFF)
    out[:, 8], out[:, 9] = c0 & 0xFF, c0 >> 8
    out[:, 10], out[:, 11] = c1 & 0xFF, c1 >> 8
    for i in range(4):
        out[:, 12 + i] = (cbits >> np.uint64(8 * i)) & np.uint64(0xFF)
    return out.tobytes()


def encode_bc3_mips(img, mips, exact_top=False):
    """BC3 with a full mip chain. exact_top: mip 0 is a decoded BC3 image, re-encode it with bc3_from_decoded."""
    import numpy as np
    import etcpak
    out = []
    cur = img.astype(np.float32)
    for level in range(mips):
        px = np.clip(np.rint(cur), 0, 255).astype(np.uint8)
        h, w = px.shape[:2]
        if h < 4 or w < 4:  # BC blocks are 4x4: repeat the tiny mip to fill one block
            px = np.tile(px, ((4 + h - 1) // h, (4 + w - 1) // w, 1))[:max(4, h), :max(4, w)]
        px = np.ascontiguousarray(px)
        if level == 0 and exact_top:
            out.append(bc3_from_decoded(px))
        else:
            out.append(etcpak.compress_bc3(px.tobytes(), px.shape[1], px.shape[0]))
        if level + 1 < mips:
            cur = downsample(cur)
    return b"".join(out)


def terrain_from_rip(root, season):
    import numpy as np
    from PIL import Image
    Image.MAX_IMAGE_PIXELS = None
    entries = []
    for prop, png in TERRAIN_PNGS.items():
        png = png.replace("winter", season)
        path = find_rip_png(root, png)
        im = Image.open(path)
        if im.mode != "RGBA":
            im = im.convert("RGBA")
        a = np.asarray(im)
        h, w = a.shape[:2]
        if h % w:
            fail(f"{png}: {w}x{h} is not a column of square layers")
        depth = h // w
        mips = w.bit_length()  # full chain: 1024 -> 11
        print(f"rip {png}: {depth} layers of {w}x{w}, encoding BC3 with {mips} mips ...", flush=True)
        for s in range(depth):
            # AssetRipper writes layer 0 at the top, each layer top row first; Unity stores bottom row first
            layer = a[s * w:(s + 1) * w][::-1]
            data = encode_bc3_mips(layer, mips, exact_top=True)
            entries.append(Entry(KIND_TERRAIN, prop, DXT5, True, s, depth, w, w, mips, data))
    return entries


# ---------------------------------------------------------------- 4.1 install (raw DXT kept as is)

def read_stream(data_root, obj):
    sd = obj.m_StreamData
    if sd is not None and sd.size:
        with open(os.path.join(data_root, os.path.basename(sd.path)), "rb") as f:
            f.seek(sd.offset)
            return f.read(sd.size)
    return bytes(obj.image_data) if hasattr(obj, "image_data") else b""


def terrain_from_41(data_root, slices):
    import UnityPy
    env = UnityPy.load(os.path.join(data_root, "sharedassets17.assets"))
    found = {}
    for o in env.objects:
        if o.type.name == "Texture2DArray":
            d = o.read()
            for prop, name in TERRAIN41.items():
                if d.m_Name == name:
                    found[prop] = d
    entries = []
    for prop, name in TERRAIN41.items():
        d = found.get(prop)
        if d is None:
            fail(f"{name} not in the 4.1 sharedassets17.assets")
        fmt = GRAPHICS_DXT.get(int(d.m_Format))
        if fmt is None:
            fail(f"{name}: graphics format {d.m_Format} not DXT")
        data = read_stream(data_root, d)
        per = len(data) // d.m_Depth
        if per != raw_size(d.m_Width, d.m_Height, d.m_MipCount, fmt):
            fail(f"{name}: layer size {per} doesn't fit")
        for s in slices:
            if not 0 <= s < d.m_Depth:
                fail(f"layer {s} out of range")
            entries.append(Entry(KIND_TERRAIN, prop, fmt, True, s, d.m_Depth, d.m_Width, d.m_Height, d.m_MipCount,
                                 data[s * per:(s + 1) * per]))
        print(f"4.1 {name}: layers {slices}")
    return entries


# ---------------------------------------------------------------- check

def check_135(data_root, entries):
    import UnityPy
    env = UnityPy.load(os.path.join(data_root, "sharedassets17.assets"))
    want = {"_Diffuse": "MicroSplatConfig_autumn_diff_tarray", "_NormalSAO": "MicroSplatConfig_autumn_normSAO_tarray"}
    have = {}
    for o in env.objects:
        if o.type.name == "Texture2DArray":
            d = o.read()
            for prop, name in want.items():
                if d.m_Name == name:
                    have[prop] = d
    ok = True
    for prop, name in want.items():
        es = [e for e in entries if e.kind == KIND_TERRAIN and e.name == prop]
        if not es:
            continue
        d = have.get(prop)
        if d is None:
            print(f"check: {name} not found in 1.3.5")
            ok = False
            continue
        e = es[0]
        same = (e.w, e.h, e.depth, e.mips, e.fmt) == (d.m_Width, d.m_Height, d.m_Depth, d.m_MipCount,
                                                      GRAPHICS_DXT.get(int(d.m_Format)))
        print(f"check {prop}: pack {e.w}x{e.h}x{e.depth} {e.mips} mips, 1.3.5 {name} "
              f"{d.m_Width}x{d.m_Height}x{d.m_Depth} {d.m_MipCount} mips: {'OK' if same else 'DIFFERENT'}")
        ok &= same
    return ok


# ---------------------------------------------------------------- summer textures, 4.1 (raw DXT kept as is)

def texture_entry(data_root, d, name):
    """The pack entry for a DXT Texture2D, or None (said) if it isn't one."""
    fmt = int(d.m_TextureFormat)
    data = read_stream(data_root, d)
    if fmt not in (DXT1, DXT5) or len(data) != raw_size(d.m_Width, d.m_Height, d.m_MipCount, fmt):
        print(f"  (skipped {d.m_Name}: format {fmt}, {len(data)} bytes)")
        return None
    return Entry(KIND_TEXTURE, name, fmt, d.m_ColorSpace == 0, -1, 1, d.m_Width, d.m_Height, d.m_MipCount, data)


def find_textures(data_root, names, files, types=("Texture2D",)):
    """names (lower case) -> (file, object data) from files; the rest of the game is searched for what's left."""
    import UnityPy
    found, left = {}, set(names)
    every = sorted(f for f in os.listdir(data_root) if f.startswith("sharedassets") and f.endswith(".assets"))
    for fname in [f for f in files if f in every] + [f for f in every if f not in files]:
        if not left:
            break
        for o in UnityPy.load(os.path.join(data_root, fname)).objects:
            if o.type.name in types:
                name = (o.peek_name() or "").lower()
                if name in left:
                    found[name] = (fname, o.read())
                    left.discard(name)
    return found, left


def ground_from_41(data_root, season):
    """4.1's own slopes and swamps for this season, as they are."""
    bare = season in ("summer", "winter")
    names = [n + ("" if bare else ENDINGS[season]) for n in SLOPES] + [n + ENDINGS[season] for n in SWAMPS]
    names += [SLOPE_TOP] if bare else [n + ENDINGS[season] for n in SLOPES_50]
    found, left = find_textures(data_root, {n.lower() for n in names}, FILES_41)
    if left:
        fail(f"not in 4.1: {', '.join(sorted(left))}")
    entries = [texture_entry(data_root, d, d.m_Name) for _, (_, d) in sorted(found.items())]
    print(f"4.1: {len(entries)} slope and swamp pictures")
    return entries


# ---------------------------------------------------------------- colours, for the other tools

def to_linear(c):
    import numpy as np
    c = np.asarray(c, np.float32)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def to_srgb(c):
    import numpy as np
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)


def decode(data, w, h, fmt):
    import numpy as np
    import texture2ddecoder as td
    f = {DXT1: td.decode_bc1, DXT5: td.decode_bc3, BC7: td.decode_bc7}[fmt]
    a = np.frombuffer(f(data, w, h), np.uint8).reshape(h, w, 4)
    return a[:, :, [2, 1, 0, 3]].astype(np.float32) / 255


def fnv1a(data):
    h = 0xcbf29ce484222325
    for b in data:
        h = ((h ^ b) * 0x100000001b3) & 0xffffffffffffffff
    return h


def main():
    ap = argparse.ArgumentParser(description="Build SeasonsRestored's texture packs from your own game files.")
    ap.add_argument("--season", choices=tuple(ENDINGS), default="winter", help="the pack to build (winter)")
    ap.add_argument("--out", help="pack file to write (winter.swpack, summer.swpack, ...)")
    ap.add_argument("--rip", help="folder with the rip's MicroSplatConfig_<season>_*_tarray.png")
    ap.add_argument("--spt41", help="SPT 4.1 install or its EscapeFromTarkov_Data")
    ap.add_argument("--keep", metavar="PACK", help="an earlier pack: its ground and distant trees go in as they are")
    ap.add_argument("--terrain41", nargs="?", const=TERRAIN41_SLICES, metavar="LAYERS",
                    help=f"take 4.1's winter terrain layers (default {TERRAIN41_SLICES}; 'all' for all 12)")
    ap.add_argument("--check135", help="SPT 5.0 install or its EscapeFromTarkov_Data, to check the terrain layout")
    ap.add_argument("--list", metavar="PACK", help="print what a pack holds")
    a = ap.parse_args()

    if a.list:
        list_pack(a.list)
        return
    if not a.out or not (a.rip or a.spt41 or a.keep):
        ap.error("give --out and at least one of --rip / --spt41 / --keep")
    if a.season == "summer" and a.rip or a.season != "winter" and a.terrain41:
        ap.error("the summer ground is in the game, and --terrain41 is for winter")

    entries = []
    if a.keep:
        entries += [e for e in read_pack(a.keep, True) if e.kind != KIND_TEXTURE and not (a.rip and e.kind == KIND_TERRAIN)]
    if a.rip:
        entries += terrain_from_rip(a.rip, a.season)
    if a.spt41:
        root41 = data_dir(a.spt41)
        if a.terrain41 and not a.rip and not a.keep:
            slices = list(range(12)) if a.terrain41 == "all" else [int(x) for x in a.terrain41.split(",")]
            entries += terrain_from_41(root41, slices)
        entries += ground_from_41(root41, a.season)
    if a.check135 and not check_135(data_dir(a.check135), entries):
        fail("the terrain layout doesn't match 1.3.5; pack not written")

    os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
    write_pack(a.out, entries)
    print(f"wrote {a.out}")
    list_pack(a.out)


if __name__ == "__main__":
    main()
