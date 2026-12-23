#!/usr/bin/env python3
"""Write Client/SeasonTable.Data.cs: which picture, colour and hue shift each of the game's materials has in each season.

SPT 5.0 (EFT 1.3.5) ships the finished table for its new seasons, a SeasonsMaterial asset per material, and never loads
it. This reads it from the player's own install: 158 materials, all six seasons, every picture still in the game's files.
Seven earth slopes and swamps have no row in it; theirs are SPT 4.1's (FROM_41, its own SeasonsMaterial assets).

  make_season_table.py --spt50 DIR [--out CS]      redo it for every new game version.

Numbers and names only, no game content.
"""
import argparse
import os
import struct
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import make_season_pack as M

SEASONS = ("summer", "autumn", "autumn_late", "winter", "spring_early", "spring")
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Client", "SeasonTable.Data.cs")
TABLE_FILE = "sharedassets771.assets"
# also told apart by these, where a row doesn't list them: two barks share a name and have no seasonal picture
IDENTITY = ("_MainTex", "_BumpMap", "_DetailTex")


def seasons(base, summer=None, winter=None, autumn=None):
    """A picture's name in the six seasons. 4.1's slopes have none for winter: it leaves summer's, under the snow."""
    return [summer or base, autumn or base + "_autumn", base + "_autumn_late", winter or summer or base,
            base + "_spring_early", base + "_spring"]


def slope(n, properties, tops):
    tex = {p: seasons(f"Ravine_{n}_{x}") for p, x in zip(properties, "DGN")}
    colours = {}
    if tops:
        top, normal, colour = tops
        grey = (0.459, 0.459, 0.459, 1)
        tex["_TopAlbedoASmoothness"] = seasons("grass_new_green", top, autumn=top)
        tex["_TopNormalMap"] = seasons("grass_new_green_nrm", normal)
        colours["_TopColor"] = [colour, grey, grey, colour, grey, grey]
    return tex, colours


def painted(kind, summers, spring, winter_colour, autumn):
    """Ground painted with up to three pictures: (picture, normal map) of each, and its colours."""
    tex, colours = {}, {}
    for i, ((base, normal), (s, sn), c) in enumerate(zip(kind, summers, autumn)):
        if base:
            tex[f"_MainTex{i}"] = seasons(base, s, base + "_winter")
            tex[f"_BumpMap{i}"] = seasons(normal, sn, normal + "_winter")
        summer_colour, autumn_colour = c
        late = autumn_colour
        colours[f"_Color{i}"] = [summer_colour, autumn_colour, late, winter_colour, spring or late, spring or late]
    return tex, colours


def grey(v):
    return (v, v, v, 1)


GRASS = ("grass_new_green", "grass_new_green_nrm")
FLOOR = ("forest_dryconifer3", "forest_dryconifer_nrm")
SWAMP = (("swamp", "swamp_nrm3"), ("T_Swamp_A", "T_Swamp_N2"), GRASS)
SWAMP_COLOURS = [((0.537, 0.526, 0.466, 1),) * 2, ((0.696, 0.706, 0.659, 1),) * 2, ((0.676, 0.676, 0.676, 1),) * 2]
TRIPLANAR = ("_BaseAlbedoASmoothness", "_SpecMap", "_BaseNormalMap")


def swamp():
    # 4.1's autumn leaves the grass between the pools as it is in summer; only winter has a colour
    tex, colours = painted(SWAMP, SWAMP, None, (1, 1, 1, 0), SWAMP_COLOURS)
    tex["_MainTex2"][1] = "grass_new_green"
    return tex, colours


# material -> pictures and colours, as in 4.1's SeasonsMaterial assets (summer: its material as saved)
FROM_41 = {
    "Ravine_01": slope("01", ("_MainTex", "_SpecMap", "_BumpMap"), None),
    "Ravine_02": slope("02", TRIPLANAR, ("grass_new3", "grass_new01_nrm_psd", grey(1))),
    "Ravine_08": slope("08", TRIPLANAR, ("grass_new_green", "grass_new_green2_nrm", grey(0.557))),
    "forest_ 1": painted((GRASS, GRASS, (None, None)), (FLOOR, GRASS, (None, None)), None, grey(1),
                         [(grey(1), grey(0.737)), (grey(0.735), grey(0.737)), (grey(1), grey(0.737))]),
    "graund_bunker": painted((GRASS, GRASS, (None, None)), (FLOOR, GRASS, (None, None)), grey(0.7), grey(1),
                             [(grey(0.544), grey(0.545)), (grey(0.897), grey(0.545)), (grey(1), grey(0.545))]),
    "swamp_vertexpaint": swamp(),
    "swamp_vertexpaint_Cutout": swamp(),
}


