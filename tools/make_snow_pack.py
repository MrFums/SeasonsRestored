#!/usr/bin/env python3
"""Builds packs/snowcover.swpack: the four textures the game's own snow shader draws with, untouched.

  python make_snow_pack.py --spt41 <EscapeFromTarkov_Data of SPT 4.1> packs/snowcover.swpack

Which ones, and how they repeat, is what 4.1's SnowWetRenderer has saved. SPT 5.0's game still has the first and third,
byte for byte the same."""
import argparse, os

import UnityPy

from make_season_pack import KIND_TEXTURE, Entry, write_pack

FILES = {"sharedassets8.assets": ("Snow_03_d", "Snow_03_n"), "sharedassets15.assets": ("Snow_03_g", "Noise_01_02_03")}


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--spt41", required=True)
    ap.add_argument("out")
    a = ap.parse_args()
    entries = []
    for name, wanted in FILES.items():
        for o in UnityPy.load(os.path.join(a.spt41, name)).objects:
            if o.type.name == "Texture2D" and o.peek_name() in wanted:
                t = o.read()
                entries.append(Entry(KIND_TEXTURE, t.m_Name, int(t.m_TextureFormat), t.m_ColorSpace == 0, -1, 1,
                                     t.m_Width, t.m_Height, t.m_MipCount, bytes(t.get_image_data())))
    assert len(entries) == 4, [e.name for e in entries]
    write_pack(a.out, entries)


if __name__ == "__main__":
    main()
