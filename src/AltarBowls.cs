using System.Collections.Generic;
using Jotunn.Managers;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // The altar's two bowls, one for each stone that can be chosen: empty until a stone is bound to it, then each
    // holds something of its god (the first slot's in the left bowl, the second slot's in the right). They're the
    // character's own, as the binding is: every player sees their own stones' things in them.
    class AltarBowls : MonoBehaviour
    {
        // Where the bowls are in the altar's model (models\altar.py says so when it's made): left is left for one
        // standing at its front.
        const float Across = 0.331f, Rim = 1.112f, Deep = 0.125f, Radius = 0.26f;

        string shown = "";
        const float Seen = 70f, Gone = 76f; // from this far the things in it are a few pixels, down behind its rim
        float next, fresh;
        int read = -1;
        Player whose;
        bool hidden;
        ZNetView view;
        readonly GameObject[] filled = new GameObject[2];

        void Awake() { view = GetComponent<ZNetView>(); }

        void Update()
        {
            if (Time.time < next) return;
            next = Time.time + 0.5f;
            Player player = Player.m_localPlayer;
            // (not on the hammer's ghost, nor for no one)
            if (player == null || view == null || view.GetZDO() == null || !Runes.CanDraw) return;
            float far = FarAway.From(transform.position);
            if (hidden ? far > Seen : far > Gone)
            {
                Hide(true);
                return;
            }
            Hide(false);
            // Only when the character's stones changed (or now and then, for a changed setting).
            if (read == StoneData.Changes && whose == player && Time.time < fresh) return;
            read = StoneData.Changes;
            whose = player;
            fresh = Time.time + 10f;
            Stone first, second;
            Of(player, out first, out second);
            Show(first, second);
        }

        void Hide(bool hide)
        {
            if (hide == hidden) return;
            hidden = hide;
            foreach (GameObject bowl in filled) if (bowl != null) bowl.SetActive(!hide);
        }

        // Whose things are in the bowls: the chosen stones', if they're bound here. A stone bound and not chosen yet
        // is in the first bowl while no bound one is chosen, so the bowl fills as soon as the offering is given.
        internal static void Of(Player player, out Stone first, out Stone second)
        {
            List<string> bound = StoneData.Bound(player);
            first = StoneData.Active(player);
            second = SecondSlot.Working(player);
            if (second != null && !bound.Contains(second.Id)) second = null;
            if (first != null && !bound.Contains(first.Id)) first = null;
            if (StoneData.LetGo(player)) return; // (nothing chosen, and the player's own wish)
            for (int i = bound.Count - 1; first == null && i >= 0; i--)
                if (second == null || second.Id != bound[i]) first = Stone.Find(bound[i]);
        }

        internal void Show(Stone first, Stone second)
        {
            string now = (first != null ? first.Id : "") + "/" + (second != null ? second.Id : "");
            if (now == shown) return;
            shown = now;
            for (int i = 0; i < 2; i++)
            {
                if (filled[i] != null) Destroy(filled[i]);
                Stone stone = i == 0 ? first : second;
                filled[i] = stone != null ? Fill(stone, transform, new Vector3(i == 0 ? Across : -Across, 0f, 0f)) : null;
            }
        }

        // ---- what lies in a bowl ----

        static System.Random random;

        static float Range(float min, float max) { return min + (float)random.NextDouble() * (max - min); }

        // The bowl's inside at r from its middle, over the altar's foot.
        static float Floor(float r) { return Rim - Deep * (1f - Mathf.Pow(Mathf.Clamp01(r / Radius), 2.6f)); }

        internal static GameObject Fill(Stone stone, Transform altar, Vector3 at)
        {
            random = new System.Random(stone.Id.Length * 7919 + stone.Id[0]);
            GameObject bowl = new GameObject("SSoV_Bowl_" + stone.Id);
            bowl.transform.SetParent(altar, false);
            bowl.transform.localPosition = at;
            Transform t = bowl.transform;
            switch (stone.Id)
            {
                case "Tyr": Heap(t, 16, 0.17f, 6, "WolfFang"); break;
                case "Bragi": Heap(t, 1, 0.42f, 1, "TankardOdin|Tankard"); break;
                case "Frigg": Heap(t, 7, 0.34f, 4, "Flax"); break;
                case "Njord": Heap(t, 4, 0.40f, 2, "Fish1"); break;
                case "Freyr": Heap(t, 8, 0.40f, 4, "Barley"); break;
                case "Ullr": Heap(t, 12, 0.48f, 3, "ArrowWood"); break;
                case "Idun": Heap(t, 7, 0.17f, 7, "Raspberry", "Blueberries"); break;
                case "Eir": Heap(t, 14, 0.27f, 6, "Thistle"); break;
                case "Hel": Heap(t, 4, 0.26f, 4, "BoneFragments"); Upright(t, 180f, 0.02f, 0.27f, "TrophySkeleton"); break;
                case "Mimir": Water(t); break;
                case "Skadi": Heap(t, 6, 0.20f, 5, "FreezeGland"); break;
                case "Heimdall": Heap(t, 8, 0.24f, 5, "Crystal"); break;
                case "Thor": Heap(t, 4, 0.24f, 4, "Thunderstone"); break;
                case "Baldr": Heap(t, 14, 0.22f, 7, "Dandelion"); break;
                case "Hermod": Heap(t, 6, 0.25f, 5, "Coins"); Gild(bowl); break;
                case "Vidarr": Heap(t, 7, 0.30f, 4, "LeatherScraps"); break;
                case "Odin": Heap(t, 2, 0.30f, 2, "Feathers"); Upright(t, 180f, 0f, 0.40f, "HelmetOdin"); break;
                case "Freyja": Heap(t, 11, 0.14f, 6, "Amber", "AmberPearl", "Ruby"); break;
                case "Loki": Heap(t, 2, 0.44f, 1, "KnifeBlackMetal", "KnifeCopper"); break;
                case "Sigyn": Heap(t, 3, 0.42f, 1, "Chain"); break;
            }
            foreach (Transform child in bowl.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = altar.gameObject.layer;
            return bowl;
        }

        // n things (of each kind in turn; | between names: the first the game has), size metres long each, lying across each other in layers of so many, from the bowl's bottom up.
        static void Heap(Transform bowl, int n, float size, int layer, params string[] kinds)
        {
            float bed = 0f; // what lies there already
            foreach (Transform child in bowl) bed = Mathf.Max(bed, child.localPosition.y - Floor(0f));
            for (int i = 0; i < n; i++)
            {
                GameObject go = Still.Copy(kinds[i % kinds.Length].Split('|'), bowl);
                if (go == null) continue;
                Bounds own = Still.Bounds(go, go.transform);
                float scale = size / Mathf.Max(0.01f, Mathf.Max(own.size.x, Mathf.Max(own.size.y, own.size.z)));
                int thin = own.size.x <= own.size.y && own.size.x <= own.size.z ? 0 : own.size.y <= own.size.z ? 1 : 2;
                Vector3 axis = thin == 0 ? Vector3.right : thin == 1 ? Vector3.up : Vector3.forward;
                float thick = own.size[thin] * scale;
                int inLayer = i % layer, up = i / layer, count = Mathf.Min(layer, n - up * layer);
                // Long things lie near the middle, small ones reach out to the rim.
                float reach = Mathf.Max(0f, 0.22f - size * 0.42f) * (1f - 0.25f * up);
                float turn = (inLayer + 0.5f * (up % 2)) / Mathf.Max(1, count) * Mathf.PI * 2f + Range(-0.3f, 0.3f);
                float r = count == 1 ? 0f : reach * Range(0.8f, 1.1f);
                Vector3 out_ = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
                // It rests on the hollow's wall at both its ends, higher the longer it is.
                float rest = Floor(Mathf.Min(Radius * 0.97f, Mathf.Max(r, size * 0.40f)));
                go.transform.localScale = Vector3.one * scale;
                go.transform.localRotation = Quaternion.AngleAxis((size > 0.35f ? Range(0f, 3f) : Range(4f, 14f)), Vector3.Cross(out_, Vector3.up)) * Quaternion.Euler(0f, 40f + 67f * i + Range(-12f, 12f), 0f) * Quaternion.FromToRotation(axis, Vector3.up);
                Vector3 middle = go.transform.localRotation * (own.center * scale);
                go.transform.localPosition = out_ * r + Vector3.up * (Mathf.Max(rest, Floor(0f) + bed) + thick * (0.45f + 0.7f * up)) - middle;
            }
        }

        // One thing standing as the game stands it, its foot in the bowl.
        static void Upright(Transform bowl, float turn, float sink, float size, params string[] names)
        {
            GameObject go = Still.Copy(names, bowl);
            if (go == null) return;
            Bounds own = Still.Bounds(go, go.transform);
            float scale = size / Mathf.Max(0.01f, Mathf.Max(own.size.x, Mathf.Max(own.size.y, own.size.z)));
            go.transform.localScale = Vector3.one * scale;
            go.transform.localRotation = Quaternion.Euler(0f, turn, 0f);
            Vector3 foot = go.transform.localRotation * (new Vector3(own.center.x, own.min.y, own.center.z) * scale);
            go.transform.localPosition = Vector3.up * (Floor(0f) + 0.02f - sink) - foot;
        }

        static readonly Dictionary<Material, Material> gilt = new Dictionary<Material, Material>();

        // The game's coins mirror what's around them, and out in the green they looked like moss: gold here.
        static void Gild(GameObject bowl)
        {
            foreach (MeshRenderer r in bowl.GetComponentsInChildren<MeshRenderer>())
            {
                Material own = r.sharedMaterial, gold;
                if (own == null) continue;
                if (!gilt.TryGetValue(own, out gold) || gold == null)
                {
                    gold = new Material(own);
                    gold.name = own.name + "_SSoV";
                    if (gold.HasProperty("_Metallic")) gold.SetFloat("_Metallic", 0.5f);
                    if (gold.HasProperty("_Color")) gold.SetColor("_Color", new Color(0.80f, 0.47f, 0.10f));
                    gilt[own] = gold;
                }
                r.sharedMaterial = gold;
            }
        }

        static Mesh disc;
        static Material water;

        // Mimir's well: still, dark water nearly up to the rim.
        static void Water(Transform bowl)
        {
            if (disc == null)
            {
                const int n = 40;
                Vector3[] v = new Vector3[n + 1];
                Vector3[] up = new Vector3[n + 1];
                Vector2[] uv = new Vector2[n + 1];
                int[] f = new int[n * 3];
                up[0] = Vector3.up;
                uv[0] = new Vector2(0.5f, 0.5f);
                for (int i = 0; i < n; i++)
                {
                    float a = i * Mathf.PI * 2f / n;
                    v[i + 1] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    up[i + 1] = Vector3.up;
                    uv[i + 1] = new Vector2(0.5f + 0.5f * v[i + 1].x, 0.5f + 0.5f * v[i + 1].z);
                    f[i * 3] = 0;
                    f[i * 3 + 1] = (i + 1) % n + 1;
                    f[i * 3 + 2] = i + 1;
                }
                disc = new Mesh();
                disc.name = "SSoV_water";
                disc.vertices = v;
                disc.normals = up;
                disc.uv = uv;
                disc.triangles = f;
            }
            if (water == null) water = StoneModels.Water();
            GameObject go = new GameObject("water");
            go.transform.SetParent(bowl, false);
            go.transform.localPosition = Vector3.up * (Rim - 0.05f);
            go.transform.localScale = new Vector3(Radius * 0.84f, 1f, Radius * 0.84f);
            go.AddComponent<MeshFilter>().sharedMesh = disc;
            go.AddComponent<MeshRenderer>().sharedMaterial = water;
        }
    }

    // A still picture of one of the game's things: its visible meshes alone, without scripts, colliders or anything
    // the game would save or let be picked up.
    static class Still
    {
        internal static GameObject Copy(string[] names, Transform parent)
        {
            foreach (string name in names)
            {
                GameObject prefab = PrefabManager.Instance.GetPrefab(name);
                if (prefab == null) continue;
                HashSet<Renderer> far = new HashSet<Renderer>();
                foreach (LODGroup group in prefab.GetComponentsInChildren<LODGroup>(true))
                {
                    LOD[] lods = group.GetLODs();
                    for (int i = 1; i < lods.Length; i++) foreach (Renderer r in lods[i].renderers) far.Add(r);
                    if (lods.Length > 0) foreach (Renderer r in lods[0].renderers) far.Remove(r);
                }
                GameObject go = new GameObject(name);
                go.transform.SetParent(parent, false);
                Transform from = prefab.transform;
                foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r.enabled || far.Contains(r) || !Seen(r.transform, from)) continue;
                    MeshFilter filter = r.GetComponent<MeshFilter>();
                    SkinnedMeshRenderer skin = r as SkinnedMeshRenderer;
                    Mesh mesh = skin != null ? skin.sharedMesh : r is MeshRenderer && filter != null ? filter.sharedMesh : null;
                    if (mesh == null) continue;
                    GameObject part = new GameObject(r.name);
                    part.transform.SetParent(go.transform, false);
                    part.transform.localPosition = from.InverseTransformPoint(r.transform.position);
                    part.transform.localRotation = Quaternion.Inverse(from.rotation) * r.transform.rotation;
                    Vector3 a = r.transform.lossyScale, b = from.lossyScale;
                    part.transform.localScale = new Vector3(a.x / b.x, a.y / b.y, a.z / b.z);
                    part.AddComponent<MeshFilter>().sharedMesh = mesh;
                    part.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
                }
                return go;
            }
            Plugin.Debug("None of " + string.Join(", ", names) + " found");
            return null;
        }

        static bool Seen(Transform t, Transform top)
        {
            for (Transform c = t; c != null && c != top; c = c.parent) if (!c.gameObject.activeSelf) return false;
            return true;
        }

        // Its meshes' bounds in space's coordinates; from the meshes' own points where they can be read.
        internal static Bounds Bounds(GameObject go, Transform space)
        {
            bool any = false;
            Bounds result = new Bounds();
            foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null) continue;
                foreach (Vector3 v in Points(mesh))
                {
                    Vector3 p = space.InverseTransformPoint(filter.transform.TransformPoint(v));
                    if (!any) { result = new Bounds(p, Vector3.zero); any = true; }
                    else result.Encapsulate(p);
                }
            }
            return result;
        }

        internal static Vector3[] Points(Mesh mesh)
        {
            if (mesh.isReadable) return mesh.vertices;
            Bounds b = mesh.bounds;
            Vector3[] corners = new Vector3[8];
            for (int i = 0; i < 8; i++) corners[i] = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            return corners;
        }
    }
}
