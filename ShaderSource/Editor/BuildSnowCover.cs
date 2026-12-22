// The other way to make snowcover.bundle: with the Unity editor. Not needed when build_bundle.py is used.
//
// Editor: Unity 6000.5.7f1 (the game's), built-in render pipeline, Windows Build Support. 2022.3 writes the same program
// format and probably works too.
// New empty 3D (Built-in) project; copy SnowCover.hlsl and SnowCover.shader into Assets/SnowCover and this file into
// Assets/Editor; then menu SeasonsRestored > Build snow cover, or
//   Unity -batchmode -quit -projectPath <project> -executeMethod BuildSnowCover.Build
// The bundle ends up in <project>/Out/snowcover.bundle.
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class BuildSnowCover
{
    [MenuItem("SeasonsRestored/Build snow cover")]
    public static void Build()
    {
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
        Directory.CreateDirectory("Out");
        var build = new AssetBundleBuild
        {
            assetBundleName = "snowcover.bundle",
            assetNames = new[] { "Assets/SnowCover/SnowCover.shader" },
        };
        // type trees stay in (the default): they let another engine version read the bundle
        var made = BuildPipeline.BuildAssetBundles("Out", new[] { build },
            BuildAssetBundleOptions.UncompressedAssetBundle | BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64);
        Debug.Log(made != null ? "Out/snowcover.bundle built." : "The bundle wasn't built.");
    }
}
