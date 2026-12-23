using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using RenderStackStructure.ImpostorsStructure;
using UnityEngine;
using UnityEngine.Rendering;

namespace SeasonsRestored.Client
{
    // One season's look on the loaded map: ground, trees, bushes and plants. Looks has one for each season but autumn,
    // which is how the game comes.
    //
    // What a material gets is the game's own list's say (SeasonTable). The pictures come from two places, the game first:
    //   - its own files (GameTextures): 1.3.5 still ships all of its other seasons' tree and plant textures, it just
    //     never uses them;
    //   - the season's pack (WinterPack), for what only 4.1 has: the ground, slopes, swamps and distant trees.
    //
    // Load(path)  once (plugin load is fine): reads the pack's index only.
    // Apply()     once the raid's scene is loaded (may be called again: what is already done is skipped):
    //             - terrain (not summer: SummerTerrain): every material whose _Diffuse is a MicroSplat texture array gets the
    //               pack's _Diffuse and _NormalSAO arrays (all six terrain maps share one MicroSplat set) and GroundSettings;
    //             - trees, bushes, hedges, plants, rocks, slopes, painted ground: every material on the list gets this
    //               season's pictures, colours and hue shift. What isn't on it stays as it is, as the game's makers left it;
    //             - distant trees (RenderStack impostors): the pack's pictures, matched by name.
    //             The pixels are uploaded on the first Apply and kept for later raids.
    // Restore()   at the raid's end: puts the game's look back. The game's materials are changed in place, and the
    //             shared ones can outlive the raid, so call it.
    //
    // Any failure is logged once and undone; the raid goes on with the game's own look.
    internal sealed class SeasonLook
    {
        private struct Change
        {
            internal Material Material;
            internal ImpostorType Impostor;
            internal int Property;
            internal Texture Original;
            internal bool IsColor;
            internal Color Color;
            internal bool IsHue;    // the hue shift was switched: it was On
            internal bool On;
        }

        private readonly string _label;      // "Winter look", for the log
        private readonly string _season;     // "winter"
        private readonly int _column;        // in SeasonTable
        internal readonly Look Season;

        private WinterPack _pack;
        private readonly Dictionary<string, int> TerrainIds = new Dictionary<string, int>();

        // uploaded textures, kept between raids
        private readonly Dictionary<string, Texture2DArray> Arrays = new Dictionary<string, Texture2DArray>();
        private readonly Dictionary<string, Texture> Textures = new Dictionary<string, Texture>();
        private readonly HashSet<IntPtr> Ours = new HashSet<IntPtr>();
        private readonly HashSet<string> Broken = new HashSet<string>();
        private readonly HashSet<string> Said = new HashSet<string>();
        private readonly HashSet<int> Done = new HashSet<int>();   // materials that have their row on

        // what Apply changed, for Restore
        private readonly List<Change> Changes = new List<Change>();

        // only while Apply runs
        private readonly Dictionary<string, FileStream> _streams = new Dictionary<string, FileStream>();
        private byte[] _buffer;
        private int _uploaded;

        // season: the name of its pack
        internal SeasonLook(Look look, string season)
        {
            Season = look;
            _season = season;
            _label = look + " look";
            _column = SeasonTable.Column(look);
        }

        // a pack is loaded
        internal bool Loaded => _pack != null;

        // Apply can do something: with a pack, or with the game's own files
        internal bool Available => _pack != null || GameTextures.Present;

        internal string DefaultPath => Path.Combine(Plugin.Packs, _season + ".swpack");

        // Reads the pack's index. False (and logged) if there is no pack or it can't be read.
        internal bool Load(string path)
        {
            try
            {
                Restore(release: true);
                _pack = null;
                if (!File.Exists(path))
                {
                    Plugin.Log.LogWarning($"{_label}: {Path.GetFileName(path)} is missing from the plugin's packs folder: ground, slopes, swamps and distant trees stay as they are.");
                    return false;
                }

                var pack = WinterPack.Read(path);
                var terrain = new List<string>();
                foreach (var pair in pack.Terrain)
                {
                    terrain.Add($"{pair.Key} {Array.FindAll(pair.Value, x => x != null).Length}/{pair.Value.Length} layers");
                }

                _pack = pack;
                Plugin.Log.LogInfo($"{_label}: pack {Path.GetFileName(path)} read: terrain {(terrain.Count > 0 ? string.Join(", ", terrain) : "none")}; "
                    + $"{pack.Textures.Count} slope and swamp textures, {pack.Impostors.Count} distant trees.");
                return true;
            }
            catch (Exception e)
            {
                _pack = null;
                Plugin.Log.LogWarning($"{_label}: can't read the texture pack {Path.GetFileName(path)}: {e.Message}");
                return false;
            }
        }

