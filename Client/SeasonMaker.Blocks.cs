using System;

namespace SeasonsRestored.Client
{
    // The GPU's 4x4 texture blocks (DXT1, DXT5, BC7) to pixels and back. Pixels are RGBA bytes. Plain code: no Unity, any thread.
    internal static partial class SeasonMaker
    {
        private static readonly int[] W2 = { 0, 21, 43, 64 };
        private static readonly int[] W3 = { 0, 9, 18, 27, 37, 46, 55, 64 };
        private static readonly int[] W4 = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };

        // ---- reading

        private static void DecodeBc3(ReadOnlySpan<byte> b, Span<byte> px, bool alpha)
        {
            if (alpha)
            {
                Span<int> a = stackalloc int[8];
                a[0] = b[0];
                a[1] = b[1];
                for (var i = 2; i < 8; i++)
                {
                    a[i] = a[0] > a[1] ? ((8 - i) * a[0] + (i - 1) * a[1]) / 7 : i < 6 ? ((6 - i) * a[0] + (i - 1) * a[1]) / 5 : i == 6 ? 0 : 255;
                }

                ulong bits = 0;
                for (var i = 0; i < 6; i++)
                {
                    bits |= (ulong)b[2 + i] << (8 * i);
                }

                for (var i = 0; i < 16; i++, bits >>= 3)
                {
                    px[i * 4 + 3] = (byte)a[(int)(bits & 7)];
                }

                b = b.Slice(8);
            }

            int c0 = b[0] | b[1] << 8, c1 = b[2] | b[3] << 8;
            Span<int> pal = stackalloc int[12];
            From565(c0, pal);
            From565(c1, pal.Slice(3));
            for (var c = 0; c < 3; c++)
            {
                var four = alpha || c0 > c1;
                pal[6 + c] = four ? (2 * pal[c] + pal[3 + c]) / 3 : (pal[c] + pal[3 + c]) / 2;
                pal[9 + c] = four ? (pal[c] + 2 * pal[3 + c]) / 3 : 0;
            }

            for (var i = 0; i < 16; i++)
            {
                var k = (b[4 + (i >> 2)] >> (2 * (i & 3)) & 3) * 3;
                px[i * 4] = (byte)pal[k];
                px[i * 4 + 1] = (byte)pal[k + 1];
                px[i * 4 + 2] = (byte)pal[k + 2];
                if (!alpha)
                {
                    px[i * 4 + 3] = 255;
                }
            }
        }

        private static void From565(int c, Span<int> to)
        {
            int r = c >> 11, g = c >> 5 & 63, b = c & 31;
            to[0] = r << 3 | r >> 2;
            to[1] = g << 2 | g >> 4;
            to[2] = b << 3 | b >> 2;
        }

        private ref struct Bits
        {
            private ulong _low, _high;

            internal Bits(ReadOnlySpan<byte> b)
            {
                _low = BitConverter.ToUInt64(b);
                _high = BitConverter.ToUInt64(b.Slice(8));
            }

            internal int Take(int n)
            {
                if (n == 0)
                {
                    return 0;
                }

                var v = (int)(_low & ((1UL << n) - 1));
                _low = _low >> n | _high << (64 - n);
                _high >>= n;
                return v;
            }
        }

        // mode -> subsets, partition bits, rotation bits, index mode bits, colour bits, alpha bits, p-bits (1 per endpoint,
        // 2 per subset), index bits, second index bits
        private static readonly byte[,] Modes =
        {
            { 3, 4, 0, 0, 4, 0, 1, 3, 0 }, { 2, 6, 0, 0, 6, 0, 2, 3, 0 }, { 3, 6, 0, 0, 5, 0, 0, 2, 0 }, { 2, 6, 0, 0, 7, 0, 1, 2, 0 },
            { 1, 0, 2, 1, 5, 6, 0, 2, 3 }, { 1, 0, 2, 0, 7, 8, 0, 2, 2 }, { 1, 0, 0, 0, 7, 7, 1, 4, 0 }, { 2, 6, 0, 0, 5, 5, 1, 2, 0 },
        };

