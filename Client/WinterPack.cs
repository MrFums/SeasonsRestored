using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SeasonsRestored.Client
{
    // A season's texture pack (BepInEx/plugins/SeasonsRestored/packs/winter.swpack, summer.swpack). They ship with the
    // mod's release (built with tools/make_season_pack.py); SeasonMaker makes a stand-in for a missing one.
    //
    // Format, version 2, little-endian (version 1 is the same without kind 3):
    //   header : char[4] "SWPK", u32 version, u32 entryCount, u32 reserved (0)
    //   entry  : u8 kind (1 = terrain array layer, 2 = texture by name, 3 = distant tree (impostor) picture)
    //            u8 format (Unity TextureFormat: 10 = DXT1, 12 = DXT5, 25 = BC7)
    //            u8 flags (bit 0: linear; a hint only, the plugin follows the texture it replaces)
    //            u8 reserved
    //            u16 nameLength, UTF-8 name
    //                kind 1: terrain material property (_Diffuse, _NormalSAO)
    //                kind 2: texture name with a season ending (ash01_Atlas_winter); replaces material textures with the
    //                        same name once the season ending is taken off (ash01_Atlas_autumn, ..._Normal_spring)
    //                kind 3: the impostor picture's own name in the game (birch01 Albedo)
    //            i32 slice (kind 1: layer; others: -1), i32 depth (kind 1: layers in the array; others: 1)
    //            u32 width, u32 height, u32 mipCount
    //            u32 dataLength, then the data in Unity's raw layout (mip 0 first)
    //   A terrain property may hold only some layers: the game's own array fills the rest.
    //
    // Reading the pack only reads this index; the pixel data is read entry by entry when it is uploaded.
    internal sealed class WinterPack
    {
        internal const int KindTerrain = 1;
        internal const int KindTexture = 2;
        internal const int KindImpostor = 3;
        private const int Version = 2;

        internal sealed class Entry
        {
            internal int Kind;
            internal int Format;
            internal bool Linear;
            internal string Name;
            internal int Slice;
            internal int Depth;
            internal int Width;
            internal int Height;
            internal int Mips;
            internal string File;   // the pack, or one of the game's own files (GameTextures)
            internal long Offset;
            internal int Length;

            // one layer of a texture array held as one entry
            internal Entry Layer(int slice, int length)
            {
                var e = (Entry)MemberwiseClone();
                e.Slice = slice;
                e.Depth = 1;
                e.Offset = Offset + (long)slice * length;
                e.Length = length;
                return e;
            }
        }

        internal readonly string Path;

        // terrain property -> its layers (index = slice; null = not in the pack, the game's layer stays)
        internal readonly Dictionary<string, Entry[]> Terrain = new Dictionary<string, Entry[]>();

        // base name (lower case, season ending taken off) -> texture
        internal readonly Dictionary<string, Entry> Textures = new Dictionary<string, Entry>();

        // impostor picture's name (lower case) -> texture
        internal readonly Dictionary<string, Entry> Impostors = new Dictionary<string, Entry>();

        internal int MaxLength;

        private WinterPack(string path)
        {
            Path = path;
        }

        internal static WinterPack Read(string path)
        {
            var pack = new WinterPack(path);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = new BinaryReader(stream, Encoding.UTF8);
            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "SWPK")
            {
                throw new InvalidDataException("not a SeasonsRestored pack");
            }

            var version = reader.ReadInt32();
            if (version < 1 || version > Version)
            {
                throw new InvalidDataException($"pack version {version}, this plugin reads up to version {Version}");
            }

            var count = reader.ReadInt32();
            reader.ReadInt32();
            for (var i = 0; i < count; i++)
            {
                var e = new Entry
                {
                    Kind = reader.ReadByte(),
                    Format = reader.ReadByte(),
                };
                e.Linear = (reader.ReadByte() & 1) != 0;
                reader.ReadByte();
                e.Name = Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadUInt16()));
                e.Slice = reader.ReadInt32();
                e.Depth = reader.ReadInt32();
                e.Width = (int)reader.ReadUInt32();
                e.Height = (int)reader.ReadUInt32();
                e.Mips = (int)reader.ReadUInt32();
                e.Length = (int)reader.ReadUInt32();
                e.File = path;
                e.Offset = stream.Position;
                if (e.Offset + e.Length > stream.Length)
                {
                    throw new InvalidDataException($"{e.Name}: data runs past the end of the file");
                }

                stream.Seek(e.Length, SeekOrigin.Current);
                if ((e.Format != 10 && e.Format != 12 && e.Format != 25) || e.Width < 1 || e.Height < 1 || e.Mips < 1
                    || e.Length != RawSize(e.Width, e.Height, e.Mips, e.Format))
                {
                    throw new InvalidDataException($"{e.Name}: bad size or format");
                }

                pack.MaxLength = Math.Max(pack.MaxLength, e.Length);
                if (e.Kind == KindTerrain)
                {
                    if (e.Depth < 1 || e.Depth > 64 || e.Slice < 0 || e.Slice >= e.Depth)
                    {
                        throw new InvalidDataException($"{e.Name}: bad layer {e.Slice}/{e.Depth}");
                    }

                    if (!pack.Terrain.TryGetValue(e.Name, out var layers))
                    {
                        pack.Terrain[e.Name] = layers = new Entry[e.Depth];
                    }

                    var first = Array.Find(layers, x => x != null);
                    if (layers.Length != e.Depth || (first != null && (first.Width != e.Width || first.Height != e.Height
                        || first.Mips != e.Mips || first.Format != e.Format)))
                    {
                        throw new InvalidDataException($"{e.Name}: layers of different shapes");
                    }

                    layers[e.Slice] = e;
                }
                else if (e.Kind == KindTexture)
                {
                    var key = BaseName(e.Name);
                    if (key != null)
                    {
                        pack.Textures[key] = e;
                    }
                }
                else if (e.Kind == KindImpostor)
                {
                    pack.Impostors[e.Name.ToLowerInvariant()] = e;
                }
            }

            return pack;
        }

        // reads one entry's data into buffer (at least entry.Length bytes)
        internal static void ReadData(FileStream stream, Entry e, byte[] buffer)
        {
            stream.Seek(e.Offset, SeekOrigin.Begin);
            var done = 0;
            while (done < e.Length)
            {
                var n = stream.Read(buffer, done, e.Length - done);
                if (n <= 0)
                {
                    throw new EndOfStreamException(e.Name);
                }

                done += n;
            }
        }

        private static readonly string[] Seasons = { "_autumn_late", "_spring_early", "_autumn", "_spring", "_summer", "_winter" };

        // "ash01_Atlas_Normal_Autumn_Late" -> "ash01_atlas_normal"; null when the name has no season ending
        internal static string BaseName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            var lower = name.ToLowerInvariant();
            foreach (var s in Seasons)
            {
                if (lower.EndsWith(s, StringComparison.Ordinal) && lower.Length > s.Length)
                {
                    return lower.Substring(0, lower.Length - s.Length);
                }
            }

            return null;
        }

        internal static bool IsWinter(string name)
        {
            return name != null && name.EndsWith("_winter", StringComparison.OrdinalIgnoreCase);
        }

        internal static int RawSize(int width, int height, int mips, int format)
        {
            var block = format == 10 ? 8 : 16;
            long total = 0;
            for (var i = 0; i < mips; i++)
            {
                total += (long)Math.Max(1, (width + 3) / 4) * Math.Max(1, (height + 3) / 4) * block;
                width = Math.Max(1, width / 2);
                height = Math.Max(1, height / 2);
            }

            return total > int.MaxValue ? -1 : (int)total;
        }
    }
}