        // Puts the season on the loaded scene's materials.
        internal void Apply()
        {
            if (!Available)
            {
                return;
            }

            var watch = Stopwatch.StartNew();
            int terrain = 0, swaps = 0, materials = 0, errors = 0, impostors = 0;
            _uploaded = 0;
            try
            {
                Ids();
                var all = Resources.FindObjectsOfTypeAll<Material>();
                var names = new Dictionary<IntPtr, string>();
                for (var i = 0; i < all.Length; i++)
                {
                    try
                    {
                        var material = all[i];
                        if (material == null)
                        {
                            continue;
                        }

                        // Unity's own terrain helpers say they have a texture, then log an error when asked for it
                        if ((material.name ?? "").StartsWith("Hidden/TerrainEngine/", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        if (Terrain(material))
                        {
                            terrain++;
                        }

                        var n = Dress(material, names);
                        if (n >= 0)
                        {
                            swaps += n;
                            materials++;
                        }
                    }
                    catch (Exception e)
                    {
                        if (errors++ == 0)
                        {
                            Plugin.Log.LogWarning($"{_label}: skipped a material: {e.Message}");
                        }
                    }
                }

                impostors = Impostors();
                Plugin.Log.LogInfo($"{_label}: terrain on {terrain} materials, {materials} materials of the season list with {swaps} pictures, "
                    + $"{impostors} distant trees ({_uploaded} textures uploaded, {all.Length} materials checked{(errors > 0 ? $", {errors} skipped" : "")}) "
                    + $"in {watch.ElapsedMilliseconds} ms.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"{_label}: failed, the game's own look stays: {e}");
                Restore();
            }
            finally
            {
                foreach (var stream in _streams.Values)
                {
                    stream.Dispose();
                }

                _streams.Clear();
                _buffer = null;
            }
        }

        // Distant trees that got their own picture back as a raid ended, without the game being told.
        private static readonly List<ImpostorType> Stale = new List<ImpostorType>();

        // Tells the game about them, once the next raid's map stands; those that got a new picture since know already.
        internal static void RefreshTrees()
        {
            foreach (var type in Stale)
            {
                try
                {
                    if (type != null)
                    {
                        type.Refresh(ImpostorTypeChange.Bake);
                    }
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"A distant tree wasn't refreshed: {e.Message}");
                }
            }

            Stale.Clear();
        }

        // Puts the game's own textures back. release: also frees the uploaded textures. raidOver: the map is being taken
        // down. Refreshing a distant tree makes the game go through every tree of the map again, and with the map half gone
        // that can crash it, so then only the picture is put back.
        internal void Restore(bool release = false, bool raidOver = false)
        {
            var put = 0;
            for (var i = Changes.Count - 1; i >= 0; i--)
            {
                try
                {
                    var c = Changes[i];
                    if (c.Impostor != null && c.Original != null)
                    {
                        c.Impostor._albedo = c.Original.TryCast<Texture2D>();
                        c.Impostor._hueVariation = c.Color;
                        if (raidOver)
                        {
                            Stale.Add(c.Impostor);
                        }
                        else
                        {
                            c.Impostor.Refresh(ImpostorTypeChange.Bake);
                        }

                        put++;
                    }
                    else if (c.IsHue && c.Material != null)
                    {
                        Hue(c.Material, c.On);
                        put++;
                    }
                    else if (c.IsColor && c.Material != null)
                    {
                        c.Material.SetColor(c.Property, c.Color);
                        put++;
                    }
                    else if (c.Material != null)
                    {
                        c.Material.SetTexture(c.Property, c.Original);
                        put++;
                    }
                }
                catch (Exception e)
                {
                    Once("restore", $"{_label}: restoring a texture failed: {e.Message}");
                }
            }

            if (Changes.Count > 0)
            {
                Plugin.Log.LogInfo($"{_label}: the game's own look put back ({put} of {Changes.Count} changes).");
            }

            Changes.Clear();
            Done.Clear();
            if (!release)
            {
                return;
            }

            if (Arrays.Count + Textures.Count > 0)
            {
                Plugin.Log.LogInfo($"{_label}: {Arrays.Count + Textures.Count} textures freed.");
            }

            foreach (var array in Arrays.Values)
            {
                Destroy(array);
            }

            foreach (var texture in Textures.Values)
            {
                Destroy(texture);
            }

            Arrays.Clear();
            Textures.Clear();
            Ours.Clear();
            Broken.Clear();
        }

        private void Ids()
        {
            if (_pack == null)
            {
                return;
            }

            foreach (var property in _pack.Terrain.Keys)
            {
                if (!TerrainIds.ContainsKey(property))
                {
                    TerrainIds[property] = Shader.PropertyToID(property);
                }
            }

            if (!TerrainIds.ContainsKey("_Diffuse"))
            {
                TerrainIds["_Diffuse"] = Shader.PropertyToID("_Diffuse");
            }
        }

        // MicroSplat terrain material: the pack's arrays in place of its own
        private bool Terrain(Material material)
        {
            if (_pack == null || _pack.Terrain.Count == 0 || !material.HasTexture(TerrainIds["_Diffuse"]))
            {
                return false;
            }

            var diffuse = material.GetTexture(TerrainIds["_Diffuse"]);
            if (diffuse == null || diffuse.dimension != TextureDimension.Tex2DArray)
            {
                return false;
            }

            if (!Ours.Contains(diffuse.Pointer) && !(diffuse.name ?? "").StartsWith("MicroSplatConfig_", StringComparison.Ordinal))
            {
                return false;
            }

            var any = false;
            foreach (var pair in _pack.Terrain)
            {
                var id = TerrainIds[pair.Key];
                if (!material.HasTexture(id))
                {
                    continue;
                }

                var current = material.GetTexture(id);
                if (current == null || Ours.Contains(current.Pointer) || current.dimension != TextureDimension.Tex2DArray)
                {
                    continue;
                }

                var source = current.TryCast<Texture2DArray>();
                var layered = source != null ? ArrayFor(pair.Key, pair.Value, source) : null;
                if (layered == null)
                {
                    continue;
                }

                Changes.Add(new Change { Material = material, Property = id, Original = current });
                material.SetTexture(id, layered);
                any = true;
            }

            if (any)
            {
                Settings(material);
            }

            return any;
        }

        // the season's own scale, brightness and contrast of each ground layer
        private void Settings(Material material)
        {
            const string key = "ground settings";
            var id = Shader.PropertyToID("_PerTexProps");
            var current = material.HasTexture(id) ? material.GetTexture(id) : null;
            if (current == null || Ours.Contains(current.Pointer) || Broken.Contains(key))
            {
                return;
            }

            try
            {
                if (!Textures.TryGetValue(key, out var ours) || ours == null)
                {
                    ours = GroundSettings.Make(current, Season);
                    if (ours == null)
                    {
                        return;
                    }

                    Textures[key] = ours;
                    Ours.Add(ours.Pointer);
                }

                Changes.Add(new Change { Material = material, Property = id, Original = current });
                material.SetTexture(id, ours);
            }
            catch (Exception e)
            {
                Broken.Add(key);
                Once(key, $"{_label}: the ground keeps autumn's settings: {e.Message}");
            }
        }

        // the pack's array for one terrain property; layers the pack lacks are copied from the game's array
        private Texture2DArray ArrayFor(string property, WinterPack.Entry[] layers, Texture2DArray game)
        {
            if (Arrays.TryGetValue(property, out var have) && have != null)
            {
                return have;
            }

            if (Broken.Contains(property))
            {
                return null;
            }

            var first = Array.Find(layers, x => x != null);
            var partial = Array.Exists(layers, x => x == null);
            if (partial && (game.width != first.Width || game.height != first.Height || game.mipmapCount != first.Mips || game.depth != layers.Length))
            {
                // e.g. a lower terrain quality's 512 px array: can't take the missing layers from it; maybe the next one fits
                Once("shape" + property, $"{_label}: the pack has {Array.FindAll(layers, x => x != null).Length} of {layers.Length} {property} layers and "
                    + $"{game.name} ({game.width} px, {game.depth} layers, {game.mipmapCount} mips) can't fill the rest; left as it is.");
                return null;
            }

            var linear = !IsSrgb(game);
            Texture2DArray array = null;
            var temps = new List<Texture2D>();
            try
            {
                array = FullChain(first.Width, first.Height) == first.Mips
                    ? new Texture2DArray(first.Width, first.Height, layers.Length, (TextureFormat)first.Format, true, linear)
                    : new Texture2DArray(first.Width, first.Height, layers.Length, (TextureFormat)first.Format, first.Mips, linear);
                array.name = "SeasonsRestored_" + _season + property;
                array.hideFlags = HideFlags.DontUnloadUnusedAsset;
                array.wrapMode = game.wrapMode;
                array.filterMode = game.filterMode;
                array.anisoLevel = game.anisoLevel;
                array.Apply(false, true); // GPU only from here: the layers are copied in on the GPU
                if (partial && array.graphicsFormat != game.graphicsFormat)
                {
                    throw new InvalidOperationException($"{game.name} is {game.graphicsFormat}, the pack's layers {array.graphicsFormat}");
                }

                for (var slice = 0; slice < layers.Length; slice++)
                {
                    if (layers[slice] != null)
                    {
                        var layer = Upload(layers[slice], linear);
                        temps.Add(layer);
                        Graphics.CopyTexture(layer, 0, array, slice);
                    }
                    else
                    {
                        Graphics.CopyTexture(game, slice, array, slice);
                    }
                }

                Arrays[property] = array;
                Ours.Add(array.Pointer);
                return array;
            }
            catch (Exception e)
            {
                Broken.Add(property);
                Destroy(array);
                Plugin.Log.LogWarning($"{_label}: {property} array failed, terrain keeps the game's: {e.Message}");
                return null;
            }
            finally
            {
                foreach (var t in temps)
                {
                    Destroy(t);
                }
            }
        }

        // A material on the season list: this season's pictures, colours and hue shift. The number of pictures, or -1:
        // it isn't on the list, or already done.
        private int Dress(Material material, Dictionary<IntPtr, string> names)
        {
            var id = material.GetInstanceID();
            var row = Done.Contains(id) ? null : SeasonTable.For(material, names);
            if (row == null)
            {
                return -1;
            }

            Done.Add(id);
            var n = 0;
            foreach (var picture in row.Pictures)
            {
                var property = SeasonTable.Id(picture.Property);
                var current = material.GetTexture(property);
                var wanted = picture.Names[_column];
                if (string.Equals(current != null ? current.name : "", wanted, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Texture season = null;
                if (wanted.Length > 0)
                {
                    season = TextureFor(wanted, current);
                    if (season == null)
                    {
                        continue;
                    }
                }

                Changes.Add(new Change { Material = material, Property = property, Original = current });
                material.SetTexture(property, season);
                n++;
            }

            foreach (var color in row.Colors)
            {
                var property = SeasonTable.Id(color.Property);
                if (material.HasProperty(property))
                {
                    Changes.Add(new Change { Material = material, Property = property, IsColor = true, Color = material.GetColor(property) });
                    material.SetColor(property, color.Values[_column]);
                }
            }

            if (row.Hue != null)
            {
                var on = material.IsKeywordEnabled(SeasonTable.HueKeyword);
                var wanted = row.Hue[_column] == '1';
                if (on != wanted)
                {
                    Changes.Add(new Change { Material = material, IsHue = true, On = on });
                    Hue(material, wanted);
                }
            }

            return n;
        }

        private static void Hue(Material material, bool on)
        {
            if (on)
            {
                material.EnableKeyword(SeasonTable.HueKeyword);
            }
            else
            {
                material.DisableKeyword(SeasonTable.HueKeyword);
            }
        }

        // The picture of this name, from the game's own files or else the pack; null: not there or failed. game: the one it
        // replaces, for how it is sampled.
        private Texture TextureFor(string name, Texture game)
        {
            if (game == null)
            {
                return null;
            }

            var key = name.ToLowerInvariant();
            if (Textures.TryGetValue(key, out var have) && have != null)
            {
                return have;
            }

            if (Broken.Contains(key))
            {
                return null;
            }

            if ((!GameTextures.All.TryGetValue(key, out var entry) || !GameTextures.Usable(entry))
                && (_pack == null || !_pack.Textures.TryGetValue(key, out entry)))
            {
                Broken.Add(key);
                return null;
            }

            var isArray = game.dimension == TextureDimension.Tex2DArray;
            if (isArray != entry.Depth > 1)
            {
                return null;
            }

            try
            {
                var texture = isArray ? UploadArray(entry, game) : (Texture)Upload(entry, !IsSrgb(game));
                texture.name = entry.Name;
                texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
                texture.wrapMode = game.wrapMode;
                texture.filterMode = game.filterMode;
                texture.anisoLevel = game.anisoLevel;
                Textures[key] = texture;
                Ours.Add(texture.Pointer);
                return texture;
            }
            catch (Exception e)
            {
                Broken.Add(key);
                Once("upload", $"{_label}: {entry.Name} failed to load, {game.name} stays: {e.Message}");
                return null;
            }
        }

        // a whole texture array (Streets' and Ground Zero's small plants), layer after layer
        private Texture UploadArray(WinterPack.Entry entry, Texture game)
        {
            var source = game.TryCast<Texture2DArray>();
            if (source == null || source.depth != entry.Depth)
            {
                throw new InvalidOperationException($"{game.name} has {source?.depth} layers, {entry.Name} {entry.Depth}");
            }

            var linear = !IsSrgb(game);
            Texture2DArray array = null;
            try
            {
                array = FullChain(entry.Width, entry.Height) == entry.Mips
                    ? new Texture2DArray(entry.Width, entry.Height, entry.Depth, (TextureFormat)entry.Format, true, linear)
                    : new Texture2DArray(entry.Width, entry.Height, entry.Depth, (TextureFormat)entry.Format, entry.Mips, linear);
                array.Apply(false, true); // GPU only from here: the layers are copied in on the GPU
                var length = entry.Length / entry.Depth;
                for (var slice = 0; slice < entry.Depth; slice++)
                {
                    var layer = Upload(entry.Layer(slice, length), linear);
                    try
                    {
                        Graphics.CopyTexture(layer, 0, array, slice);
                    }
                    finally
                    {
                        Destroy(layer);
                    }
                }

                return array;
            }
            catch
            {
                Destroy(array);
                throw;
            }
        }

        // How much of its own colour shift a distant tree keeps: the near trees' rows switch it off in winter and both springs.
        private float MostHue => Season is Look.LateAutumn or Look.Summer ? 1f : 0f;

        // Trees far away are drawn from pictures of the autumn trees (RenderStack's impostors). The pack's go
        // in their place; the game then rebuilds its own copy (what its editor does after a new bake).
        private int Impostors()
        {
            if (_pack == null || _pack.Impostors.Count == 0)
            {
                return 0;
            }

            var n = 0;
            try
            {
                foreach (var type in Resources.FindObjectsOfTypeAll<ImpostorType>())
                {
                    var albedo = type != null ? type._albedo : null;
                    if (albedo == null || Ours.Contains(albedo.Pointer) || !_pack.Impostors.TryGetValue((albedo.name ?? "").ToLowerInvariant(), out var entry))
                    {
                        continue;
                    }

                    var picture = ImpostorFor(entry, albedo);
                    if (picture == null)
                    {
                        continue;
                    }

                    var hue = type._hueVariation;
                    Changes.Add(new Change { Impostor = type, Original = albedo, Color = hue });
                    type._albedo = picture;
                    if (hue.a > MostHue)
                    {
                        // each tree's own shift towards orange or yellow, as on the near ones
                        type._hueVariation = new Color(hue.r, hue.g, hue.b, MostHue);
                    }

                    try
                    {
                        type.Refresh(ImpostorTypeChange.Bake);
                    }
                    catch (Exception)
                    {
                        // the game wouldn't take it: its own picture back, before the log line
                        type._albedo = albedo;
                        type._hueVariation = hue;
                        Changes.RemoveAt(Changes.Count - 1);
                        type.Refresh(ImpostorTypeChange.Bake);
                        throw;
                    }

                    n++;
                    for (var i = Stale.Count - 1; i >= 0; i--)
                    {
                        if (Stale[i].Pointer == type.Pointer)
                        {
                            Stale.RemoveAt(i);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Once("impostors", $"{_label}: distant trees failed: {e.Message}");
            }

            return n;
        }

        private Texture2D ImpostorFor(WinterPack.Entry entry, Texture2D game)
        {
            var key = "impostor:" + entry.Name;
            if (Textures.TryGetValue(key, out var have) && have != null)
            {
                return have.TryCast<Texture2D>();
            }

            if (Broken.Contains(key))
            {
                return null;
            }

            // The game throws in its own code on a picture that doesn't fit its atlas, so only an exact match goes in.
            if (game.width != entry.Width || game.height != entry.Height || game.mipmapCount != entry.Mips)
            {
                Broken.Add(key);
                Once("impostorsize", $"{_label}: {entry.Name} is {game.width}x{game.height} with {game.mipmapCount} mips in the game, "
                    + $"{entry.Width}x{entry.Height} with {entry.Mips} in the pack; left as it is.");
                return null;
            }

            Texture2D texture = null;
            try
            {
                texture = Upload(entry, !IsSrgb(game));
                if (texture.graphicsFormat != game.graphicsFormat)
                {
                    throw new InvalidOperationException($"the game's is {game.graphicsFormat}, the pack's {texture.graphicsFormat}");
                }

                texture.name = entry.Name + " " + _season;
                texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
                texture.wrapMode = game.wrapMode;
                texture.filterMode = game.filterMode;
                texture.anisoLevel = game.anisoLevel;
                Textures[key] = texture;
                Ours.Add(texture.Pointer);
                return texture;
            }
            catch (Exception e)
            {
                Broken.Add(key);
                Destroy(texture);
                Once("impostor", $"{_label}: distant tree {entry.Name} failed to load: {e.Message}");
                return null;
            }
        }

        // one pack entry as a GPU-only Texture2D
        private unsafe Texture2D Upload(WinterPack.Entry entry, bool linear)
        {
            if (_buffer == null || _buffer.Length < entry.Length)
            {
                _buffer = new byte[Math.Max(entry.Length, _pack?.MaxLength ?? 0)];
            }

            if (!_streams.TryGetValue(entry.File, out var stream))
            {
                _streams[entry.File] = stream = new FileStream(entry.File, FileMode.Open, FileAccess.Read, FileShare.Read);
            }

            WinterPack.ReadData(stream, entry, _buffer);
            // the mipChain constructors are the ones the game calls itself; the mipCount ones only when a pack needs them
            var texture = FullChain(entry.Width, entry.Height) == entry.Mips
                ? new Texture2D(entry.Width, entry.Height, (TextureFormat)entry.Format, true, linear)
                : new Texture2D(entry.Width, entry.Height, (TextureFormat)entry.Format, entry.Mips, linear);
            try
            {
                fixed (byte* data = _buffer)
                {
                    texture.LoadRawTextureData((IntPtr)data, entry.Length);
                }

                texture.Apply(false, true); // upload, then drop the CPU copy
                _uploaded++;
                return texture;
            }
            catch
            {
                Destroy(texture);
                throw;
            }
        }

        private static int FullChain(int width, int height)
        {
            var size = Math.Max(width, height);
            var n = 1;
            while (size > 1)
            {
                size >>= 1;
                n++;
            }

            return n;
        }

        private static bool IsSrgb(Texture texture)
        {
            return texture.graphicsFormat.ToString().IndexOf("SRGB", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void Destroy(UnityEngine.Object thing)
        {
            try
            {
                if (thing != null)
                {
                    UnityEngine.Object.Destroy(thing);
                }
            }
            catch (Exception e)
            {
                Once("destroy", $"{_label}: freeing a texture failed: {e.Message}");
            }
        }

        private void Once(string key, string message)
        {
            if (Said.Add(key))
            {
                Plugin.Log.LogWarning(message);
            }
        }
    }
}
