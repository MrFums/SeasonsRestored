#!/usr/bin/env python3
"""Build SeasonsRestored's season texture packs (winter.swpack, summer.swpack) from game files the user already has.

The packs ship in the mod's release zip. This tool reads the textures from game installs and writes one pack file that the
client plugin loads from BepInEx/plugins/SeasonsRestored/packs/<season>.swpack.

The plugin takes most winter and summer tree, bush and plant textures from the SPT 5.0 game's own files, without any
pack. A pack adds what those files don't have:
  winter: the snowy ground, swamp and earth slopes, snow on top of rocks, frosted dry grass and brush, and distant
          trees with snow
  summer: green distant trees, and ten ground textures only 4.1 has (the summer ground itself is in the game)

  --season S     winter (default) or summer.

Sources (give at least one):
  --rip DIR      Winter only. An AssetRipper export of an EFT build that still has winter terrain (Customs' terrain
                 set). DIR is the export root, its Assets/Texture2DArray folder, or any folder holding
                 MicroSplatConfig_winter_diff_tarray.png and MicroSplatConfig_winter_normSAO_tarray.png.
                 These give winter terrain on all 12 layers.
  --spt41 DIR    An SPT 4.1 install (or its EscapeFromTarkov_Data folder).
                 Winter: its winter tree, bush, hedge and swamp textures, larger mip chains than 5.0's; snow made for
                 what never had a winter picture (earth slopes, tops of rocks, dry grass and brush); with --terrain41
                 also its winter terrain layers (used when no --rip is given).
                 Summer: the ten ground textures 5.0 lacks; with --full every summer tree and plant texture.
  --spt50 DIR    An SPT 5.0 install (or its EscapeFromTarkov_Data). Makes the distant trees: the game's autumn
                 pictures of them, recoloured with its own summer or winter leaves.

Checks (optional):
  --check135 DIR An SPT 5.0 install (or its EscapeFromTarkov_Data). Only read, to check that the pack's terrain
                 arrays have the size, layer count and mip count of 1.3.5's terrain arrays.

Other:
  --list PACK    Print what a pack holds.
  --preview PNG  With --spt50: also save a before/after picture of the distant trees.
  --game-table CS  For the mod's developer: write Client/GameTextures.Table.cs (where the 5.0 game files hold their
                 summer and winter textures) from --spt50. Redo it for every new game version.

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
               kind 2: the texture's name with a season ending (ash01_Atlas_winter); it replaces any material texture
                       with the same name once the season ending is taken off (ash01_Atlas_autumn, ...); in winter also
                       one that never had a season ending (mossy_stone_wall_DA)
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
# 4.1 files holding winter Texture2D: trees, bushes, flowers (15), grass atlases (200), hedges (211).
# swamp ground (38).
TREE_FILES = "sharedassets15.assets,sharedassets200.assets,sharedassets211.assets,sharedassets38.assets"
GRAPHICS_DXT = {96: DXT1, 97: DXT1, 100: DXT5, 101: DXT5}

# Every seasonal texture 5.0's maps use on trees, plants and painted ground, without its season ending. Winter's name is
# always this + _winter. Summer's is this alone, but for the pines (checked against 4.1's materials of the same name).
SEASONAL = (
    "AmericanHollyBark AmericanHollyBark_Normal ash01_Atlas ash01_Atlas_Normal ash_bush01_Atlas ash_bush01_Atlas_Normal "
    "birch01 BIRCH_SHABLON_N camomile01_Atlas camomile01_Atlas_Normal chamaenerion01_Atlas chamaenerion01_Atlas_Normal "
    "Detail_MossWrap_01 fern01_Atlas fern1_Atlas_Normal grass01_Atlas grass03_Atlas grass_last_d grass_new_green "
    "grass_new_green_nrm GrassNormalArray GrassTexArray GreenAshBark GreenAshBark_Normal oduvanchik01_Atlas "
    "oduvanchik01_Atlas_Normal pine01_Atlas pine01_Atlas_Normal plant_wolf01_Atlas plant_wolf01_Atlas_Normal "
    "privet_hedge_2_Billboard_Color privet_hedge_2_Color privet_hedge_2_Normal privet_hedge_Billboard_Color "
    "privet_hedge_Billboard_Normal privet_hedge_Color privet_hedge_Normal Ravine_08_D Ravine_08_G Ravine_08_N "
    "salvia01_Atlas salvia01_Atlas_Normal tree01_Atlas tree01_Atlas_Normal").split()
SUMMER_NAMES = {"pine01_Atlas": "pine_Atlas_new"}
# summer ground textures 5.0 no longer has
ONLY_41 = ("Ravine_01_D Ravine_01_G Ravine_01_N Ravine_02_D Ravine_02_G Ravine_02_N "
           "swamp swamp_nrm3 T_Swamp_A T_Swamp_N2").split()
SUMMER_FILES_41 = ("sharedassets15.assets", "sharedassets25.assets")
# where 5.0 keeps the leaf pictures the distant trees are recoloured from (looked for everywhere if they've moved)
LEAF_FILES_50 = ("sharedassets5.assets", "sharedassets17.assets", "sharedassets19.assets", "sharedassets25.assets",
                 "sharedassets210.assets", "sharedassets221.assets", "sharedassets234.assets", "sharedassets639.assets",
                 "sharedassets771.assets")
IMPOSTOR_FILES_50 = ("sharedassets5.assets", "sharedassets17.assets", "sharedassets19.assets", "sharedassets25.assets",
                     "sharedassets43.assets", "sharedassets138.assets", "sharedassets193.assets",
                     "sharedassets221.assets", "sharedassets234.assets")
# distant tree (start of its name) -> its leaf texture, and the colour 4.1's summer material multiplies it with.
# The game's autumn one is ORANGE where "orange" is set, else grey. Dry grass and dry brush have no seasons.
ORANGE = (1.0, 0.616, 0.0)
LEAVES = (
    ("birch", "birch01", (1, 1, 1), True), ("tree", "tree01_Atlas", (0.801, 0.719, 0.719), True),
    ("filbert_dry", "tree01_Atlas", (1, 1, 1), True), ("filbert", "tree01_Atlas", (0.801, 0.719, 0.719), True),
    ("fibert", "tree01_Atlas", (0.801, 0.719, 0.719), True), ("ash_bush", "ash_bush01_Atlas", (1, 1, 1), True),
    ("ash", "ash01_Atlas", (1, 1, 1), True), ("fern", "fern01_Atlas", (0.516, 0.662, 0.535), True),
    ("plant_wolf", "plant_wolf01_Atlas", (0.919,) * 3, True), ("camomile", "camomile01_Atlas", (0.816,) * 3, True),
    ("privet_hedge_2", "privet_hedge_2_Color", (1, 1, 1), True), ("privet_hedge", "privet_hedge_Color", (1, 1, 1), True),
    ("pine", "pine01_Atlas", (0.845, 1.0, 0.816), False), ("oduvanchik", "oduvanchik01_Atlas", (0.735,) * 3, False),
    ("chamaenerion", "chamaenerion01_Atlas", (1, 1, 1), False), ("grass02", "grass_last_d", (0.813, 0.853, 0.79), False),
)
GREY = (0.902, 0.902, 0.902)
# Dry grass and brush have no season pictures at all: in winter their own, in these frosted colours (sRGB means).
# near texture (4.1), distant one (5.0) -> colour
DRY = (("grass_dry1_Atlas", "grass_dry3_Impostor", (0.60, 0.59, 0.58)),
       ("brush_dry02_Atlas", "brush_dry02_Impostor", (0.50, 0.48, 0.47)))
# Earth slopes: the grass painted on them turns to snow, in the winter ground's own mean colour.
RAVINES = ("Ravine_01", "Ravine_02", "Ravine_08")
SNOW_GRASS = (0.64, 0.66, 0.695)
# What every rock and cliff blends in where it faces up (moss), and the same on the Ravine_02 slope (grass): snow.
# These textures have no season in their name; the plugin looks a winter one up by the whole name.
SNOW_TOPS = {"mossy_stone_wall_DA_winter": "Snow_03_d", "grass_new3_winter": "Snow_03_d",
             "mossy_stone_wall_N_winter": "Snow_03_n"}
# The hills and forest floor outside the terrain are drawn with two of the winter ground's own layers' pictures.
GROUND_COPIES = {"grass_new01_winter": 0, "forest_dryconifer3_winter": 3}
# The pine cards on the horizon: the winter pine's mean colour, less the green tint their material multiplies in.
PINE_CARDS, PINE_CARDS_TINT = "pine05_Atlas_Billboards", (0.845, 1.0, 0.816)
SNOW_FILES_41 = ("sharedassets15.assets", "sharedassets5.assets", "sharedassets8.assets", "sharedassets17.assets")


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


def terrain_from_rip(root):
    import numpy as np
    from PIL import Image
    Image.MAX_IMAGE_PIXELS = None
    entries = []
    for prop, png in TERRAIN_PNGS.items():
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


def trees_from_41(data_root, files):
    import UnityPy
    entries, seen = [], {}
    for fname in files:
        path = os.path.join(data_root, fname)
        if not os.path.isfile(path):
            print(f"  (skipped {fname}: not found)")
            continue
        env = UnityPy.load(path)
        n = 0
        for o in env.objects:
            if o.type.name != "Texture2D":
                continue
            d = o.read()
            name = d.m_Name
            if not name.lower().endswith("_winter"):
                continue
            fmt = int(d.m_TextureFormat)
            if fmt not in (DXT1, DXT5):
                print(f"  (skipped {name}: format {fmt})")
                continue
            data = read_stream(data_root, d)
            if len(data) != raw_size(d.m_Width, d.m_Height, d.m_MipCount, fmt):
                print(f"  (skipped {name}: {len(data)} bytes don't fit {d.m_Width}x{d.m_Height} {d.m_MipCount} mips)")
                continue
            key = name.lower()
            if key in seen:
                if seen[key] != data:
                    print(f"  (kept the first {name}: another copy differs)")
                continue
            seen[key] = data
            entries.append(Entry(KIND_TEXTURE, name, fmt, d.m_ColorSpace == 0, -1, 1,
                                 d.m_Width, d.m_Height, d.m_MipCount, data))
            n += 1
        print(f"4.1 {fname}: {n} winter textures")
    return entries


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


# ---------------------------------------------------------------- winter for what never had one

def recode(data, w, h, mips, fmt, change, encode):
    """Every mip on its own (the game's have their own leaf cover): decode, change its linear colours, encode."""
    import numpy as np
    out, pos = [], 0
    for _ in range(mips):
        n = raw_size(w, h, 1, fmt)
        px = decode(data[pos:pos + n], max(w, 4), max(h, 4), fmt)
        pos += n
        new = np.concatenate([to_srgb(change(to_linear(px[..., :3]))), px[..., 3:]], -1)
        new = np.ascontiguousarray(np.rint(np.clip(new, 0, 1) * 255).astype(np.uint8))
        out.append(encode(new.tobytes(), new.shape[1], new.shape[0]))
        w, h = max(1, w // 2), max(1, h // 2)
    return b"".join(out)


def frost(data, w, h, fmt, wanted):
    """The colour change that keeps a dry plant's shades and gives it this mean colour (sRGB)."""
    import numpy as np
    px = decode(data[:raw_size(w, h, 1, fmt)], w, h, fmt)
    mean = float(luminance(to_linear(px[..., :3]))[px[..., 3] > 0.5].mean())
    return lambda c: np.clip(0.35 + 0.65 * luminance(c) / mean, 0, 1.7)[..., None] * to_linear(wanted)


def snow_on_slope(summer, autumn):
    """An earth slope with the grass painted on it snowed over. The summer picture tells where that grass is."""
    import numpy as np
    from PIL import Image, ImageFilter
    green = (summer[..., 1] > summer[..., 0] * 1.02) & (summer[..., 1] > summer[..., 2] * 1.15)
    size = max(autumn.shape[:2]) / 2048
    soft = Image.fromarray((green * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(9 * size))
    m = np.clip((np.asarray(soft).astype(np.float32) / 255 - 0.35) / 0.3, 0, 1)[..., None]
    lin = to_linear(autumn[..., :3])
    lum = luminance(lin)[..., None]
    mean = (lum * m).sum() / max(m.sum(), 1)
    snow = to_linear(SNOW_GRASS) * np.clip(0.62 + 0.38 * lum / mean, 0, 1.35)
    out = to_srgb(lin * (1 - m) + snow * m)
    return np.concatenate([out, autumn[..., 3:]], -1), float(m.mean())


def snow_from_41(data_root):
    import numpy as np
    import etcpak
    names = {x.lower() for x in SNOW_TOPS.values()} | {x[0].lower() for x in DRY} | {"privet_hedge_normal_winter"}
    names |= {PINE_CARDS.lower(), "pine01_atlas_winter"}
    for r in RAVINES:
        names |= {(r + "_D").lower(), (r + "_D_autumn").lower()}
    found, left = find_textures(data_root, names, SNOW_FILES_41 + ("sharedassets211.assets",))
    if left:
        print(f"  (not found in 4.1: {', '.join(sorted(left))})")

    def raw(name):
        if name.lower() not in found:
            return None
        d = found[name.lower()][1]
        e = texture_entry(data_root, d, name)
        return e

    entries = []
    for r in RAVINES:
        su, au = raw(r + "_D"), raw(r + "_D_autumn")
        if not su or not au or (su.w, su.h) != (au.w, au.h):
            continue
        new, part = snow_on_slope(*(decode(e.data[:raw_size(e.w, e.h, 1, e.fmt)], e.w, e.h, e.fmt) for e in (su, au)))
        entries.append(Entry(KIND_TEXTURE, r + "_D_winter", DXT5, au.linear, -1, 1, au.w, au.h, au.mips,
                             encode_bc3_mips(new * 255, au.mips)))
        print(f"  {r}: snow on {part:.0%} of the picture")
    for near, _, colour in DRY:
        e = raw(near)
        if e:
            data = recode(e.data, e.w, e.h, e.mips, e.fmt, frost(e.data, e.w, e.h, e.fmt, colour), etcpak.compress_bc3)
            entries.append(Entry(KIND_TEXTURE, near + "_winter", DXT5, e.linear, -1, 1, e.w, e.h, e.mips, data))
    e = raw(PINE_CARDS)
    if e and "pine01_atlas_winter" in found:
        wanted = to_srgb(leaf_mean(data_root, found["pine01_atlas_winter"][1])[0] / to_linear(PINE_CARDS_TINT))
        data = recode(e.data, e.w, e.h, e.mips, e.fmt, frost(e.data, e.w, e.h, e.fmt, wanted), etcpak.compress_bc3)
        entries.append(Entry(KIND_TEXTURE, PINE_CARDS + "_winter", DXT5, e.linear, -1, 1, e.w, e.h, e.mips, data))
    for name, source in SNOW_TOPS.items():
        e = raw(source)
        if e:  # half its size is plenty
            skip = raw_size(e.w, e.h, 1, e.fmt)
            entries.append(Entry(KIND_TEXTURE, name, e.fmt, name.endswith("_N_winter"), -1, 1, e.w // 2, e.h // 2,
                                 e.mips - 1, e.data[skip:]))
    e = raw("privet_hedge_Normal_winter")
    if e:  # both hedges' winter pictures have the same layout
        entries.append(Entry(KIND_TEXTURE, "privet_hedge_2_Normal_winter", e.fmt, e.linear, -1, 1, e.w, e.h, e.mips, e.data))
    print(f"4.1: {len(entries)} winter textures made for slopes, rocks, dry plants, far pines and a hedge")
    return entries


# ---------------------------------------------------------------- 1.3.5 check (names and layout only)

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


def summer_from_41(data_root, full):
    names = {n.lower(): n for n in ONLY_41}
    if full:
        names.update({SUMMER_NAMES.get(n, n).lower(): n for n in SEASONAL if not n.endswith("Array")
                      and not n.startswith("Ravine_08")})
    found, left = find_textures(data_root, names, SUMMER_FILES_41)
    entries = []
    for low, (fname, d) in sorted(found.items()):
        e = texture_entry(data_root, d, names[low] + "_summer")
        if e:
            entries.append(e)
    print(f"4.1: {len(entries)} summer textures" + (f"; not found: {', '.join(sorted(left))}" if left else ""))
    return entries


# ---------------------------------------------------------------- distant trees (5.0's impostors, recoloured)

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


def luminance(c):
    return c[..., 0] * 0.2126 + c[..., 1] * 0.7152 + c[..., 2] * 0.0722


def leaf_mean(data_root, d, mask=None):
    """Mean linear colour of a leaf texture's leaves, and the pixels it was taken from (256 px grid)."""
    import numpy as np
    from PIL import Image
    fmt = int(d.m_TextureFormat)
    data = read_stream(data_root, d)
    px = decode(data[:raw_size(d.m_Width, d.m_Height, 1, fmt)], d.m_Width, d.m_Height, fmt)
    step_y, step_x = d.m_Height // 256 or 1, d.m_Width // 256 or 1
    px = px[::step_y, ::step_x]
    if px.shape[:2] != (256, 256):
        idx = lambda n: np.arange(256) * n // 256
        px = px[idx(px.shape[0])][:, idx(px.shape[1])]
    solid = px[..., 3] > 0.5
    use = solid if mask is None or (solid & mask).sum() < 50 else solid & mask
    return to_linear(px[..., :3])[use].mean(0), px, solid


def recolour(px, orange, snow, autumn, wanted):
    """px: linear RGB. orange: the autumn leaves have no blue at all, which tells them from bark; the others are olive.
    autumn, wanted: mean leaf colours."""
    import numpy as np
    if not orange and not snow:
        return px * (wanted / np.maximum(autumn, 1e-3))  # green to green: keeps every shade
    low, high = (0.06, 0.2) if orange else (0.4, 0.6)
    blue = px[..., 2] / np.maximum(px.max(-1), 1e-4)
    t = np.clip((blue - low) / (high - low), 0, 1)
    leaf = (1 - t * t * (3 - 2 * t))[..., None]
    light = (luminance(px) / luminance(autumn))[..., None]
    return px * (1 - leaf) + light * wanted * leaf


def impostors_from_50(data_root, season, preview=None):
    import numpy as np
    import etcpak
    import UnityPy
    from PIL import Image
    names = set()
    for _, tex, _, _ in LEAVES:
        names |= {(tex + "_autumn").lower(), SUMMER_NAMES.get(tex, tex).lower(), (tex + "_winter").lower()}
    found, left = find_textures(data_root, names, LEAF_FILES_50)
    if left:
        fail(f"leaf textures not found in the 5.0 files: {', '.join(sorted(left))}")

    colours = {}
    for start, tex, tint, orange in LEAVES:
        _, summer_px, solid = leaf_mean(data_root, found[SUMMER_NAMES.get(tex, tex).lower()][1])
        green = solid & (summer_px[..., 1] > summer_px[..., 0] * 1.02) & (summer_px[..., 1] > summer_px[..., 2] * 1.02)
        green = green if green.sum() > 50 else None
        autumn = leaf_mean(data_root, found[(tex + "_autumn").lower()][1], green)[0] * to_linear(ORANGE if orange else GREY)
        if season == "winter":
            wanted = leaf_mean(data_root, found[(tex + "_winter").lower()][1], green)[0]
        else:
            wanted = leaf_mean(data_root, found[SUMMER_NAMES.get(tex, tex).lower()][1], green)[0] * to_linear(tint)
        colours[start] = (orange, season == "winter", autumn, wanted)

    entries, seen, shots = [], set(), []
    for fname in IMPOSTOR_FILES_50:
        path = os.path.join(data_root, fname)
        if not os.path.isfile(path):
            continue
        for o in UnityPy.load(path).objects:
            if o.type.name != "Texture2D":
                continue
            name = o.peek_name() or ""
            if not name.endswith(" Albedo") or name in seen:
                continue
            key = next((x[0] for x in LEAVES if name.startswith(x[0])), None)
            dry = next((x[2] for x in DRY if name.startswith(x[1])), None) if season == "winter" else None
            if key is None and dry is None:
                continue
            d = o.read()
            w, h, mips, fmt = d.m_Width, d.m_Height, d.m_MipCount, int(d.m_TextureFormat)
            data = read_stream(data_root, d)
            if fmt != BC7 or len(data) != raw_size(w, h, mips, fmt):
                print(f"  (skipped {name}: format {fmt})")
                continue
            seen.add(name)
            change = frost(data, w, h, fmt, dry) if dry else lambda c, k=key: recolour(c, *colours[k])
            new = recode(data, w, h, mips, fmt, change, etcpak.compress_bc7)
            if preview:
                shots.append((decode(data[:raw_size(w, h, 1, fmt)], w, h, fmt),
                              np.rint(decode(new[:raw_size(w, h, 1, BC7)], w, h, BC7) * 255).astype(np.uint8)))
            entries.append(Entry(KIND_IMPOSTOR, name, BC7, d.m_ColorSpace == 0, -1, 1, w, h, mips, new))
    print(f"5.0: {len(entries)} distant trees recoloured for {season}")
    if preview:
        tiles = []
        for px, new in shots:
            pair = []
            for a in (px, new.astype(np.float32) / 255):
                a = a[::-1]
                flat = a[..., :3] * a[..., 3:] + 0.55 * (1 - a[..., 3:])
                pair.append(np.asarray(Image.fromarray((flat * 255).astype(np.uint8)).resize((150, 150))))
            tiles.append(np.vstack(pair))
        blank = np.zeros_like(tiles[0])
        rows = [np.hstack((tiles[i:i + 10] + [blank] * 10)[:10]) for i in range(0, len(tiles), 10)]
        Image.fromarray(np.vstack(rows)).save(preview)
    return entries


# ---------------------------------------------------------------- the plugin's table of the game's own textures

def fnv1a(data):
    h = 0xcbf29ce484222325
    for b in data:
        h = ((h ^ b) * 0x100000001b3) & 0xffffffffffffffff
    return h


def write_game_table(data_root, path):
    """Where 5.0's files hold each season's textures: numbers and names only, no game content.

    Rows added by hand afterwards, for textures lent to another name: winter's grass_new3, mossy_stone_wall_da,
    mossy_stone_wall_n and privet_hedge_2_normal, early spring's two americanhollybark ones (spring's)."""
    seasons = {"Winter": "_winter", "Spring": "_spring", "EarlySpring": "_spring_early", "LateAutumn": "_autumn_late"}
    wanted = {}
    for n in SEASONAL:
        wanted[SUMMER_NAMES.get(n, n).lower()] = ("Summer", n)
        for season, ending in seasons.items():
            wanted[(n + ending).lower()] = (season, n)
    found, left = find_textures(data_root, wanted, LEAF_FILES_50, ("Texture2D", "Texture2DArray"))
    print("not in the 5.0 files: " + (", ".join(sorted(left)) or "none"))
    rows, sizes = {"Summer": [], **{season: [] for season in seasons}}, {}
    for low, (fname, d) in sorted(found.items()):
        season, base = wanted[low]
        sd = d.m_StreamData
        if sd is None or not sd.size:
            print(f"  (left out {d.m_Name}: not in a .resS file)")
            continue
        res = os.path.basename(sd.path)
        depth = getattr(d, "m_Depth", 1) if type(d).__name__ == "Texture2DArray" else 1
        fmt = int(d.m_TextureFormat) if depth == 1 else {**GRAPHICS_DXT, 104: BC5}[int(d.m_Format)]
        if sd.size != depth * raw_size(d.m_Width, d.m_Height, d.m_MipCount, fmt):
            fail(f"{d.m_Name}: {sd.size} bytes don't fit its size")
        full = os.path.join(data_root, res)
        sizes[res] = os.path.getsize(full)
        with open(full, "rb") as f:
            f.seek(sd.offset)
            check = fnv1a(f.read(min(4096, sd.size)))
        rows[season].append(f'            T("{base.lower()}", "{d.m_Name}", "{res}", {sd.offset}L, {d.m_Width}, {d.m_Height}, '
                            f'{fmt}, {d.m_MipCount}, {depth}, {sd.size}, 0x{check:016x}UL),')
    lines = ["// Written by tools/make_season_pack.py --game-table; redo it for a new game version, don't edit it.",
             "using System.Collections.Generic;", "", "namespace SeasonsRestored.Client", "{",
             "    internal static partial class GameTextures", "    {",
             "        // the files these places were read in, and their sizes: another size is another game version",
             "        private static readonly Dictionary<string, long> Sizes = new Dictionary<string, long>", "        {"]
    lines += [f'            {{ "{k}", {v}L }},' for k, v in sorted(sizes.items())] + ["        };"]
    for season in rows:
        lines += ["", f"        internal static readonly Dictionary<string, WinterPack.Entry> {season} = Table("]
        lines += rows[season]
        lines[-1] = lines[-1][:-1] + ");"
    lines += ["    }", "}", ""]
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines))
    print(f"wrote {path}: " + ", ".join(f"{season} {len(r)}" for season, r in rows.items()))


def main():
    ap = argparse.ArgumentParser(description="Build SeasonsRestored's texture packs from your own game files.")
    ap.add_argument("--season", choices=("winter", "summer"), default="winter", help="the pack to build (winter)")
    ap.add_argument("--out", help="pack file to write (winter.swpack, summer.swpack)")
    ap.add_argument("--rip", help="folder with the rip's MicroSplatConfig_winter_*_tarray.png")
    ap.add_argument("--spt41", help="SPT 4.1 install or its EscapeFromTarkov_Data")
    ap.add_argument("--spt50", help="SPT 5.0 install or its EscapeFromTarkov_Data: distant trees are made from it")
    ap.add_argument("--full", action="store_true",
                    help="summer: also pack the 4.1 textures the plugin can read from the 5.0 game itself")
    ap.add_argument("--preview", metavar="PNG", help="save a before/after picture of the distant trees")
    ap.add_argument("--game-table", metavar="CS", help="developer: write the plugin's table of 5.0's own textures")
    ap.add_argument("--no-trees", action="store_true", help="leave the 4.1 tree textures out")
    ap.add_argument("--tree-files", default=TREE_FILES, help=f"4.1 files to take winter textures from ({TREE_FILES})")
    ap.add_argument("--terrain41", nargs="?", const=TERRAIN41_SLICES, metavar="LAYERS",
                    help=f"take 4.1's winter terrain layers (default {TERRAIN41_SLICES}; 'all' for all 12); "
                         "ignored when --rip is given")
    ap.add_argument("--check135", help="SPT 5.0 install or its EscapeFromTarkov_Data, to check the terrain layout")
    ap.add_argument("--list", metavar="PACK", help="print what a pack holds")
    a = ap.parse_args()

    if a.list:
        list_pack(a.list)
        return
    if a.game_table:
        if not a.spt50:
            ap.error("--game-table needs --spt50")
        write_game_table(data_dir(a.spt50), a.game_table)
        return
    if not a.out or not (a.rip or a.spt41 or a.spt50):
        ap.error("give --out and at least one of --rip / --spt41 / --spt50")
    if a.season == "summer" and (a.rip or a.terrain41):
        ap.error("--rip and --terrain41 are for winter: the summer ground is in the game")

    entries = []
    if a.season == "summer":
        if a.spt41:
            entries += summer_from_41(data_dir(a.spt41), a.full)
    elif a.rip:
        entries += terrain_from_rip(a.rip)
    if a.spt41 and a.season == "winter":
        root41 = data_dir(a.spt41)
        if a.terrain41 and not a.rip:
            slices = list(range(12)) if a.terrain41 == "all" else [int(x) for x in a.terrain41.split(",")]
            entries += terrain_from_41(root41, slices)
        if not a.no_trees:
            entries += trees_from_41(root41, [x.strip() for x in a.tree_files.split(",") if x.strip()])
            entries += snow_from_41(root41)
    if a.season == "winter":
        for name, layer in GROUND_COPIES.items():
            e = next((x for x in entries if x.kind == KIND_TERRAIN and x.name == "_Diffuse" and x.slice == layer), None)
            if e:
                entries.append(Entry(KIND_TEXTURE, name, e.fmt, False, -1, 1, e.w, e.h, e.mips, e.data))
    if a.spt50:
        entries += impostors_from_50(data_dir(a.spt50), a.season, a.preview)
    if not entries:
        fail("nothing to pack")
    if a.check135 and not check_135(data_dir(a.check135), entries):
        fail("the terrain layout doesn't match 1.3.5; pack not written")

    os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
    write_pack(a.out, entries)
    print(f"wrote {a.out}")
    list_pack(a.out)


if __name__ == "__main__":
    main()