        private static void DecodeBc7(ReadOnlySpan<byte> b, Span<byte> px)
        {
            var mode = b[0] == 0 ? 8 : System.Numerics.BitOperations.TrailingZeroCount((uint)b[0]);
            if (mode > 7)
            {
                px.Slice(0, 64).Clear();
                return;
            }

            var bits = new Bits(b);
            bits.Take(mode + 1);
            int subsets = Modes[mode, 0], cb = Modes[mode, 4], ab = Modes[mode, 5], pk = Modes[mode, 6], ib = Modes[mode, 7], ib2 = Modes[mode, 8];
            int part = bits.Take(Modes[mode, 1]), rotation = bits.Take(Modes[mode, 2]), swap = bits.Take(Modes[mode, 3]);
            Span<int> e = stackalloc int[24];
            for (var c = 0; c < 3; c++)
            {
                for (var i = 0; i < subsets * 2; i++)
                {
                    e[i * 4 + c] = bits.Take(cb);
                }
            }

            for (var i = 0; i < subsets * 2; i++)
            {
                e[i * 4 + 3] = ab > 0 ? bits.Take(ab) : 255;
            }

            if (pk > 0)
            {
                Span<int> p = stackalloc int[6];
                for (var i = 0; i < (pk == 1 ? subsets * 2 : subsets); i++)
                {
                    p[i] = bits.Take(1);
                }

                for (var i = 0; i < subsets * 2; i++)
                {
                    for (var c = 0; c < (ab > 0 ? 4 : 3); c++)
                    {
                        e[i * 4 + c] = e[i * 4 + c] << 1 | p[pk == 1 ? i : i >> 1];
                    }
                }

                cb++;
                ab = ab > 0 ? ab + 1 : 0;
            }

            for (var i = 0; i < subsets * 2; i++)
            {
                for (var c = 0; c < (ab > 0 ? 4 : 3); c++)
                {
                    var n = c < 3 ? cb : ab;
                    var v = e[i * 4 + c] << (8 - n);
                    e[i * 4 + c] = v | v >> n;
                }
            }

            Span<int> first = stackalloc int[16], second = stackalloc int[16], set = stackalloc int[16];
            for (var i = 0; i < 16; i++)
            {
                set[i] = subsets == 1 ? 0 : subsets == 2 ? P2[part] >> i & 1 : (int)(P3[part] >> (2 * i) & 3);
                var anchor = i == 0 || (subsets == 2 && i == A2[part]) || (subsets == 3 && (i == A3a[part] || i == A3b[part]));
                first[i] = bits.Take(anchor ? ib - 1 : ib);
            }

            for (var i = 0; i < 16 && ib2 > 0; i++)
            {
                second[i] = bits.Take(i == 0 ? ib2 - 1 : ib2);
            }

            for (var i = 0; i < 16; i++)
            {
                int wc = Weight(first[i], ib), wa = ib2 > 0 ? Weight(second[i], ib2) : wc;
                if (swap == 1)
                {
                    (wc, wa) = (wa, wc);
                }

                var k = set[i] * 8;
                for (var c = 0; c < 4; c++)
                {
                    var w = c < 3 ? wc : wa;
                    px[i * 4 + c] = (byte)((e[k + c] * (64 - w) + e[k + 4 + c] * w + 32) >> 6);
                }

                if (rotation > 0)
                {
                    (px[i * 4 + 3], px[i * 4 + rotation - 1]) = (px[i * 4 + rotation - 1], px[i * 4 + 3]);
                }
            }
        }

        private static int Weight(int index, int bits) => bits == 2 ? W2[index] : bits == 3 ? W3[index] : W4[index];

        // ---- writing: endpoints along the block's main colour axis, then moved once to where its pixels want them

