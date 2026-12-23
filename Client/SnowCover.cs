using System;
using System.Collections.Generic;
using System.IO;
using Comfort.Common;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using RenderStackStructure.Core;
using RenderStackStructure.WaterStructure;
using RenderStackStructure.WettingStructure;
using UnityEngine;
using UnityEngine.Rendering;

namespace SeasonsRestored.Client
{
    // Snow on the ground, roofs, cars, rocks, roads and props: the game's own snow, drawn the way SPT 4.1's winter draws it. Its shader
    // (Hidden/Snowy) still comes with SPT 5.0's game, and the game's render order still has a place for it (injection point
    // "Snow"), but nothing runs it any more. The numbers below are the ones saved in 4.1's own winter objects and its
    // RainController; the four textures are the ones those objects use (packs/snowcover.swpack).
    //
    // What fed the shader is gone from 5.0 and made here: the copy of the normals with the mask of what takes snow (our own
    // small shader, snowcover.bundle) and the mask that keeps it off water. Anything missing or going wrong: one line in
    // the log, and no snow cover.
    //
    // Load once; Enable when the raid has started; Tick every frame of the raid; Disable when it ends.
    internal static class SnowCover
    {
        private const string ShaderName = "Hidden/SeasonsRestored/SnowCover";
        private const string GameShaderName = "Hidden/Snowy";

        private sealed class View
        {
            internal IntPtr Pointer;
            internal FeatureContext Context;
            internal Camera Camera;
            internal InjectionPoint Point;
            internal CommandBuffer Buffer;
            internal Material Material; // the game's snow
            internal Material Copy;
            internal bool Hdr;
            internal int Waters;
        }

        private static readonly List<View> Views = new List<View>();
        private static readonly HashSet<IntPtr> Skipped = new HashSet<IntPtr>();
        private static Shader _shader, _gameShader;
        private static Mesh _screen;
        private static readonly List<Texture2D> Pictures = new List<Texture2D>();
        private static readonly List<IntPtr> Live = new List<IntPtr>();
        private static bool _wanted, _failed;
        private static int _failures;
        private static float _amount;
        private static bool _drifts;
        private static int _normalsId, _waterId, _wetOffId;
        private static Material _waterMask;

        internal static bool Loaded => _shader != null && !_failed;

        internal static string DefaultPath =>
            Path.Combine(Plugin.Packs, "snowcover.bundle");

        internal static bool Load(string path)
        {
            if (_shader != null)
            {
                return true;
            }

            AssetBundle bundle = null;
            try
            {
                if (!File.Exists(path))
                {
                    Plugin.Log.LogInfo($"No {Path.GetFileName(path)}: no snow on roofs and objects.");
                    return false;
                }

                bundle = AssetBundle.LoadFromFile(path);
                if (bundle == null)
                {
                    throw new InvalidDataException("the bundle doesn't load");
                }

                Shader found = null;
                foreach (var asset in bundle.LoadAllAssets())
                {
                    var shader = asset != null ? asset.TryCast<Shader>() : null;
                    if (shader != null && shader.name == ShaderName)
                    {
                        found = shader;
                    }
                }

                if (found == null)
                {
                    throw new InvalidDataException("the shader isn't in the bundle");
                }

                if (!found.isSupported)
                {
                    throw new NotSupportedException("the graphics card or driver doesn't take the shader");
                }

                found.hideFlags = HideFlags.HideAndDontSave;
                _gameShader = Shader.Find(GameShaderName);
                if (_gameShader == null || !_gameShader.isSupported)
                {
                    throw new NotSupportedException("the game's own snow shader isn't there");
                }

                _normalsId = Shader.PropertyToID("_ScreenSpaceNormalAndAlphaMask");
                _waterId = Shader.PropertyToID("_DisableSnowMask");
                _wetOffId = Shader.PropertyToID("wetOffMask");
                LoadPictures(Path.ChangeExtension(path, ".swpack"));
                _screen = ScreenMesh();
                _shader = found;
                Plugin.Log.LogInfo("Snow cover: the game's own snow shader and its textures loaded.");
                return true;
            }
            catch (Exception e)
            {
                Fail(e);
                return false;
            }
            finally
            {
                try
                {
                    bundle?.Unload(false);
                }
                catch (Exception)
                {
                    // the shader is already out of it
                }
            }
        }

