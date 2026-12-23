using System;
using UnityEngine;

namespace SeasonsRestored.Client
{
    // How the ground's 12 layers are drawn in each season: how large a layer's picture lies on the ground, its brightness
    // and its contrast. MicroSplat reads them from a small texture (_PerTexProps: a column per layer, a row per setting).
    // 1.3.5 only has autumn's and summer's. The others are BSG's own from the October 2026 build of the game, whose
    // autumn and summer are the same as 1.3.5's in every value; here is where they differ from autumn.
    // (That build's values above 1 or below 0 can't be read any more: those stay autumn's, as summer has most of them too.)
    internal static class GroundSettings
    {
        private const int Size = 32;
        private const int Scale = 0;    // row: x and y scale
        private const int Tone = 3;     // row: brightness, contrast, and two that never change

        private static (int Layer, int Row, float X, float Y)[] For(Look look)
        {
            return look switch
            {
                Look.Winter => new[] { (0, Scale, 0.7f, 0.7f), (1, Scale, 0.6f, 0.6f), (8, Scale, 0.7f, 0.7f), (0, Tone, 0f, 1.2f) },
                Look.EarlySpring => new[] { (0, Scale, 0.9f, 0.9f), (0, Tone, 0f, 1.2f) },
                Look.Spring => new[]
                {
                    (1, Scale, 0.92f, 0.92f), (5, Scale, 0.85f, 0.58f), (0, Tone, 0.02f, 1.2f), (8, Tone, 0.02f, 1.2f), (11, Tone, -0.06f, 0.76f),
                },
                Look.LateAutumn => new[] { (0, Tone, 0f, 1.2f), (11, Tone, -0.06f, 0.9f) },
                _ => null,
            };
        }

        // autumn's settings with this season's in them; null: nothing to change. Throws if the game's aren't as known.
        internal static unsafe Texture2D Make(Texture autumn, Look look)
        {
            var changes = For(look);
            if (changes == null)
            {
                return null;
            }

            if (autumn.width != Size || autumn.height != Size || autumn.mipmapCount != 1
                || autumn.graphicsFormat != UnityEngine.Experimental.Rendering.GraphicsFormat.R32G32B32A32_SFloat)
            {
                throw new InvalidOperationException($"{autumn.width}x{autumn.height} {autumn.graphicsFormat}, not the layout this version of the mod knows");
            }

            // the game's can't be read here, so the changed cells are copied over it on the GPU
            var cells = new float[Size * Size * 4];
            foreach (var (layer, row, x, y) in changes)
            {
                var at = (row * Size + layer) * 4;
                cells[at] = x;
                cells[at + 1] = y;
                cells[at + 2] = row == Tone ? 0.4f : 0f;
                cells[at + 3] = row == Tone ? 1f : 0f;
            }

            Texture2D made = null, patch = null;
            try
            {
                patch = new Texture2D(Size, Size, TextureFormat.RGBAFloat, false, true);
                fixed (float* data = cells)
                {
                    patch.LoadRawTextureData((IntPtr)data, cells.Length * sizeof(float));
                }

                patch.Apply(false, true);
                made = new Texture2D(Size, Size, TextureFormat.RGBAFloat, false, true);
                made.Apply(false, true);
                made.name = "SeasonsRestored_" + look + "_PerTexProps";
                made.hideFlags = HideFlags.DontUnloadUnusedAsset;
                made.wrapMode = autumn.wrapMode;
                made.filterMode = autumn.filterMode;
                made.anisoLevel = autumn.anisoLevel;
                Graphics.CopyTexture(autumn, 0, 0, made, 0, 0);
                foreach (var (layer, row, _, _) in changes)
                {
                    Graphics.CopyTexture(patch, 0, 0, layer, row, 1, 1, made, 0, 0, layer, row);
                }

                return made;
            }
            catch
            {
                if (made != null)
                {
                    UnityEngine.Object.Destroy(made);
                }

                throw;
            }
            finally
            {
                if (patch != null)
                {
                    UnityEngine.Object.Destroy(patch);
                }
            }
        }
    }
}
