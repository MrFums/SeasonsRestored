using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SeasonsRestored.Client
{
    // Makes the season pictures the game never had (snowy ground and slopes, distant trees in winter and summer colours)
    // from the player's own game files, on the player's own PC: a stand-in for a season pack that is missing. The result is an ordinary
    // pack file (WinterPack) beside the plugin; later starts just read it.
    // Plain code, no Unity: runs on background threads while the game is in its menus.
    internal static partial class SeasonMaker
    {
        // goes up when the recipes change: an older file is then made again
        internal const int Recipe = 2;

        internal sealed record Source(string File, long Offset, int Width, int Height, int Format, int Mips, int Length, ulong Check);
        internal sealed record Leaf(string Start, bool Orange, float[] Autumn, float[] Winter, float[] Summer, float[] Spring, float[] EarlySpring, float[] LateAutumn, float[] Left);
        internal sealed record Slope(string Name, float[] Summer, float[] Autumn, ulong[] Grass);
        internal sealed record Swamp(string Name, float[] Autumn, float[] Summer, float[] Winter);

        private sealed record Made(int Kind, string Name, bool Linear, int Slice, int Depth, int Width, int Height, int Format, int Mips, byte[] Data);

        private static readonly float[] Linear = MakeLinear();
        private static readonly byte[] Srgb = MakeSrgb();

        // how much of each ground layer lies under snow (the 12 layers all maps' ground is mixed from)
        private static readonly float[] Cover = { 0.92f, 0.86f, 0.42f, 0.62f, 0.55f, 0.38f, 0.45f, 0.66f, 0.92f, 0.22f, 0.5f, 0.5f };
        // snow on the ground (sRGB): a little darker than the snow the plugin lays on top, so that one still shows
        private static readonly float[] Snow = { 0.65f, 0.67f, 0.71f };

        // a pack this version of the mod made is there
        internal static bool IsCurrent(string path)
        {
            try
            {
                using var reader = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
                return reader.ReadInt32() == 0x4B505753 && reader.ReadInt32() == 2 && reader.ReadInt32() > 0 && reader.ReadInt32() == Recipe;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // Writes the pack. False when a game file isn't the one this version knows. Throws on anything else.
        internal static bool Make(string data, Look look, string path, CancellationToken stop)
        {
            bool summer = look == Look.Summer, winter = look == Look.Winter;
            foreach (var pair in Sizes)
            {
                var file = new FileInfo(Path.Combine(data, pair.Key));
                if (!file.Exists || file.Length != pair.Value)
                {
                    return false;
                }
            }

            var jobs = new List<Func<Made>>();
            foreach (var pair in Sources)
            {
                if (pair.Key.EndsWith(" Albedo", StringComparison.Ordinal))
                {
                    var tree = Tree(data, pair.Key, look);
                    if (tree != null)
                    {
                        jobs.Add(tree);
                    }
                }
            }

            foreach (var slope in Slopes)
            {
                if (!winter && !summer)
                {
                    break; // as in autumn
                }

                if (!summer || slope.Name != "Ravine_08") // the game still has that one's summer
                {
                    jobs.Add(() => SlopeOf(data, slope, summer));
                }
            }

            if (Soils.TryGetValue(look, out var soils))
            {
                var noise = Noise(1024);
                foreach (var soil in soils)
                {
                    jobs.Add(() => Ground(data, soil, noise, false));
                    jobs.Add(() => Ground(data, soil, noise, true));
                }
            }

            if (winter)
            {
                var noise = Noise(1024);
                for (var i = 0; i < 12; i++)
                {
                    var layer = i;
                    jobs.Add(() => Ground(data, layer, noise, false));
                    jobs.Add(() => Ground(data, layer, noise, true));
                }

                jobs.Add(() => Frost(data, "grass_dry1_Atlas", "grass_dry1_Atlas_winter", 2, 12, DryGrass));
                jobs.Add(() => Frost(data, "brush_dry02_Atlas", "brush_dry02_Atlas_winter", 2, 12, DryBrush));
                jobs.Add(() => Frost(data, "pine05_Atlas_Billboards", "pine05_Atlas_Billboards_winter", 2, 12, PineCards));
                foreach (var swamp in Swamps)
                {
                    jobs.Add(() => Frost(data, swamp.Name + "_autumn", swamp.Name + "_winter", 2, 12, swamp.Winter));
                }
            }

            var made = new Made[jobs.Count];
            Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 4), CancellationToken = stop }, i =>
            {
                var thread = Thread.CurrentThread;
                var before = thread.Priority;
                thread.Priority = ThreadPriority.BelowNormal;
                try
                {
                    made[i] = jobs[i]();
                }
                finally
                {
                    thread.Priority = before;
                }
            });

            var all = new List<Made>(made);
            if (winter)
            {
                // the hills and forest floor outside the terrain use two of the ground's pictures
                foreach (var m in made)
                {
                    if (m.Kind == 1 && m.Name == "_Diffuse" && (m.Slice == 0 || m.Slice == 3))
                    {
                        all.Add(m with { Kind = 2, Name = m.Slice == 0 ? "grass_new01_winter" : "forest_dryconifer3_winter", Linear = false, Slice = -1, Depth = 1 });
                    }
                }
            }

            Write(path, all);
            return true;
        }

        private static void Write(string path, List<Made> all)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temp = path + ".tmp";
            using (var writer = new BinaryWriter(new FileStream(temp, FileMode.Create, FileAccess.Write), Encoding.UTF8))
            {
                writer.Write(Encoding.ASCII.GetBytes("SWPK"));
                writer.Write(2);
                writer.Write(all.Count);
                writer.Write(Recipe); // the header's spare field: 0 in packs made by hand
                foreach (var m in all)
                {
                    writer.Write((byte)m.Kind);
                    writer.Write((byte)m.Format);
                    writer.Write((byte)(m.Linear ? 1 : 0));
                    writer.Write((byte)0);
                    var name = Encoding.UTF8.GetBytes(m.Name);
                    writer.Write((ushort)name.Length);
                    writer.Write(name);
                    writer.Write(m.Slice);
                    writer.Write(m.Depth);
                    writer.Write(m.Width);
                    writer.Write(m.Height);
                    writer.Write(m.Mips);
                    writer.Write(m.Data.Length);
                    writer.Write(m.Data);
                }
            }

            File.Move(temp, path, true);
        }

        // ---- recipes

        private static readonly float[] DryGrass = { Lin(0.60f), Lin(0.59f), Lin(0.58f) };
        private static readonly float[] DryBrush = { Lin(0.50f), Lin(0.48f), Lin(0.47f) };

        private static Func<Made> Tree(string data, string name, Look look)
        {
            var dry = name.StartsWith("grass_dry3_Impostor", StringComparison.Ordinal) ? DryGrass
                : name.StartsWith("brush_dry02_Impostor", StringComparison.Ordinal) ? DryBrush : null;
            if (dry != null)
            {
                return look != Look.Winter ? null : () => Frost(data, name, name, 3, 25, dry);
            }

            var leaf = Array.Find(Leaves, x => name.StartsWith(x.Start, StringComparison.Ordinal));
            if (leaf == null)
            {
                return null;
            }

            var (wanted, left) = look switch
            {
                Look.Winter => (leaf.Winter, 1f),
                Look.Spring => (leaf.Spring, leaf.Left[0]),
                Look.EarlySpring => (leaf.EarlySpring, leaf.Left[1]),
                Look.LateAutumn => (leaf.LateAutumn, leaf.Left[2]),
                _ => (leaf.Summer, 1f),
            };
            var grey = Luminance(leaf.Autumn[0], leaf.Autumn[1], leaf.Autumn[2]);
            float low = leaf.Orange ? 0.06f : 0.4f, high = leaf.Orange ? 0.2f : 0.6f;
            return () => Recode(data, name, name, 3, 25, (ref float r, ref float g, ref float b) =>
            {
                if (!leaf.Orange && look != Look.Winter)
                {
                    // green to green: keeps every shade
                    r *= wanted[0] / leaf.Autumn[0];
                    g *= wanted[1] / leaf.Autumn[1];
                    b *= wanted[2] / leaf.Autumn[2];
                    return;
                }

                // autumn's orange leaves have no blue at all, which tells them from the bark; the others are olive
                var t = Math.Clamp((b / MathF.Max(MathF.Max(r, g), MathF.Max(b, 1e-4f)) - low) / (high - low), 0f, 1f);
                var bark = t * t * (3 - 2 * t);
                var light = Luminance(r, g, b) / grey * (1 - bark);
                r = r * bark + light * wanted[0];
                g = g * bark + light * wanted[1];
                b = b * bark + light * wanted[2];
            }, left < 1 ? (r, g, b) => b < 0.2f * MathF.Max(r, g) : null, left);
        }

        // a dry plant (or swamp) keeps its shades and gets this mean colour
        private static Made Frost(string data, string from, string name, int kind, int format, float[] wanted)
        {
            var s = Sources[from];
            var top = Pixels(Read(data, s, 0, 1), s.Width, s.Height, s.Format);
            double sum = 0, n = 0;
            var solid = from.IndexOf("wamp", StringComparison.Ordinal) >= 0; // its alpha isn't cover
            for (var i = 0; i < top.Length; i += 4)
            {
                if (solid || top[i + 3] > 127)
                {
                    sum += Luminance(Linear[top[i]], Linear[top[i + 1]], Linear[top[i + 2]]);
                    n++;
                }
            }

            var mean = (float)(sum / Math.Max(n, 1));
            return Recode(data, from, name, kind, format, (ref float r, ref float g, ref float b) =>
            {
                var light = Math.Clamp(0.35f + 0.65f * Luminance(r, g, b) / mean, 0f, 1.7f);
                r = light * wanted[0];
                g = light * wanted[1];
                b = light * wanted[2];
            });
        }

        private delegate void Colour(ref float r, ref float g, ref float b);

        // every mip on its own: the game's have their own leaf cover
        // leaf: which pixels are leaves (as they come), left: how many of those stay, in clumps of a pixel or two
        // at every distance
        private static Made Recode(string data, string from, string name, int kind, int format, Colour change, Func<float, float, float, bool> leaf = null, float left = 1)
        {
            var s = Sources[from];
            var raw = Read(data, s, 0, s.Mips);
            var result = new byte[Size(s.Width, s.Height, s.Mips, format)];
            int w = s.Width, h = s.Height, at = 0, to = 0;
            for (var mip = 0; mip < s.Mips; mip++)
            {
                int inSize = Size(w, h, 1, s.Format), outSize = Size(w, h, 1, format);
                var px = Pixels(raw.AsSpan(at, inSize), w, h, s.Format);
                for (var i = 0; i < px.Length; i += 4)
                {
                    float r = Linear[px[i]], g = Linear[px[i + 1]], b = Linear[px[i + 2]];
                    if (leaf != null && px[i + 3] > 0 && leaf(r, g, b))
                    {
                        // clumps of 2 pixels in the sharpest picture, 1 in the others
                        int row = Math.Max(4, w), clump = Math.Max(1, 2 - mip), x = i / 4 % row / clump, y = i / 4 / row / clump;
                        var hash = unchecked((uint)(x * 374761393 + y * 668265263 + mip * 144665));
                        hash = unchecked((hash ^ hash >> 13) * 1274126177u);
                        if ((hash >> 8 & 1023) >= left * 1024)
                        {
                            px[i + 3] = 0;
                        }
                    }

                    change(ref r, ref g, ref b);
                    px[i] = ToSrgb(r);
                    px[i + 1] = ToSrgb(g);
                    px[i + 2] = ToSrgb(b);
                }

                Encode(px, Math.Max(4, w), Math.Max(4, h), format, result.AsSpan(to, outSize));
                at += inSize;
                to += outSize;
                w = Math.Max(1, w / 2);
                h = Math.Max(1, h / 2);
            }

            return new Made(kind, name, false, -1, 1, s.Width, s.Height, format, s.Mips, result);
        }

        // One of the ground's layers with snow on it: snow lies in the hollows and in patches
        private static Made Ground(string data, int layer, float[] noise, bool normals)
        {
            var ground = Sources["MicroSplatConfig_autumn_diff_tarray"];
            var each = ground.Length / 12;
            const int size = 1024;
            var under = Pixels(Read(data, ground, (long)layer * each, 1), size, size, 12);
            var snowSource = Sources[normals ? "Snow_03_n" : "Snow_03_d"];
            var snow = Pixels(Read(data, snowSource, Size(2048, 2048, 1, 12), 1, 1), size, size, 12);

            var (height, line) = Heights(under, noise, layer, Cover[layer], size);
            var px = normals ? Pixels(Read(data, Sources["MicroSplatConfig_autumn_normSAO_tarray"], (long)layer * each, 1), size, size, 12) : under;
            float sr = Snow[0] / 0.848f, sg = Snow[1] / 0.844f, sb = Snow[2] / 0.85f;
            for (var i = 0; i < height.Length; i++)
            {
                var t = Math.Clamp((height[i] - line) / 0.1f + 0.5f, 0f, 1f);
                t = t * t * (3 - 2 * t);
                var k = i * 4;
                if (normals)
                {
                    // red smoothness, green and alpha the slope, blue the shade in the cracks
                    px[k] = Mix(px[k], 70, t);
                    px[k + 1] = Mix(px[k + 1], snow[k + 1], t);
                    px[k + 2] = Mix(px[k + 2], 247, t);
                    px[k + 3] = Mix(px[k + 3], snow[k + 3], t);
                }
                else
                {
                    // what shows between: frozen, so less green and orange, a little lighter; thinner snow at the edges
                    var grey = (px[k] * 54 + px[k + 1] * 183 + px[k + 2] * 19) / 256f;
                    var depth = 0.86f + 0.14f * Math.Clamp((height[i] - line) / 0.3f, 0f, 1f);
                    px[k] = Mix(px[k] * 0.42f + grey * 0.42f + 30, snow[k] * sr * depth, t);
                    px[k + 1] = Mix(px[k + 1] * 0.38f + grey * 0.46f + 30, snow[k + 1] * sg * depth, t);
                    px[k + 2] = Mix(px[k + 2] * 0.42f + grey * 0.42f + 32, snow[k + 2] * sb * depth, t);
                }
            }

            return new Made(1, normals ? "_NormalSAO" : "_Diffuse", true, layer, 12, size, size, 12, 11, Chain(px, size, size, 11));
        }

        // Where a layer has something lying on it: the noise and the ground's own dark (low) parts, cut where the wanted share
        // is covered.
        private static (float[] Height, float Line) Heights(byte[] under, float[] noise, int layer, float share, int size)
        {
            var height = new float[size * size];
            var light = Blurred(under, size);
            double mean = 0;
            foreach (var x in light)
            {
                mean += x;
            }

            mean /= light.Length;
            var histogram = new int[1024];
            for (var i = 0; i < height.Length; i++)
            {
                // each layer has its own piece of the noise, or the patches would line up where two meet
                var n = noise[(i / size + layer * 389 & size - 1) * size + (i + layer * 617 & size - 1)];
                height[i] = Math.Clamp(n * 0.72f + 0.28f * Math.Clamp(0.5f + 1.6f * (float)(mean - light[i]), 0f, 1f), 0f, 0.999f);
                histogram[(int)(height[i] * 1024)]++;
            }

            var cut = 1023;
            for (var left = share * height.Length; cut > 0 && left > 0; cut--)
            {
                left -= histogram[cut];
            }

            return (height, cut / 1024f);
        }

        // One layer of the ground in spring, early spring or late autumn: the game's autumn or summer layer in another
        // colour, with young grass or the last of the snow in patches.
        // Layer: 0 to 11. Summer: made from the summer layer (autumn's has fallen leaves in it). Mean: the colour of the
        // bare ground (0 to 255). Green: how much of it young grass covers, in the colour Grass. Snow: how much snow does,
        // Thick: how white that is.
        internal sealed record Soil(int Layer, bool Summer, float[] Mean, float Green = 0, float[] Grass = null, float Snow = 0, float Thick = 1);

        private static Made Ground(string data, Soil soil, float[] noise, bool normals)
        {
            const int size = 1024;
            var set = soil.Summer ? "summer" : "autumn";
            var each = Sources["MicroSplatConfig_autumn_diff_tarray"].Length / 12;
            var px = Pixels(Read(data, Sources[$"MicroSplatConfig_{set}_diff_tarray"], (long)soil.Layer * each, 1), size, size, 12);
            var share = soil.Snow > 0 ? soil.Snow : soil.Green;
            var (height, line) = share > 0 ? Heights(px, noise, soil.Layer, share, size) : (null, 0f);
            var snow = soil.Snow > 0 ? Pixels(Read(data, Sources[normals ? "Snow_03_n" : "Snow_03_d"], Size(2048, 2048, 1, 12), 1, 1), size, size, 12) : null;
            if (normals)
            {
                px = Pixels(Read(data, Sources[$"MicroSplatConfig_{set}_normSAO_tarray"], (long)soil.Layer * each, 1), size, size, 12);
                for (var i = 0; snow != null && i < height.Length; i++)
                {
                    var t = Edge(height[i], line, 0.12f) * soil.Thick;
                    var k = i * 4;
                    px[k] = Mix(px[k], 70, t);
                    px[k + 1] = Mix(px[k + 1], snow[k + 1], t);
                    px[k + 2] = Mix(px[k + 2], 247, t);
                    px[k + 3] = Mix(px[k + 3], snow[k + 3], t);
                }

                return new Made(1, "_NormalSAO", true, soil.Layer, 12, size, size, 12, 11, Chain(px, size, size, 11));
            }

            // its shades, in the wanted colour: partly by its own colours, so stones stay stones
            double r = 0, g = 0, b = 0;
            for (var k = 0; k < px.Length; k += 4)
            {
                r += px[k];
                g += px[k + 1];
                b += px[k + 2];
            }

            float n = px.Length / 4, mr = (float)r / n, mg = (float)g / n, mb = (float)b / n, grey = (mr * 54 + mg * 183 + mb * 19) / 256f;
            for (var i = 0; i < px.Length / 4; i++)
            {
                var k = i * 4;
                var light = (px[k] * 54 + px[k + 1] * 183 + px[k + 2] * 19) / 256f / grey;
                // summer's grass turned brown loses its own colour, the others keep two thirds of it
                var own = soil.Summer ? 0.15f : 0.67f;
                float cr = soil.Mean[0] * (light + (px[k] / mr - light) * own), cg = soil.Mean[1] * (light + (px[k + 1] / mg - light) * own),
                    cb = soil.Mean[2] * (light + (px[k + 2] / mb - light) * own);
                if (share > 0)
                {
                    var t = Edge(height[i], line, snow != null ? 0.12f : 0.16f) * soil.Thick;
                    if (snow != null)
                    {
                        cr += (snow[k] * 0.77f - cr) * t;
                        cg += (snow[k + 1] * 0.8f - cg) * t;
                        cb += (snow[k + 2] * 0.85f - cb) * t;
                    }
                    else
                    {
                        cr += (soil.Grass[0] * light - cr) * t;
                        cg += (soil.Grass[1] * light - cg) * t;
                        cb += (soil.Grass[2] * light - cb) * t;
                    }
                }

                px[k] = (byte)Math.Clamp(cr + 0.5f, 0f, 255f);
                px[k + 1] = (byte)Math.Clamp(cg + 0.5f, 0f, 255f);
                px[k + 2] = (byte)Math.Clamp(cb + 0.5f, 0f, 255f);
            }

            return new Made(1, "_Diffuse", true, soil.Layer, 12, size, size, 12, 11, Chain(px, size, size, 11));
        }

        private static float Edge(float height, float line, float width)
        {
            var t = Math.Clamp((height - line) / width + 0.5f, 0f, 1f);
            return t * t * (3 - 2 * t);
        }

        // Mean colours as on live's own ground in these seasons; layers not listed are autumn's there too.
        private static readonly Dictionary<Look, Soil[]> Soils = new Dictionary<Look, Soil[]>
        {
            [Look.LateAutumn] = new[]
            {
                new Soil(0, true, new[] { 57f, 46f, 32f }), new Soil(1, false, new[] { 65f, 55f, 46f }),
                new Soil(3, false, new[] { 51f, 42f, 29f }), new Soil(8, false, new[] { 60f, 50f, 37f }),
            },
            [Look.Spring] = new[]
            {
                new Soil(0, true, new[] { 54f, 45f, 31f }, 0.42f, new[] { 38f, 56f, 9f }), new Soil(1, true, new[] { 77f, 63f, 51f }),
                new Soil(2, false, new[] { 92f, 80f, 69f }), new Soil(3, false, new[] { 62f, 53f, 39f }, 0.5f, new[] { 56f, 57f, 22f }),
                new Soil(4, false, new[] { 81f, 78f, 70f }, 0.2f, new[] { 72f, 70f, 28f }), new Soil(5, false, new[] { 84f, 77f, 71f }),
                new Soil(8, false, new[] { 66f, 56f, 42f }, 0.2f, new[] { 56f, 67f, 26f }),
            },
            [Look.EarlySpring] = new[]
            {
                new Soil(0, true, new[] { 57f, 46f, 32f }, Snow: 0.17f), new Soil(1, false, new[] { 64f, 54f, 43f }),
                new Soil(3, false, new[] { 51f, 42f, 29f }, Snow: 0.42f, Thick: 0.5f), new Soil(5, false, new[] { 94f, 90f, 87f }, Snow: 0.3f),
                new Soil(8, false, new[] { 60f, 50f, 37f }, Snow: 0.24f, Thick: 0.4f), new Soil(11, false, new[] { 64f, 52f, 35f }),
            },
        };

        // an earth slope whose painted grass turns to snow, or back to summer green
        private static Made SlopeOf(string data, Slope slope, bool summer)
        {
            var s = Sources[slope.Name + "_D_autumn"];
            var px = Pixels(Read(data, s, 0, 1), s.Width, s.Height, s.Format);
            var grey = Luminance(slope.Autumn[0], slope.Autumn[1], slope.Autumn[2]);
            float[] snow = { Lin(0.64f), Lin(0.66f), Lin(0.695f) };
            var fine = Noise(256);
            for (var y = 0; y < s.Height; y++)
            {
                for (var x = 0; x < s.Width; x++)
                {
                    var m = GrassAt(slope.Grass, (x + 0.5f) / s.Width, (y + 0.5f) / s.Height);
                    if (m <= 0.02f)
                    {
                        continue;
                    }

                    // the outline is coarse: noise breaks it up
                    m = Math.Clamp((m + (fine[(y & 255) * 256 + (x & 255)] - 0.5f) * 0.5f - 0.42f) / 0.16f, 0f, 1f);
                    var i = (y * s.Width + x) * 4;
                    float r = Linear[px[i]], g = Linear[px[i + 1]], b = Linear[px[i + 2]];
                    var light = Luminance(r, g, b) / grey;
                    var snowLight = Math.Clamp(0.62f + 0.38f * light, 0f, 1.35f);
                    r += ((summer ? light * slope.Summer[0] : snowLight * snow[0]) - r) * m;
                    g += ((summer ? light * slope.Summer[1] : snowLight * snow[1]) - g) * m;
                    b += ((summer ? light * slope.Summer[2] : snowLight * snow[2]) - b) * m;
                    px[i] = ToSrgb(r);
                    px[i + 1] = ToSrgb(g);
                    px[i + 2] = ToSrgb(b);
                }
            }

            return new Made(2, slope.Name + (summer ? "_D_summer" : "_D_winter"), false, -1, 1, s.Width, s.Height, 12, s.Mips, Chain(px, s.Width, s.Height, s.Mips));
        }

        private static float GrassAt(ulong[] rows, float u, float v)
        {
            float x = u * 64 - 0.5f, y = v * 32 - 0.5f;
            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
            float fx = x - x0, fy = y - y0;
            float At(int cx, int cy) => rows[Math.Clamp(cy, 0, 31)] >> Math.Clamp(cx, 0, 63) & 1;
            return (At(x0, y0) * (1 - fx) + At(x0 + 1, y0) * fx) * (1 - fy) + (At(x0, y0 + 1) * (1 - fx) + At(x0 + 1, y0 + 1) * fx) * fy;
        }

        // ---- helpers

        private static byte[] Read(string data, Source s, long skip, int mips, int from = 0)
        {
            using var stream = new FileStream(Path.Combine(data, s.File), FileMode.Open, FileAccess.Read, FileShare.Read);
            var start = new byte[Math.Min(4096, s.Length)];
            stream.Seek(s.Offset, SeekOrigin.Begin);
            stream.ReadExactly(start);
            var hash = 0xcbf29ce484222325UL;
            foreach (var x in start)
            {
                hash = unchecked((hash ^ x) * 0x100000001b3UL);
            }

            if (hash != s.Check)
            {
                throw new InvalidDataException($"{s.File} isn't the file this version knows");
            }

            var bytes = new byte[Size(s.Width >> from, s.Height >> from, mips, s.Format)];
            stream.Seek(s.Offset + skip, SeekOrigin.Begin);
            stream.ReadExactly(bytes);
            return bytes;
        }

        private static int Size(int w, int h, int mips, int format)
        {
            var total = 0;
            for (var i = 0; i < mips; i++)
            {
                total += Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * (format == 10 ? 8 : 16);
                w = Math.Max(1, w / 2);
                h = Math.Max(1, h / 2);
            }

            return total;
        }

        // RGBA bytes, whole blocks (so at least 4x4)
        internal static byte[] Pixels(ReadOnlySpan<byte> raw, int w, int h, int format)
        {
            w = Math.Max(4, w);
            h = Math.Max(4, h);
            var px = new byte[w * h * 4];
            Span<byte> block = stackalloc byte[64];
            var step = format == 10 ? 8 : 16;
            var at = 0;
            for (var y = 0; y < h; y += 4)
            {
                for (var x = 0; x < w; x += 4, at += step)
                {
                    if (format == 25)
                    {
                        DecodeBc7(raw.Slice(at, 16), block);
                    }
                    else
                    {
                        DecodeBc3(raw.Slice(at, step), block, format == 12);
                    }

                    for (var i = 0; i < 4; i++)
                    {
                        block.Slice(i * 16, 16).CopyTo(px.AsSpan(((y + i) * w + x) * 4, 16));
                    }
                }
            }

            return px;
        }

        private static void Encode(byte[] px, int w, int h, int format, Span<byte> to)
        {
            Span<byte> block = stackalloc byte[64];
            var at = 0;
            for (var y = 0; y < h; y += 4)
            {
                for (var x = 0; x < w; x += 4, at += 16)
                {
                    for (var i = 0; i < 4; i++)
                    {
                        px.AsSpan(((y + i) * w + x) * 4, 16).CopyTo(block.Slice(i * 16));
                    }

                    if (format == 25)
                    {
                        EncodeBc7(block, to.Slice(at, 16));
                    }
                    else
                    {
                        EncodeBc3(block, to.Slice(at, 16));
                    }
                }
            }
        }

        // DXT5 with its smaller sizes, each the average of the one before
        private static byte[] Chain(byte[] px, int w, int h, int mips)
        {
            var result = new byte[Size(w, h, mips, 12)];
            var to = 0;
            for (var mip = 0; mip < mips; mip++)
            {
                var size = Size(w, h, 1, 12);
                var whole = px;
                if (w < 4 || h < 4)
                {
                    int bw = Math.Max(4, w), bh = Math.Max(4, h);
                    whole = new byte[bw * bh * 4];
                    for (var i = 0; i < bw * bh; i++)
                    {
                        px.AsSpan((i / bw % h * w + i % bw % w) * 4, 4).CopyTo(whole.AsSpan(i * 4));
                    }
                }

                Encode(whole, Math.Max(4, w), Math.Max(4, h), 12, result.AsSpan(to, size));
                to += size;
                if (mip + 1 == mips)
                {
                    break;
                }

                int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2), dx = w > 1 ? 1 : 0, dy = h > 1 ? 1 : 0;
                var next = new byte[nw * nh * 4];
                for (var y = 0; y < nh; y++)
                {
                    for (var x = 0; x < nw; x++)
                    {
                        int a = ((y << dy) * w + (x << dx)) * 4, b = a + dx * 4, c = a + dy * w * 4, d = c + dx * 4, o = (y * nw + x) * 4;
                        for (var i = 0; i < 4; i++)
                        {
                            next[o + i] = (byte)((px[a + i] + px[b + i] + px[c + i] + px[d + i] + 2) >> 2);
                        }
                    }
                }

                px = next;
                w = nw;
                h = nh;
            }

            return result;
        }

        // Cloudy noise that repeats at its edges, about evenly spread over 0..1: white noise blurred by several widths, so
        // no grid shows. size: a power of two.
        private static float[] Noise(int size)
        {
            var all = new float[size * size];
            var random = new Random(7);
            foreach (var (radius, weight) in new[] { (size / 64, 0.62f), (size / 170, 0.55f), (size / 512, 0.42f) })
            {
                var one = new float[all.Length];
                for (var i = 0; i < one.Length; i++)
                {
                    one[i] = (float)random.NextDouble() - 0.5f;
                }

                for (var pass = 0; pass < 3; pass++)
                {
                    one = Blur(one, size, Math.Max(1, radius));
                }

                double sum = 0;
                foreach (var x in one)
                {
                    sum += x * x;
                }

                var scale = weight / (float)Math.Sqrt(sum / one.Length);
                for (var i = 0; i < all.Length; i++)
                {
                    all[i] += one[i] * scale;
                }
            }

            for (var i = 0; i < all.Length; i++)
            {
                all[i] = Math.Clamp(0.5f + 0.24f * all[i], 0f, 1f);
            }

            return all;
        }

        // brightness (0..1), a little blurred
        private static float[] Blurred(byte[] px, int size)
        {
            var light = new float[size * size];
            for (var i = 0; i < light.Length; i++)
            {
                light[i] = (px[i * 4] * 54 + px[i * 4 + 1] * 183 + px[i * 4 + 2] * 19) / 65280f;
            }

            return Blur(light, size, 3);
        }

        // the average over a square of 2 radius + 1 pixels, wrapping at the edges
        private static float[] Blur(float[] from, int size, int radius)
        {
            for (var pass = 0; pass < 2; pass++)
            {
                var to = new float[from.Length];
                int along = pass == 0 ? 1 : size, across = pass == 0 ? size : 1;
                for (var line = 0; line < size; line++)
                {
                    var sum = 0f;
                    for (var k = -radius; k <= radius; k++)
                    {
                        sum += from[line * across + (k & size - 1) * along];
                    }

                    for (var i = 0; i < size; i++)
                    {
                        to[line * across + i * along] = sum / (2 * radius + 1);
                        sum += from[line * across + (i + radius + 1 & size - 1) * along] - from[line * across + (i - radius & size - 1) * along];
                    }
                }

                from = to;
            }

            return from;
        }

        private static byte Mix(float a, float b, float t) => (byte)Math.Clamp(a + (b - a) * t + 0.5f, 0f, 255f);
        private static float Luminance(float r, float g, float b) => r * 0.2126f + g * 0.7152f + b * 0.0722f;
        private static float Lin(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
        private static byte ToSrgb(float c) => Srgb[(int)(Math.Clamp(c, 0f, 1f) * 16383 + 0.5f)];

        private static float[] MakeLinear()
        {
            var t = new float[256];
            for (var i = 0; i < 256; i++)
            {
                t[i] = Lin(i / 255f);
            }

            return t;
        }

        private static byte[] MakeSrgb()
        {
            var t = new byte[16384];
            for (var i = 0; i < t.Length; i++)
            {
                var c = i / 16383f;
                t[i] = (byte)((c <= 0.0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1 / 2.4f) - 0.055f) * 255 + 0.5f);
            }

            return t;
        }
    }
}