class Files:
    """The game's asset files, opened once."""

    def __init__(self, root):
        self.root, self.open = root, {}

    def file(self, name):
        import UnityPy
        if name not in self.open:
            self.open[name] = next(iter(UnityPy.load(os.path.join(self.root, name)).files.values()))
        return self.open[name]

    def at(self, file, fid, pid):
        """(file name, object) a reference points to, or None"""
        if not pid:
            return None
        name = os.path.basename(file.externals[fid - 1].path) if fid else file.name
        return name, self.file(name).objects[pid]


class Reader:
    def __init__(self, data, pos):
        self.data, self.pos = data, pos

    def take(self, form):
        v = struct.unpack_from("<" + form, self.data, self.pos)
        self.pos += struct.calcsize("<" + form)
        return v

    def int(self):
        return self.take("i")[0]

    def text(self):
        n = self.int()
        v = self.data[self.pos:self.pos + n].decode()
        self.pos = (self.pos + n + 3) & ~3
        return v


def read_rows(files):
    """The game's own table: name -> material asset, pictures, colours and hue flags per season."""
    table, scripts = files.file(TABLE_FILE), files.file("globalgamemanagers.assets")
    rows, textures = {}, {}
    for o in table.objects.values():
        if o.type.name != "MonoBehaviour":
            continue
        data = o.get_raw_data()
        script = files.at(table, *struct.unpack_from("<iq", data, 16))
        if script is None or script[1].read().m_ClassName != "SeasonsMaterial":
            continue
        r = Reader(data, 28)
        name = r.text()
        material = files.at(table, *r.take("iq"))
        tex, colours, hue = {}, {}, None
        for _ in range(r.int()):
            prop, cells = r.text(), []
            for _ in SEASONS:
                t = files.at(table, *r.take("iq"))
                cells.append(t[1].peek_name() if t else None)
                if t:
                    textures[cells[-1]] = t
            tex[prop] = cells
        for _ in range(r.int()):
            prop = r.text()
            colours[prop] = [r.take("4f") for _ in SEASONS]
        if r.int() or r.int():
            M.fail(f"{name}: floats or vectors, which no row had before")
        for _ in range(r.int()):
            keyword, flags = r.text(), [r.int() for _ in SEASONS]
            if keyword != "EFFECT_HUE_VARIATION":
                M.fail(f"{name}: keyword {keyword}, which no row had before")
            hue = flags
        if r.pos != len(data):
            M.fail(f"{name}: {len(data) - r.pos} bytes left over")
        rows[name] = (material, tex, colours, hue)
    return rows, textures


def saved_textures(files, where):
    """The pictures a material is saved with, of the properties its shader has."""
    fname, o = where
    m = o.read_typetree()
    saved = m["m_SavedProperties"]
    out = {}
    for prop, t in saved["m_TexEnvs"]:
        ref = files.at(files.file(fname), t["m_Texture"]["m_FileID"], t["m_Texture"]["m_PathID"])
        if ref:
            out[prop] = ref[1].peek_name()
    shader = files.at(files.file(fname), m["m_Shader"]["m_FileID"], m["m_Shader"]["m_PathID"])
    props = {p["m_Name"] for p in shader[1].read_typetree()["m_ParsedForm"]["m_PropInfo"]["m_Props"]}
    return m["m_Name"], out, {k: tuple(v.values()) for k, v in saved["m_Colors"]}, props


def location(root, name, o, sizes):
    d = o.read()
    sd, depth = d.m_StreamData, getattr(d, "m_Depth", 1) if o.type.name == "Texture2DArray" else 1
    if not sd.size:
        M.fail(f"{name} isn't in a .resS file")
    fmt = int(d.m_TextureFormat) if o.type.name == "Texture2D" else {**M.GRAPHICS_DXT, 104: M.BC5}[int(d.m_Format)]
    if sd.size != depth * M.raw_size(d.m_Width, d.m_Height, d.m_MipCount, fmt):
        M.fail(f"{name}: {sd.size} bytes don't fit its size")
    res = os.path.basename(sd.path)
    path = os.path.join(root, res)
    sizes[res] = os.path.getsize(path)
    with open(path, "rb") as f:
        f.seek(sd.offset)
        check = M.fnv1a(f.read(min(4096, sd.size)))
    return (f'            T("{name}", "{res}", {sd.offset}L, {d.m_Width}, {d.m_Height}, {fmt}, {d.m_MipCount}, {depth}, '
            f'{sd.size}, 0x{check:016x}UL),')


def colour(c):
    return " ".join(f"{v:.3f}".rstrip("0").rstrip(".") for v in c)


