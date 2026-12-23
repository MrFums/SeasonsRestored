using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SeasonsRestored.Client
{
    // The game's own list of what each tree, plant, rock and painted ground material looks like in each season. 1.3.5
    // ships it finished (158 SeasonsMaterial assets in sharedassets771.assets) but never loads it: every material stays
    // as its autumn column. SeasonTable.Data.cs is that list, written out by tools/make_season_table.py, and seven
    // slopes and swamps from 4.1's.
    internal static partial class SeasonTable
    {
        internal sealed class Row
        {
            internal string Material;
            internal KeyValuePair<string, string>[] Autumn;     // property -> picture, as the game's material has them
            internal readonly List<Pictures> Pictures = new List<Pictures>();
            internal readonly List<Colors> Colors = new List<Colors>();
            internal string Hue;                                 // EFFECT_HUE_VARIATION, "1" or "0" per season
        }

        internal sealed class Pictures
        {
            internal string Property;
            internal string[] Names;    // "": no picture at all
        }

        internal sealed class Colors
        {
            internal string Property;
            internal Color[] Values;
        }

        internal const string HueKeyword = "EFFECT_HUE_VARIATION";
        private const int AutumnColumn = 1;

        private static Dictionary<string, List<Row>> _byName;
        private static readonly Dictionary<string, int> Ids = new Dictionary<string, int>();

        internal static int Column(Look look)
        {
            return look switch
            {
                Look.Summer => 0,
                Look.LateAutumn => 2,
                Look.Winter => 3,
                Look.EarlySpring => 4,
                Look.Spring => 5,
                _ => AutumnColumn,
            };
        }

        // The row of a material that still looks as the game made it, or null. By its name and all its pictures: names
        // like Leaves_1 are used by many. names: a texture's name by its pointer, as asking the game each time is slow.
        internal static Row For(Material material, Dictionary<IntPtr, string> names)
        {
            if (_byName == null)
            {
                _byName = new Dictionary<string, List<Row>>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in Rows)
                {
                    if (!_byName.TryGetValue(row.Material, out var list))
                    {
                        _byName[row.Material] = list = new List<Row>();
                    }

                    list.Add(row);
                }
            }

            var name = material.name ?? "";
            while (name.EndsWith(" (Instance)", StringComparison.Ordinal))
            {
                name = name.Substring(0, name.Length - " (Instance)".Length);
            }

            if (!_byName.TryGetValue(name, out var rows))
            {
                return null;
            }

            Row best = null;
            var least = float.MaxValue;
            foreach (var row in rows)
            {
                if (!Array.TrueForAll(row.Autumn, x => string.Equals(TextureName(material, x.Key, names), x.Value, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                // two barks share even their pictures: the one with the nearest colours
                var off = 0f;
                foreach (var c in row.Colors)
                {
                    if (material.HasProperty(Id(c.Property)))
                    {
                        var now = material.GetColor(Id(c.Property));
                        var autumn = c.Values[AutumnColumn];
                        off += Math.Abs(now.r - autumn.r) + Math.Abs(now.g - autumn.g) + Math.Abs(now.b - autumn.b) + Math.Abs(now.a - autumn.a);
                    }
                }

                if (off < least)
                {
                    least = off;
                    best = row;
                }
            }

            return best;
        }

        internal static int Id(string property)
        {
            if (!Ids.TryGetValue(property, out var id))
            {
                Ids[property] = id = Shader.PropertyToID(property);
            }

            return id;
        }

        private static string TextureName(Material material, string property, Dictionary<IntPtr, string> names)
        {
            var id = Id(property);
            var texture = material.HasTexture(id) ? material.GetTexture(id) : null;
            if (texture == null)
            {
                return null;
            }

            if (!names.TryGetValue(texture.Pointer, out var name))
            {
                names[texture.Pointer] = name = texture.name;
            }

            return name;
        }

        // ---- what SeasonTable.Data.cs is written with

        private static Row R(string material, string autumn, params object[] parts)
        {
            var row = new Row
            {
                Material = material,
                Autumn = Array.ConvertAll(autumn.Split(';'), x => new KeyValuePair<string, string>(x.Split('=')[0], x.Split('=')[1])),
            };
            foreach (var part in parts)
            {
                switch (part)
                {
                    case Pictures p: row.Pictures.Add(p); break;
                    case Colors c: row.Colors.Add(c); break;
                    case string h: row.Hue = h; break;
                }
            }

            return row;
        }

        private static Pictures T(string property, string names)
        {
            return new Pictures { Property = property, Names = names.Split('|') };
        }

        private static Colors C(string property, string values)
        {
            return new Colors
            {
                Property = property,
                Values = Array.ConvertAll(values.Split('|'), x =>
                {
                    var v = Array.ConvertAll(x.Split(' '), y => float.Parse(y, CultureInfo.InvariantCulture));
                    return new Color(v[0], v[1], v[2], v[3]);
                }),
            };
        }

        private static string H(string flags)
        {
            return flags;
        }
    }
}
