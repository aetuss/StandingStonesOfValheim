using System.Collections.Generic;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // The stones' own models, one for each god, with the god's carving on both faces. Made in Blender
    // (models\*.py), packed by Unity into the asset bundle ssov_models (models\build-models.ps1) and carried
    // inside the dll. The bundle holds meshes and pictures only; the material is made here, on the game's own
    // shader. A god without a model in it yet stands as before, on the game's vegvisir.
    static class StoneModels
    {
        // Where the god's rune sits on the model's face: how high (metres over the ground) and how big.
        internal const float RuneHeight = 3.02f;
        internal const float RuneSize = 0.95f;

        static AssetBundle bundle;
        static bool tried;

        static AssetBundle Bundle
        {
            get
            {
                if (tried) return bundle;
                tried = true;
                // Read whole into memory: a compressed bundle opened on the dll's own stream would be read from it
                // later, when the stream is gone.
                try
                {
                    using (System.IO.Stream stream = typeof(StoneModels).Assembly.GetManifestResourceStream("SSoV.Models.ssov_models"))
                    {
                        if (stream == null) return null;
                        byte[] data = new byte[stream.Length];
                        int read = 0;
                        while (read < data.Length)
                        {
                            int n = stream.Read(data, read, data.Length - read);
                            if (n <= 0) break;
                            read += n;
                        }
                        if (read == data.Length) bundle = AssetBundle.LoadFromMemory(data);
                    }
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("The stones' models couldn't be loaded (they keep the game's look): " + e.Message); }
                return bundle;
            }
        }

        // The packed copy isn't needed once every stone has taken its own out.
        internal static void Done()
        {
            if (bundle != null) bundle.Unload(false);
            bundle = null;
        }

        // The god's pillar under parent, its foot in the ground, its faces along z; null if it has no model.
        internal static GameObject Make(Stone stone, Transform parent)
        {
            string name = stone.Id.ToLowerInvariant();
            AssetBundle from = Bundle;
            GameObject source = from != null && from.Contains(name) ? from.LoadAsset<GameObject>(name) : null;
            if (source == null) return null;
            MeshFilter body = null, hull = null;
            foreach (MeshFilter filter in source.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name == name) body = filter;
                else if (filter.name == name + "_hull") hull = filter;
            }
            if (body == null || body.sharedMesh == null || hull == null || hull.sharedMesh == null)
            {
                Plugin.Log.LogWarning(stone.Id + "'s model isn't whole; it keeps the game's look.");
                return null;
            }
            GameObject go = new GameObject("SSoV_Pillar_" + stone.Id);
            go.layer = LayerMask.NameToLayer("static_solid");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = body.sharedMesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            MeshCollider collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = hull.sharedMesh;
            if (Runes.CanDraw) renderer.sharedMaterial = Paint(from, name);
            return go;
        }

        static Material Paint(AssetBundle from, string name)
        {
            Material material = new Material(Base());
            material.name = "SSoV_" + name;
            Dress(material, from.LoadAsset<Texture2D>(name + "_tex"), from.LoadAsset<Texture2D>(name + "_bump"));
            return material;
        }

        static void Dress(Material m, Texture2D paint, Texture2D bump)
        {
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", paint);
            if (m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", bump);
            if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1f);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.12f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            m.EnableKeyword("_NORMALMAP");
        }

        static Shader standard;

        // (Shader.Find doesn't find it in the game: it's among the game's loaded things.)
        static Material Base()
        {
            if (standard == null)
                foreach (Shader shader in Resources.FindObjectsOfTypeAll<Shader>())
                    if (shader != null && shader.name == "Standard") { standard = shader; break; }
            if (standard == null) standard = Shader.Find("Standard");
            return new Material(standard);
        }

#if SSOV_DEV
        // Development only: the same pictures on each of the game's own shaders that could carry them, to choose by.
        internal static List<KeyValuePair<string, Material>> Trials(Material ours)
        {
            List<KeyValuePair<string, Material>> list = new List<KeyValuePair<string, Material>>();
            foreach (string prefab in new[] { "stone_wall_1x1", "Vegvisir_Eikthyr", "Rock_3", "blackmarble_1x1" })
            {
                GameObject go = ZNetScene.instance.GetPrefab(prefab);
                if (go == null) go = Jotunn.Managers.PrefabManager.Instance.GetPrefab(prefab);
                Renderer r = go != null ? go.GetComponentInChildren<MeshRenderer>(true) : null;
                if (r == null || r.sharedMaterial == null) continue;
                Material m = new Material(r.sharedMaterial);
                string text = prefab + ": " + r.sharedMaterial.name + " on " + m.shader.name + ";";
                for (int i = 0; i < m.shader.GetPropertyCount(); i++)
                {
                    string p = m.shader.GetPropertyName(i);
                    UnityEngine.Rendering.ShaderPropertyType type = m.shader.GetPropertyType(i);
                    if (type == UnityEngine.Rendering.ShaderPropertyType.Texture) text += " " + p + "=" + (m.GetTexture(p) != null ? m.GetTexture(p).name : "-");
                    else if (type == UnityEngine.Rendering.ShaderPropertyType.Color) text += " " + p + "=" + m.GetColor(p);
                    else if (type != UnityEngine.Rendering.ShaderPropertyType.Vector) text += " " + p + "=" + m.GetFloat(p).ToString("0.###");
                }
                text += "; keywords " + string.Join(" ", m.shaderKeywords);
                Dress(m, ours.GetTexture("_MainTex") as Texture2D, ours.GetTexture("_BumpMap") as Texture2D);
                if (m.HasProperty("_MainTex")) { m.SetTextureScale("_MainTex", Vector2.one); m.SetTextureOffset("_MainTex", Vector2.zero); }
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
                list.Add(new KeyValuePair<string, Material>(prefab, m));
                Plugin.Log.LogInfo("Shader trial " + text);
            }
            return list;
        }
#endif
    }
}
