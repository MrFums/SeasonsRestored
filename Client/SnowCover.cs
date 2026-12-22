using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using RenderStackStructure.Core;
using RenderStackStructure.WaterStructure;
using UnityEngine;
using UnityEngine.Rendering;

namespace SeasonsRestored.Client
{
    // Snow on roofs, cars, rocks, roads and props: a pass of our own over the deferred G-buffer, before the lights are
    // drawn. It whitens what faces the sky and isn't under a roof (the game's own roof map, made for the rain).
    //
    // The pass goes where the game's render order still has a place for its own snow (injection point "Snow": after the
    // water, before the rain's wetting and the decals), on the player's camera and the sights' camera. The shader is
    // ours (ShaderSource/), in snowcover.bundle. Anything missing or going wrong: one line in the log, and no snow cover.
    //
    // Load once; Enable when the raid has started; Tick every frame of the raid; Disable when it ends.
    internal static class SnowCover
    {
        private const string ShaderName = "Hidden/SeasonsRestored/SnowCover";
        private const int CopyNormals = 0;
        private const int Cover = 1;

        private sealed class View
        {
            internal IntPtr Pointer;
            internal FeatureContext Context;
            internal Camera Camera;
            internal InjectionPoint Point;
            internal CommandBuffer Buffer;
            internal Material Material;
            internal bool Hdr;
            internal int Waters;
        }

        private static readonly List<View> Views = new List<View>();
        private static readonly HashSet<IntPtr> Skipped = new HashSet<IntPtr>();
        private static Shader _shader;
        private static readonly List<IntPtr> Live = new List<IntPtr>();
        private static bool _wanted, _failed;
        private static int _failures;
        private static float _amount;
        private static bool _drifts;
        private static int _normalsId, _waterId, _colorId, _paramsId, _params2Id;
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
                _normalsId = Shader.PropertyToID("_SWNormals");
                _waterId = Shader.PropertyToID("_SWWater");
                _colorId = Shader.PropertyToID("_SWSnowColor");
                _paramsId = Shader.PropertyToID("_SWSnowParams");
                _params2Id = Shader.PropertyToID("_SWSnowParams2");
                _shader = found;
                Plugin.Log.LogInfo("Snow cover shader loaded.");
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

        // amount: 0 none, 0.3 patches, 0.6 covered with thin spots, 1 all of it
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

        internal static void Disable()
        {
            _wanted = false;
            Skipped.Clear();
            foreach (var view in Views)
            {
                try
                {
                    Drop(view, true);
                }
                catch (Exception)
                {
                    // the raid's cameras are already gone
                }
            }

            Views.Clear();
        }

        private static readonly Predicate<IntPtr> Gone = pointer => !Live.Contains(pointer);

        // after a failure the next raid gets another try, a few times over
        internal static void EndRaid()
        {
            Disable();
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
                Material = new Material(_shader) { hideFlags = HideFlags.HideAndDontSave },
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

        private static void Set(View view)
        {
            // as bright as the snow in the winter ground textures, so roofs and ground match
            view.Material.SetVector(_colorId, Four(0.70f, 0.72f, 0.75f, 1f));
            // amount; snow from about 63 degrees of slope, full below 37; half a metre of play against the roof map
            view.Material.SetVector(_paramsId, Four(_drifts ? -_amount : _amount, 0.45f, 0.8f, 0.5f));
            // LDR cameras keep emission as 2^-x, where "none" is 1
            view.Material.SetVector(_params2Id, Four(1f, 0.85f, view.Hdr ? 0f : 1f, 0.0002f));
        }

        private static void Record(View view)
        {
            var buffer = view.Buffer;
            RenderTargetIdentifier camera = BuiltinRenderTextureType.CameraTarget;
            RenderTargetIdentifier normals = _normalsId;
            buffer.GetTemporaryRT(_normalsId, -1, -1, 0, FilterMode.Point, RenderTextureFormat.ARGB2101010, RenderTextureReadWrite.Linear);
            buffer.SetRenderTarget(normals);
            buffer.DrawProcedural(Matrix4x4.identity, view.Material, CopyNormals, MeshTopology.Triangles, 3);
            view.Waters = MaskWater(buffer, camera);

            // the same targets the game's own snow would have taken; its wetting writes the first two here too
            var targets = new Il2CppStructArray<RenderTargetIdentifier>(4);
            targets[0] = BuiltinRenderTextureType.GBuffer0;
            targets[1] = BuiltinRenderTextureType.GBuffer1;
            targets[2] = BuiltinRenderTextureType.GBuffer2;
            targets[3] = view.Hdr ? camera : BuiltinRenderTextureType.GBuffer3;
            buffer.SetRenderTarget(targets, camera);
            buffer.DrawProcedural(Matrix4x4.identity, view.Material, Cover, MeshTopology.Triangles, 3);
            buffer.ReleaseTemporaryRT(_normalsId);
            if (view.Waters > 0)
            {
                buffer.ReleaseTemporaryRT(_waterId);
            }
        }

        // The game's own winters keep snow off the water, which never freezes, right up to where its surface ends (seen in
        // SPT 4.1). Its water mask shader is still there: drawn with it, the map's water comes out red in a target of our
        // own, and the snow leaves those pixels alone. Returns how many waters there are.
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

            if (_waterMask != null)
            {
                foreach (var water in UnityEngine.Object.FindObjectsOfType<WaterObject>())
                {
                    var renderer = water != null ? water.Renderer : null;
                    if (renderer == null)
                    {
                        continue;
                    }

                    if (drawn++ == 0)
                    {
                        buffer.GetTemporaryRT(_waterId, -1, -1, 0, FilterMode.Point, RenderTextureFormat.R8, RenderTextureReadWrite.Linear);
                        RenderTargetIdentifier mask = _waterId;
                        buffer.SetRenderTarget(mask, camera);
                        buffer.ClearRenderTarget(false, true, Color.clear);
                    }

                    var mesh = water.Mesh;
                    for (var part = mesh != null ? mesh.subMeshCount - 1 : 0; part >= 0; part--)
                    {
                        buffer.DrawRenderer(renderer, _waterMask, part, 0);
                    }
                }
            }

            if (drawn == 0)
            {
                buffer.SetGlobalTexture(_waterId, Texture2D.blackTexture);
            }

            return drawn;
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
                if (view.Material != null)
                {
                    UnityEngine.Object.Destroy(view.Material);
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