        // amount: 1 = as much as the game's own winter (or early spring) has, 0 none
        // drifts: early spring's, with bare ground between them
        internal static void Enable(float amount, bool drifts)
        {
            if (!Loaded)
            {
                return;
            }

            _amount = Math.Clamp(amount, 0f, 1f);
            _drifts = drifts;
            _wanted = _amount > 0f;
            _keepDry = _wanted && _drifts && LeaveDry(true);
            try
            {
                foreach (var view in Views)
                {
                    Set(view);
                }
            }
            catch (Exception e)
            {
                Fail(e);
                return;
            }

            Tick();
        }

        // The game makes and drops cameras (the sights' one) and their render contexts as it likes: keep up with them.
        internal static void Tick()
        {
            if (!_wanted || _failed)
            {
                return;
            }

            try
            {
                var stack = RenderStackInstance.Instance;
                var renderers = stack?._renderers;
                var count = renderers?.Count ?? 0;
                Live.Clear();
                for (var j = 0; j < count; j++)
                {
                    var context = renderers[j]?._context;
                    if (context == null)
                    {
                        continue;
                    }

                    Live.Add(context.Pointer);
                    if (!Skipped.Contains(context.Pointer) && !Has(context.Pointer))
                    {
                        Add(context);
                    }
                }

                // a new camera's context can get the address of one that is gone
                if (Skipped.Count > 0)
                {
                    Skipped.RemoveWhere(Gone);
                }

                for (var i = Views.Count - 1; i >= 0; i--)
                {
                    var alive = Live.Contains(Views[i].Pointer);
                    if (!alive || Views[i].Camera == null || Views[i].Camera.allowHDR != Views[i].Hdr)
                    {
                        Drop(Views[i], alive);
                        Views.RemoveAt(i);
                    }
                }
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        // the render contexts the game has now
        private static void FindLive()
        {
            Live.Clear();
            try
            {
                var renderers = RenderStackInstance.Instance?._renderers;
                var count = renderers?.Count ?? 0;
                for (var i = 0; i < count; i++)
                {
                    var context = renderers[i]?._context;
                    if (context != null)
                    {
                        Live.Add(context.Pointer);
                    }
                }
            }
            catch (Exception)
            {
                // the render stack is gone
            }
        }

        internal static void Disable()
        {
            _wanted = false;
            Skipped.Clear();
            FindLive();
            foreach (var view in Views)
            {
                try
                {
                    // at the raid's end the game may have dropped the camera's context already
                    Drop(view, Live.Contains(view.Pointer));
                }
                catch (Exception)
                {
                    // the raid's cameras are already gone
                }
            }

            Views.Clear();
            if (_keepDry)
            {
                _keepDry = false;
                LeaveDry(false);
            }
        }

        private static bool _keepDry;

        // Early spring has rain and snow at once: the game's wetting then leaves out what the snow's shader marked, as in SPT
        // 4.1's (StateSpringEarly), so wet ground stays dark and the snow on it doesn't. Winter has no wetting at all.
        private static bool LeaveDry(bool on)
        {
            try
            {
                var wetting = RenderStackInstance.GetFeature<IWetting>();
                if (wetting == null)
                {
                    return false;
                }

                wetting.WetOffMaskUsed = on;
                return true;
            }
            catch (Exception e)
            {
                if (on)
                {
                    Plugin.Log.LogWarning($"Early spring's snow may look wet in the rain: {e.Message}");
                }

                return false;
            }
        }

        private static readonly Predicate<IntPtr> Gone = pointer => !Live.Contains(pointer);

        // after a failure the next raid gets another try, a few times over
        internal static void EndRaid()
        {
            Disable();
            Swamps.Clear();
            _swampsSought = false;
            if (_failures < 3)
            {
                _failed = false;
            }
        }

        private static bool Has(IntPtr context)
        {
            foreach (var view in Views)
            {
                if (view.Pointer == context)
                {
                    return true;
                }
            }

            return false;
        }

        private static void Add(FeatureContext context)
        {
            var camera = context.Camera;
            var type = context.CameraType;
            if (camera == null || type == null)
            {
                return;
            }

            var name = type.name;
            var ours = name == "MainCamera" || name == "OpticCamera";
            if (ours && context._renderOrderManager?._map == null)
            {
                return; // not set up yet: next frame
            }

            var point = ours ? SnowPoint(context) : null;
            if (point == null)
            {
                Skipped.Add(context.Pointer);
                if (ours)
                {
                    Plugin.Log.LogWarning($"No snow on roofs and objects for {name}: its render order has no place for snow.");
                }

                return;
            }

            var view = new View
            {
                Pointer = context.Pointer,
                Context = context,
                Camera = camera,
                Point = point,
                Hdr = camera.allowHDR,
                Material = new Material(_gameShader) { hideFlags = HideFlags.HideAndDontSave },
                Copy = new Material(_shader) { hideFlags = HideFlags.HideAndDontSave },
                Buffer = new CommandBuffer(),
            };
            view.Buffer.name = "SeasonsRestored snow cover";
            Set(view);
            Record(view);
            // in the list first: if adding it throws halfway, Fail still takes it off
            Views.Add(view);
            context.AddCommandBuffer(point, view.Buffer);
            var roofs = Shader.GetGlobalTexture("_WeatherDepthMap");
            Plugin.Log.LogInfo($"Snow cover on {name} (amount {_amount:0.##}, {view.Waters} waters left out, {(view.Hdr ? "HDR" : "LDR")}, roof map {(roofs != null ? roofs.width + "x" + roofs.height : "not there yet")}).");
        }

        // the place the camera's render order keeps for snow; null when its profile has none
        private static InjectionPoint SnowPoint(FeatureContext context)
        {
            var map = context._renderOrderManager?._map;
            if (map == null)
            {
                return null;
            }

            foreach (var point in Resources.FindObjectsOfTypeAll<InjectionPoint>())
            {
                if (point != null && point.name == "Snow" && map.ContainsKey(point))
                {
                    return point;
                }
            }

            return null;
        }

        // SnowWetRenderer's saved values in 4.1's levels (the same in every one looked at), and what its RainController sets on
        // top: StateWinter (amount 1) or StateSpringEarly (0.74, 3.6 times as strong, spread by SeasonsSettings' factor).
        private static void Set(View view)
        {
            var m = view.Material;
            if (_drifts)
            {
                m.DisableKeyword("WINTER_SNOW");
            }
            else
            {
                m.EnableKeyword("WINTER_SNOW");
            }

            m.SetFloat("_SurfaceSnowIntensity", (_drifts ? 0.74f : 1f) * _amount);
            m.SetFloat("_Opaqueness", _drifts ? 3.6f : 1f);
            m.SetVector("_SpringSnowFactor", Four(0.3f, 0.3f, 0.1f, 0f));
            m.SetFloat("_SurfaceSnowBias", 0.004f);
            m.SetFloat("_SurfaceWetFactor", 1000f);
            m.SetFloat("_WetAngleMin", 0.48f);
            m.SetFloat("_WetAngleMax", 0.6f);
            m.SetFloat("_SnowTransition", 0.02f);
            m.SetFloat("_Glossness", 0.001f);
            m.SetFloat("_StormEnabled", 0f);
            m.SetVector("_SnowSpecularFactor", Four(0.7f, 1f, 1.5f, 0f));

            // the pictures repeat every 4 m and the noise every 14 m over the map's box
            var level = Singleton<LevelSettings>.Instance;
            var box = level != null ? level.RainBounds : new Bounds(Vector3.zero, Vector3.one * 1000f);
            Vector3 centre = box.center, size = box.size, min = centre - size, max = centre + size;
            m.SetVector("_MapBoundsMin", Four(min.x, min.y, min.z, 0f));
            m.SetVector("_MapBoundsMax", Four(max.x, max.y, max.z, 0f));
            m.SetFloat("_MapDownscale", (max.x - min.x + max.z - min.z) / 8f);
            m.SetVector("_TextureTiling", Four(size.x * 2f / 4f, size.z * 2f / 4f, 0f, 0f));
            m.SetVector("_NoiseTiling", Four(size.x * 2f / 14f, size.z * 2f / 14f, 0f, 0f));
            for (var i = 0; i < Pictures.Count; i++)
            {
                m.SetTexture(PictureSlots[i], Pictures[i]);
            }
        }

        private static readonly string[] PictureNames = { "Snow_03_d", "Snow_03_g", "Snow_03_n", "Noise_01_02_03" };
        private static readonly string[] PictureSlots = { "_AlbedoTex", "_SpecularMap", "_BumpMap", "_NoiseMap" };

        private static unsafe void LoadPictures(string path)
        {
            var pack = WinterPack.Read(path);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var data = new byte[pack.MaxLength];
            Pictures.Clear();
            foreach (var name in PictureNames)
            {
                if (!pack.Textures.TryGetValue(name.ToLowerInvariant(), out var entry))
                {
                    throw new InvalidDataException($"{Path.GetFileName(path)} has no {name}");
                }

                WinterPack.ReadData(stream, entry, data);
                var picture = new Texture2D(entry.Width, entry.Height, (TextureFormat)entry.Format, entry.Mips > 1, entry.Linear)
                {
                    name = name,
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Bilinear,
                    anisoLevel = entry.Mips > 1 ? 5 : 1,
                };
                Pictures.Add(picture);
                fixed (byte* raw = data)
                {
                    picture.LoadRawTextureData((IntPtr)raw, entry.Length);
                }

                picture.Apply(false, true);
            }
        }

        // SnowWetRenderer.CreateQuad: the shader works out each pixel's place in the world from this square just ahead of the camera
        private static Mesh ScreenMesh()
        {
            var corners = new Il2CppStructArray<Vector3>(4);
            corners[0] = Three(-1f, -1f);
            corners[1] = Three(-1f, 1f);
            corners[2] = Three(1f, 1f);
            corners[3] = Three(1f, -1f);
            var order = new Il2CppStructArray<int>(6);
            order[0] = 0;
            order[1] = 2;
            order[2] = 1;
            order[3] = 0;
            order[4] = 3;
            order[5] = 2;
            return new Mesh
            {
                name = "SeasonsRestored snow",
                hideFlags = HideFlags.HideAndDontSave,
                vertices = corners,
                triangles = order,
                bounds = new Bounds(Vector3.zero, Vector3.one * 2.1474836E+09f),
            };
        }

        private static Vector3 Three(float x, float y) => new Vector3(x, y, -0.1f);

        private static void Record(View view)
        {
            var buffer = view.Buffer;
            RenderTargetIdentifier camera = BuiltinRenderTextureType.CameraTarget;
            RenderTargetIdentifier normals = _normalsId;
            buffer.GetTemporaryRT(_normalsId, -1, -1, 0, FilterMode.Point, RenderTextureFormat.ARGB2101010, RenderTextureReadWrite.Linear);
            buffer.SetRenderTarget(normals);
            buffer.DrawProcedural(Matrix4x4.identity, view.Copy, 0, MeshTopology.Triangles, 3);
            view.Waters = MaskWater(buffer, camera);

            // the fifth target is where the shader writes what the rain's wetting should leave dry
            buffer.GetTemporaryRT(_wetOffId, -1, -1, 0, FilterMode.Point, RenderTextureFormat.R8, RenderTextureReadWrite.Linear);
            RenderTargetIdentifier dry = _wetOffId;
            buffer.SetRenderTarget(dry);
            buffer.ClearRenderTarget(false, true, Color.black);
            var targets = new Il2CppStructArray<RenderTargetIdentifier>(5);
            targets[0] = BuiltinRenderTextureType.GBuffer0;
            targets[1] = BuiltinRenderTextureType.GBuffer1;
            targets[2] = BuiltinRenderTextureType.GBuffer2;
            targets[3] = view.Hdr ? camera : BuiltinRenderTextureType.GBuffer3;
            targets[4] = dry;
            buffer.SetRenderTarget(targets, camera);
            buffer.DrawMesh(_screen, Matrix4x4.identity, view.Material, 0, 0);
            buffer.ReleaseTemporaryRT(_normalsId);
            if (!_keepDry)
            {
                buffer.ReleaseTemporaryRT(_wetOffId); // else the rain's wetting, drawn next, does it
            }

            if (view.Waters > 0)
            {
                buffer.ReleaseTemporaryRT(_waterId);
            }
        }

        // The game's own winters keep snow off the water, which never freezes, right up to where its surface ends (seen in
        // SPT 4.1). Its water mask shader is still there: drawn with it, the map's water comes out red in a target of our
        // own, and the snow leaves those pixels alone. Returns how many waters there are.
        // Swamps are no water to the game but a solid surface. Their shader marks itself in 4.1's mask, but for its storm:
        // no snow on them either.
        private static int MaskWater(CommandBuffer buffer, RenderTargetIdentifier camera)
        {
            var drawn = 0;
            if (_waterMask == null)
            {
                var shader = Shader.Find("Hidden/Water/Mask");
                if (shader != null && shader.isSupported)
                {
                    _waterMask = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                }
                else
                {
                    Plugin.Log.LogWarning("The game's water mask shader isn't there: snow may lie on water.");
                }
            }

            void Begin()
            {
                if (drawn++ == 0)
                {
                    buffer.GetTemporaryRT(_waterId, -1, -1, 0, FilterMode.Point, RenderTextureFormat.R8, RenderTextureReadWrite.Linear);
                    RenderTargetIdentifier mask = _waterId;
                    buffer.SetRenderTarget(mask, camera);
                    buffer.ClearRenderTarget(false, true, Color.clear);
                }
            }

            if (_waterMask != null)
            {
                foreach (var water in UnityEngine.Object.FindObjectsOfType<WaterObject>())
                {
                    var renderer = water != null ? water.Renderer : null;
                    if (renderer == null)
                    {
                        continue;
                    }

                    Begin();
                    var mesh = water.Mesh;
                    for (var part = mesh != null ? mesh.subMeshCount - 1 : 0; part >= 0; part--)
                    {
                        buffer.DrawRenderer(renderer, _waterMask, part, 0);
                    }
                }

                FindSwamps();
                foreach (var (swamp, part) in Swamps)
                {
                    if (swamp != null)
                    {
                        Begin();
                        buffer.DrawRenderer(swamp, _waterMask, part, 0);
                    }
                }
            }

            if (drawn == 0)
            {
                buffer.SetGlobalTexture(_waterId, Texture2D.blackTexture);
            }

            return drawn;
        }

        private const string SwampShader = "Custom/Swamp Shader";
        private static readonly List<(Renderer Renderer, int Part)> Swamps = new List<(Renderer, int)>();
        private static bool _swampsSought;

        // once a raid, and only on a map that has a swamp's material: going through all of a map's objects takes a moment
        private static void FindSwamps()
        {
            if (_swampsSought)
            {
                return;
            }

            _swampsSought = true;
            var materials = new HashSet<IntPtr>();
            foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (material != null && material.shader != null && material.shader.name == SwampShader)
                {
                    materials.Add(material.Pointer);
                }
            }

            if (materials.Count == 0)
            {
                return;
            }

            foreach (var renderer in UnityEngine.Object.FindObjectsOfType<MeshRenderer>())
            {
                var first = renderer.sharedMaterial; // the swamps have only the one
                if (first != null && materials.Contains(first.Pointer))
                {
                    Swamps.Add((renderer, 0));
                }
            }

            Plugin.Log.LogInfo($"Snow cover: {Swamps.Count} swamp surface(s) left out.");
        }

        private static void Drop(View view, bool alive)
        {
            try
            {
                if (alive && view.Camera != null)
                {
                    view.Context.RemoveCommandBuffer(view.Point, view.Buffer);
                }
            }
            finally
            {
                view.Buffer.Release();
                foreach (var material in new[] { view.Material, view.Copy })
                {
                    if (material != null)
                    {
                        UnityEngine.Object.Destroy(material);
                    }
                }
            }
        }

        private static Vector4 Four(float x, float y, float z, float w)
        {
            Vector4 v = default;
            v.x = x;
            v.y = y;
            v.z = z;
            v.w = w;
            return v;
        }

        private static void Fail(Exception e)
        {
            _failed = true;
            _failures++;
            Plugin.Log.LogWarning($"No snow on roofs and objects: {e.Message}");
            Disable();
        }
    }
}