        // the main axis of n channels of the 16 pixels, and the two ends on it
        private static void Ends(ReadOnlySpan<byte> px, int n, Span<float> a, Span<float> b)
        {
            Span<float> mean = stackalloc float[4], cov = stackalloc float[16], axis = stackalloc float[4], next = stackalloc float[4];
            mean.Clear();
            cov.Clear();
            for (var i = 0; i < 16; i++)
            {
                for (var c = 0; c < n; c++)
                {
                    mean[c] += px[i * 4 + c] / 16f;
                }
            }

            for (var i = 0; i < 16; i++)
            {
                for (var c = 0; c < n; c++)
                {
                    for (var d = c; d < n; d++)
                    {
                        cov[c * 4 + d] += (px[i * 4 + c] - mean[c]) * (px[i * 4 + d] - mean[d]);
                    }
                }
            }

            var top = 0;
            for (var c = 0; c < n; c++)
            {
                for (var d = 0; d < c; d++)
                {
                    cov[c * 4 + d] = cov[d * 4 + c];
                }

                if (cov[c * 5] > cov[top * 5])
                {
                    top = c;
                }
            }

            for (var c = 0; c < n; c++)
            {
                axis[c] = cov[top * 4 + c];
            }

            for (var step = 0; step < 5; step++)
            {
                var length = 0f;
                for (var c = 0; c < n; c++)
                {
                    next[c] = 0;
                    for (var d = 0; d < n; d++)
                    {
                        next[c] += cov[c * 4 + d] * axis[d];
                    }

                    length += next[c] * next[c];
                }

                length = length > 1e-12f ? 1f / MathF.Sqrt(length) : 0f;
                for (var c = 0; c < n; c++)
                {
                    axis[c] = next[c] * length;
                }
            }

            float low = 0, high = 0;
            for (var i = 0; i < 16; i++)
            {
                var t = 0f;
                for (var c = 0; c < n; c++)
                {
                    t += (px[i * 4 + c] - mean[c]) * axis[c];
                }

                low = MathF.Min(low, t);
                high = MathF.Max(high, t);
            }

            for (var c = 0; c < n; c++)
            {
                a[c] = Math.Clamp(mean[c] + axis[c] * low, 0f, 255f);
                b[c] = Math.Clamp(mean[c] + axis[c] * high, 0f, 255f);
            }
        }

        // least squares: the ends that suit the chosen weights (0..1 from a to b) best
        private static void Refit(ReadOnlySpan<byte> px, int n, ReadOnlySpan<float> w, Span<float> a, Span<float> b)
        {
            float aa = 0, ab = 0, bb = 0;
            Span<float> xa = stackalloc float[4], xb = stackalloc float[4];
            xa.Clear();
            xb.Clear();
            for (var i = 0; i < 16; i++)
            {
                float t = w[i], s = 1 - t;
                aa += s * s;
                ab += s * t;
                bb += t * t;
                for (var c = 0; c < n; c++)
                {
                    xa[c] += s * px[i * 4 + c];
                    xb[c] += t * px[i * 4 + c];
                }
            }

            var det = aa * bb - ab * ab;
            if (det < 1e-4f)
            {
                return;
            }

            for (var c = 0; c < n; c++)
            {
                a[c] = Math.Clamp((xa[c] * bb - xb[c] * ab) / det, 0f, 255f);
                b[c] = Math.Clamp((xb[c] * aa - xa[c] * ab) / det, 0f, 255f);
            }
        }

        // the nearest of the levels between two ends for each pixel; returns the squared error
        private static int Pick(ReadOnlySpan<byte> px, int from, int n, ReadOnlySpan<int> a, ReadOnlySpan<int> b, int[] weights, Span<int> index)
        {
            Span<int> pal = stackalloc int[64];
            var count = weights.Length;
            for (var k = 0; k < count; k++)
            {
                for (var c = 0; c < n; c++)
                {
                    pal[k * 4 + c] = (a[c] * (64 - weights[k]) + b[c] * weights[k] + 32) >> 6;
                }
            }

            var axis = 0;
            for (var c = 0; c < n; c++)
            {
                axis += (b[c] - a[c]) * (b[c] - a[c]);
            }

            var scale = axis > 0 ? (count - 1f) / axis : 0f;
            var total = 0;
            for (var i = 0; i < 16; i++)
            {
                var dot = 0;
                for (var c = 0; c < n; c++)
                {
                    dot += (px[i * 4 + from + c] - a[c]) * (b[c] - a[c]);
                }

                var at = Math.Clamp((int)(dot * scale + 0.5f), 0, count - 1);
                var best = int.MaxValue;
                for (var k = Math.Max(0, at - 1); k <= Math.Min(count - 1, at + 1); k++)
                {
                    var error = 0;
                    for (var c = 0; c < n; c++)
                    {
                        var d = px[i * 4 + from + c] - pal[k * 4 + c];
                        error += d * d;
                    }

                    if (error < best)
                    {
                        best = error;
                        index[i] = k;
                    }
                }

                total += best;
            }

            return total;
        }

        private static readonly int[] Dxt = { 0, 21, 43, 64 };  // thirds