def main():
    ap = argparse.ArgumentParser(description="Write the plugin's season table from the game's own.")
    ap.add_argument("--spt50", required=True, help="SPT 5.0 install or its EscapeFromTarkov_Data")
    ap.add_argument("--out", default=OUT)
    a = ap.parse_args()
    root = M.data_dir(a.spt50)
    files = Files(root)
    rows, textures = read_rows(files)
    lines, wanted, still = [], set(), 0

    def add(title, identity, tex, colours, hue):
        if not identity:
            M.fail(f"{title}: nothing to tell it by")
        parts = [f'            R("{title}", "' + ";".join(f"{p}={n}" for p, n in sorted(identity.items())) + '"']
        for p, cells in tex.items():
            wanted.update(c for c in cells if c)
            parts.append(f'T("{p}", "' + "|".join(c or "" for c in cells) + '")')
        for p, cells in colours.items():
            parts.append(f'C("{p}", "' + "|".join(colour(c) for c in cells) + '")')
        if hue:
            parts.append('H("' + "".join(str(v) for v in hue) + '")')
        lines.append(",\n                ".join(parts) + "),")

    def identity(title, tex, saved, props):
        """What the game's autumn material holds, which must be the row's own autumn."""
        for p, cells in tex.items():
            if p in props and (saved.get(p) or "").lower() != (cells[1] or "").lower():
                M.fail(f"{title}: {p} is {saved.get(p)} in the game, {cells[1]} in its row")
        return {p: n for p, n in saved.items() if p in props and (p in tex or p in IDENTITY)}

    for name, (material, tex, colours, hue) in sorted(rows.items(), key=lambda x: x[0].lower()):
        title, saved, _, props = saved_textures(files, material)
        gone = [p for p in tex if p not in props]
        if gone:
            print(f"  ({title}: its shader has no {', '.join(gone)})")
        if not tex and not colours and not hue:
            still += 1      # listed, but the same all year: only the snow layer covers it
            continue
        add(title, identity(name, tex, saved, props), {p: c for p, c in tex.items() if p in props}, colours, hue)
    own = len(lines)
    left = set(FROM_41)
    for fname in sorted(f for f in os.listdir(root) if f.startswith("sharedassets") and f.endswith(".assets")):
        if not left:
            break
        for o in list(files.file(fname).objects.values()):
            if o.type.name == "Material" and o.peek_name() in left:
                title, saved, _, props = saved_textures(files, (fname, o))
                tex, colours = FROM_41[title]
                add(title, identity(title, tex, saved, props), tex, colours, None)
                left.discard(title)
    if left:
        M.fail(f"not in the game any more: {', '.join(left)}")

    missing = {n.lower() for n in wanted} - {n.lower() for n in textures}
    names = {n.lower() for n in wanted}
    found, not_50 = M.find_textures(root, missing, ())
    at = {n.lower(): (n, o) for n, (_, o) in textures.items() if n.lower() in names}
    sizes = {}
    places = [location(root, n, o, sizes) for n, o in (at[k] for k in sorted(at))]
    for low in sorted(found):
        o = found[low][1].object_reader
        places.append(location(root, o.peek_name(), o, sizes))
    wrong = not_50 - {n.lower() for tex, _ in FROM_41.values() for c in tex.values() for n in c}
    if wrong:
        M.fail(f"not in the game's files: {', '.join(sorted(wrong))}")

    text = ["// Written by tools/make_season_table.py; redo it for a new game version, don't edit it.",
            "using System.Collections.Generic;", "", "namespace SeasonsRestored.Client", "{",
            "    internal static partial class GameTextures", "    {",
            "        // the files these places were read in, and their sizes: another size is another game version",
            "        private static readonly Dictionary<string, long> Sizes = new Dictionary<string, long>", "        {"]
    text += [f'            {{ "{k}", {v}L }},' for k, v in sorted(sizes.items())]
    text += ["        };", "", "        internal static readonly Dictionary<string, WinterPack.Entry> All = Table("]
    text += places
    text[-1] = text[-1][:-1] + ");"
    text += ["    }", "", "    internal static partial class SeasonTable", "    {",
             "        // the game's own rows; the last seven are 4.1's. Seasons: " + ", ".join(SEASONS),
             "        internal static readonly Row[] Rows =", "        {"] + lines + ["        };", "    }", "}", ""]
    with open(a.out, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(text))
    print(f"wrote {os.path.basename(a.out)}: {own} rows of the game's (and {still} that never change), {len(lines) - own} of 4.1's, {len(places)} pictures in the game's files")
    print("from the packs: " + ", ".join(sorted(not_50)))


if __name__ == "__main__":
    main()
