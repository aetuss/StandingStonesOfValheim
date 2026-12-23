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
        // Where the god's rune sits on the model's face: how high (metres over the ground) and how big. The stones of
        // a land share a shape.
        internal static void RuneAt(Stone stone, out float height, out float size)
        {
            switch (stone.Id)
            {
                case "Freyr": case "Ullr": case "Idun": case "Eir":   // broad, the rune in a ring
                    height = 2.30f;
                    size = 0.80f;
                    break;
                case "Hel": case "Mimir": case "Skadi": case "Heimdall":   // tall and pointed, the rune in a pointed oval
                    height = 3.19f;
                    size = 0.92f;
                    break;
                case "Thor": case "Baldr": case "Hermod": case "Vidarr":   // broad-shouldered, the rune in a ring
                    height = 2.78f;
                    size = 0.84f;
                    break;
                case "Odin": case "Freyja": case "Loki": case "Sigyn":   // two-pointed, the rune in a ring
                    height = 2.89f;
                    size = 0.84f;
                    break;
                default:                                              // Tyr, Bragi, Frigg, Njord: the rounded head
                    height = 3.02f;
                    size = 0.95f;
                    break;
            }
        }

        static AssetBundle bundle;
        static bool tried;

        static AssetBundleCreateRequest reading;
        static byte[] packed;

        // Unpacking the models takes the better part of a second: begun as soon as the mod starts, on the game's own
        // loading threads, while the game loads its own things. Whoever asks for them first waits for what's left of it.
        internal static void Begin()
        {
            // Read whole into memory: a compressed bundle opened on the dll's own stream would be read from it
            // later, when the stream is gone.
            try
            {
                using (System.IO.Stream stream = typeof(StoneModels).Assembly.GetManifestResourceStream("SSoV.Models.ssov_models"))
                {
                    if (stream == null) return;
                    byte[] data = new byte[stream.Length];
                    int read = 0;
                    while (read < data.Length)
                    {
                        int n = stream.Read(data, read, data.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    if (read != data.Length) return;
                    packed = data; // (held until it's read)
                    reading = AssetBundle.LoadFromMemoryAsync(data);
                }
            }
            catch (System.Exception e) { NotLoaded(e); }
        }

        static void NotLoaded(System.Exception e)
        {
            Plugin.Log.LogWarning("The stones' models couldn't be loaded (they keep the game's look): " + e.Message);
        }

        static AssetBundle Bundle
        {
            get
            {
                if (tried) return bundle;
                tried = true;
                try { if (reading != null) bundle = reading.assetBundle; }
                catch (System.Exception e) { NotLoaded(e); }
                reading = null;
                packed = null;
                return bundle;
            }
        }

        // The rune altar's mesh and material from the bundle; false if they aren't there.
        internal static bool Altar(out Mesh mesh, out Material material)
        {
            mesh = null;
            material = null;
            AssetBundle from = Bundle;
            GameObject source = from != null && from.Contains("altar") ? from.LoadAsset<GameObject>("altar") : null;
            if (source == null) return false;
            foreach (MeshFilter filter in source.GetComponentsInChildren<MeshFilter>(true))
                if (filter.name == "altar") mesh = filter.sharedMesh;
            if (mesh == null) return false;
            if (Runes.CanDraw)
            {
                material = Paint(from, "altar");
                // (darker than the stones: it stands in the open, where a pale top turns all white in the sun)
                if (material.HasProperty("_Color")) material.SetColor("_Color", new Color(0.74f, 0.71f, 0.66f));
            }
            return true;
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
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // the carving as it was drawn on the front, mirrored on the back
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
            if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1.4f); // (the carving's lines are the game's light, hardly any paint)
            if (m.HasProperty("_MainTex")) { m.SetTextureScale("_MainTex", Vector2.one); m.SetTextureOffset("_MainTex", Vector2.zero); }
            if (m.HasProperty("_Color")) m.SetColor("_Color", Tone);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.12f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            // The rock's own moss off: it lay in blocky green patches over the carving (the stone has its moss painted on).
            if (m.HasProperty("_MossAlpha")) m.SetFloat("_MossAlpha", 0f);
            // Nor its snow: it settled in small lumps on the carving's every edge (the mountains' stones have theirs painted on).
            if (m.HasProperty("_AddSnow")) m.SetFloat("_AddSnow", 0f);
            m.DisableKeyword("_ADDSNOW_ON");
            m.EnableKeyword("_NORMALMAP");
        }

        // A little darker and warmer than drawn: the game's shade is a strong blue, and a pale grey stone turned
        // all blue in it.
        static readonly Color Tone = new Color(0.96f, 0.91f, 0.82f);

        // Mimir's water in the altar's bowl: the same material, smooth, dark and wet, with no picture on it.
        internal static Material Water()
        {
            Material m = new Material(Base());
            m.name = "SSoV_water";
            Dress(m, Texture2D.whiteTexture, null);
            m.DisableKeyword("_NORMALMAP");
            if (m.HasProperty("_Color")) m.SetColor("_Color", new Color(0.08f, 0.25f, 0.31f));
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.92f);
            return m;
        }

        static Material rock;

        // The game's own rock material (rain wets it); without it, the
        // Standard shader. (Shader.Find doesn't find that in the game: it's among the game's loaded things.)
        static Material Base()
        {
            if (rock == null)
            {
                GameObject prefab = Jotunn.Managers.PrefabManager.Instance.GetPrefab("Rock_3");
                if (prefab != null)
                    foreach (MeshRenderer r in prefab.GetComponentsInChildren<MeshRenderer>(true))
                        if (r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name == "Custom/StaticRock") { rock = r.sharedMaterial; break; }
            }
            if (rock != null) return new Material(rock);
            Shader standard = null;
            foreach (Shader shader in Resources.FindObjectsOfTypeAll<Shader>())
                if (shader != null && shader.name == "Standard") { standard = shader; break; }
            return new Material(standard != null ? standard : Shader.Find("Standard"));
        }

#if SSOV_DEV
        // Development only: the stone in other tones, to choose by.
        internal static List<KeyValuePair<string, Material>> Trials(Material ours)
        {
            List<KeyValuePair<string, Material>> list = new List<KeyValuePair<string, Material>>();
            Material bare = new Material(ours);
            bare.SetTexture("_MossTex", null);
            bare.SetFloat("_MossBlend", 0f);
            list.Add(new KeyValuePair<string, Material>("nomosstex", bare));
            return list;
        }
#endif
    }
}