        private static void EncodeBc3(ReadOnlySpan<byte> px, Span<byte> to)
        {
            int a0 = 0, a1 = 255;
            for (var i = 0; i < 16; i++)
            {
                a0 = Math.Max(a0, px[i * 4 + 3]);
                a1 = Math.Min(a1, px[i * 4 + 3]);
            }

            to[0] = (byte)a0;
            to[1] = (byte)a1;
            ulong bits = 0;
            for (var i = 0; i < 16 && a0 > a1; i++)
            {
                var k = ((a0 - px[i * 4 + 3]) * 14 + (a0 - a1)) / (2 * (a0 - a1)); // 0..7 from a0 to a1
                bits |= (ulong)(k == 0 ? 0 : k == 7 ? 1 : k + 1) << (3 * i);
            }

            for (var i = 0; i < 6; i++)
            {
                to[2 + i] = (byte)(bits >> (8 * i));
            }

            Span<float> a = stackalloc float[4], b = stackalloc float[4], w = stackalloc float[16];
            Span<int> ia = stackalloc int[3], ib = stackalloc int[3], index = stackalloc int[16], kept = stackalloc int[16];
            Ends(px, 3, a, b);
            int best = int.MaxValue, c0 = 0, c1 = 0;
            for (var pass = 0; pass < 2; pass++)
            {
                int p = To565(a), q = To565(b);
                From565(p, ia);
                From565(q, ib);
                var error = Pick(px, 0, 3, ia, ib, Dxt, index);
                if (error < best)
                {
                    best = error;
                    c0 = p;
                    c1 = q;
                    index.CopyTo(kept);
                }

                if (pass == 0)
                {
                    for (var i = 0; i < 16; i++)
                    {
                        w[i] = index[i] / 3f;
                    }

                    Refit(px, 3, w, a, b);
                }
            }

            // some readers take c0 <= c1 for DXT1's other palette
            var flip = c0 < c1;
            uint colours = 0;
            for (var i = 0; i < 16 && c0 != c1; i++)
            {
                var k = flip ? 3 - kept[i] : kept[i];
                colours |= (uint)(k == 0 ? 0 : k == 3 ? 1 : k + 1) << (2 * i);
            }

            if (flip)
            {
                (c0, c1) = (c1, c0);
            }

            to[8] = (byte)c0;
            to[9] = (byte)(c0 >> 8);
            to[10] = (byte)c1;
            to[11] = (byte)(c1 >> 8);
            BitConverter.TryWriteBytes(to.Slice(12), colours);
        }

        private static int To565(ReadOnlySpan<float> c)
        {
            return (int)(c[0] * 31 / 255 + 0.5f) << 11 | (int)(c[1] * 63 / 255 + 0.5f) << 5 | (int)(c[2] * 31 / 255 + 0.5f);
        }

        private ref struct Writer
        {
            private ulong _low, _high;
            private int _at;

            internal void Put(int v, int n)
            {
                if (_at < 64)
                {
                    _low |= (ulong)(uint)v << _at;
                    if (_at + n > 64)
                    {
                        _high |= (ulong)(uint)v >> (64 - _at);
                    }
                }
                else
                {
                    _high |= (ulong)(uint)v << (_at - 64);
                }

                _at += n;
            }

            internal void Save(Span<byte> to)
            {
                BitConverter.TryWriteBytes(to, _low);
                BitConverter.TryWriteBytes(to.Slice(8), _high);
            }
        }

