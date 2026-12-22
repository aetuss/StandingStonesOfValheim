// The Unity side of the stones' models (copied into the Unity project's Assets/Editor by build-models.ps1):
// Unity.exe -batchmode -quit -projectPath <project> -executeMethod SsovBuild.Build
// Everything in Assets/SSoV goes into one asset bundle, ssov_models: each stone's mesh, its collider's mesh
// (<name>_hull) and its two pictures. No material and no shader: those are made in the game, on the game's own.
// Then the bundle is opened as the mod opens it and looked through; a line with BAD stops the build.
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class SsovBuild
{
    const string Source = "Assets/SSoV", Bundle = "ssov_models", Output = "Bundles";

    public static void Build()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { Source }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            ModelImporter model = (ModelImporter)AssetImporter.GetAtPath(path);
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.importAnimation = false;
            model.importCameras = false;
            model.importLights = false;
            model.importNormals = ModelImporterNormals.Import;
            model.importTangents = ModelImporterTangents.CalculateMikk;
            model.isReadable = true; // (the collider is made from its mesh in the game)
            model.assetBundleName = Bundle;
            model.SaveAndReimport();
        }
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Source }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            TextureImporter t = (TextureImporter)AssetImporter.GetAtPath(path);
            bool bump = path.EndsWith("_bump.png");
            t.textureType = bump ? TextureImporterType.NormalMap : TextureImporterType.Default;
            t.sRGBTexture = !bump;
            t.mipmapEnabled = true;
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = 4;
            t.alphaSource = TextureImporterAlphaSource.None;
            t.isReadable = false;
            t.maxTextureSize = 1024;
            // (crunched: twenty-one pairs of pictures at full size made the mod 36 MB)
            t.textureCompression = TextureImporterCompression.Compressed;
            t.crunchedCompression = true;
            t.compressionQuality = bump ? 90 : 80;
            t.assetBundleName = Bundle;
            t.SaveAndReimport();
        }
        Directory.CreateDirectory(Output);
        AssetBundleManifest made = BuildPipeline.BuildAssetBundles(Output, BuildAssetBundleOptions.ForceRebuildAssetBundle | BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64);
        if (made == null) { Debug.LogError("SSoV check: BAD, no bundle made"); EditorApplication.Exit(1); return; }
        Check();
    }

    static void Check()
    {
        AssetBundle bundle = AssetBundle.LoadFromMemory(File.ReadAllBytes(Output + "/" + Bundle));
        if (bundle == null) { Debug.LogError("SSoV check: BAD, the bundle doesn't open"); return; }
        foreach (string name in (System.Environment.GetEnvironmentVariable("SSOV_MODELS") ?? "").Split(','))
        {
            if (name.Length == 0) continue;
            GameObject go = bundle.LoadAsset<GameObject>(name);
            Texture2D tex = bundle.LoadAsset<Texture2D>(name + "_tex"), bump = bundle.LoadAsset<Texture2D>(name + "_bump");
            string text = "";
            bool body = false, hull = false;
            if (go != null)
                foreach (MeshFilter f in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    Mesh m = f.sharedMesh;
                    Bounds b = m.bounds;
                    // as the game will place it: the object's own turn and size counted in
                    Vector3 size = f.transform.TransformVector(b.size);
                    text += " " + f.name + " " + m.vertexCount + " verts, size " + size.ToString("F2") + ", low " + f.transform.TransformPoint(b.min).y.ToString("F2") + ", turn " + f.transform.rotation.eulerAngles + ", scale " + f.transform.lossyScale + ", tangents " + m.tangents.Length + ";";
                    if (f.name == name) body = true;
                    if (f.name == name + "_hull") hull = true;
                }
            bool ok = body && hull && tex != null && bump != null;
            Debug.Log("SSoV check: " + name + (ok ? " OK:" : " BAD:") + text + " tex " + (tex != null ? tex.width + " " + tex.format : "none") + ", bump " + (bump != null ? bump.width + " " + bump.format : "none"));
        }
        bundle.Unload(true);
    }
}