        // BC7 with its two one-colour-line modes: 6 (colour and alpha together, 16 levels) and 5 (apart, 4 levels each)
        private static void EncodeBc7(ReadOnlySpan<byte> px, Span<byte> to)
        {
            Span<float> a = stackalloc float[4], b = stackalloc float[4], w = stackalloc float[16];
            Span<int> ia = stackalloc int[4], ib = stackalloc int[4], qa = stackalloc int[4], qb = stackalloc int[4], index = stackalloc int[16];
            Span<int> ka = stackalloc int[4], kb = stackalloc int[4], kept = stackalloc int[16];
            int best = int.MaxValue, pa = 0, pb = 0;
            Ends(px, 4, a, b);
            for (var pass = 0; pass < 2; pass++)
            {
                var p = Quantise(a, qa, ia);
                var q = Quantise(b, qb, ib);
                var error = Pick(px, 0, 4, ia, ib, W4, index);
                if (error < best)
                {
                    best = error;
                    pa = p;
                    pb = q;
                    qa.CopyTo(ka);
                    qb.CopyTo(kb);
                    index.CopyTo(kept);
                }

                if (pass == 0)
                {
                    for (var i = 0; i < 16; i++)
                    {
                        w[i] = W4[index[i]] / 64f;
                    }

                    Refit(px, 4, w, a, b);
                }
            }

            var writer = new Writer();
            if (best > 16 * 12)
            {
                // alpha goes its own way in this block (a leaf's edge)?
                Span<int> alpha = stackalloc int[16], colour = stackalloc int[16], ca = stackalloc int[3], cb = stackalloc int[3];
                Span<int> aa = stackalloc int[1], ab = stackalloc int[1];
                aa[0] = 255;
                for (var i = 0; i < 16; i++)
                {
                    aa[0] = Math.Min(aa[0], px[i * 4 + 3]);
                    ab[0] = Math.Max(ab[0], px[i * 4 + 3]);
                }

                var other = Pick(px, 3, 1, aa, ab, W2, alpha);
                Ends(px, 3, a, b);
                var lowest = int.MaxValue;
                for (var pass = 0; pass < 2 && other < best; pass++)
                {
                    for (var c = 0; c < 3; c++)
                    {
                        qa[c] = (int)(a[c] * 127 / 255 + 0.5f);
                        qb[c] = (int)(b[c] * 127 / 255 + 0.5f);
                        ia[c] = qa[c] << 1 | qa[c] >> 6;
                        ib[c] = qb[c] << 1 | qb[c] >> 6;
                    }

                    var error = Pick(px, 0, 3, ia, ib, W2, index);
                    if (error < lowest)
                    {
                        lowest = error;
                        qa.Slice(0, 3).CopyTo(ca);
                        qb.Slice(0, 3).CopyTo(cb);
                        index.CopyTo(colour);
                    }

                    if (pass == 0)
                    {
                        for (var i = 0; i < 16; i++)
                        {
                            w[i] = W2[index[i]] / 64f;
                        }

                        Refit(px, 3, w, a, b);
                    }
                }

                if (lowest != int.MaxValue && lowest + other < best)
                {
                    // the first pixel's index has its top bit left out: swap the ends when it is set
                    if (colour[0] > 1)
                    {
                        for (var c = 0; c < 3; c++)
                        {
                            (ca[c], cb[c]) = (cb[c], ca[c]);
                        }

                        Flip(colour, 3);
                    }

                    if (alpha[0] > 1)
                    {
                        (aa[0], ab[0]) = (ab[0], aa[0]);
                        Flip(alpha, 3);
                    }

                    writer.Put(1 << 5, 6);
                    writer.Put(0, 2);
                    for (var c = 0; c < 3; c++)
                    {
                        writer.Put(ca[c], 7);
                        writer.Put(cb[c], 7);
                    }

                    writer.Put(aa[0], 8);
                    writer.Put(ab[0], 8);
                    for (var i = 0; i < 16; i++)
                    {
                        writer.Put(colour[i], i == 0 ? 1 : 2);
                    }

                    for (var i = 0; i < 16; i++)
                    {
                        writer.Put(alpha[i], i == 0 ? 1 : 2);
                    }

                    writer.Save(to);
                    return;
                }
            }

            if (kept[0] > 7)
            {
                for (var c = 0; c < 4; c++)
                {
                    (ka[c], kb[c]) = (kb[c], ka[c]);
                }

                (pa, pb) = (pb, pa);
                Flip(kept, 15);
            }

            writer.Put(1 << 6, 7);
            for (var c = 0; c < 4; c++)
            {
                writer.Put(ka[c], 7);
                writer.Put(kb[c], 7);
            }

            writer.Put(pa, 1);
            writer.Put(pb, 1);
            for (var i = 0; i < 16; i++)
            {
                writer.Put(kept[i], i == 0 ? 3 : 4);
            }

            writer.Save(to);
        }

        private static void Flip(Span<int> index, int top)
        {
            for (var i = 0; i < 16; i++)
            {
                index[i] = top - index[i];
            }
        }

        // 7 bits a channel and one shared lowest bit: the better of the two
        private static int Quantise(ReadOnlySpan<float> v, Span<int> q, Span<int> full)
        {
            float least = float.MaxValue;
            var p = 0;
            for (var bit = 0; bit < 2; bit++)
            {
                var error = 0f;
                for (var c = 0; c < 4; c++)
                {
                    var x = Math.Clamp((int)((v[c] - bit) / 2 + 0.5f), 0, 127) * 2 + bit;
                    error += (x - v[c]) * (x - v[c]);
                }

                // fully clear and fully solid pixels must stay so
                if (error < least)
                {
                    least = error;
                    p = bit;
                }
            }

            for (var c = 0; c < 4; c++)
            {
                q[c] = Math.Clamp((int)((v[c] - p) / 2 + 0.5f), 0, 127);
                full[c] = q[c] << 1 | p;
            }

            return p;
        }
    }
}
