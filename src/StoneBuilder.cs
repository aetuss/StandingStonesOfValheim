using System.Collections.Generic;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // Each stone is a Jötunn location in its land: a tall rune pillar made from the game's own vegvisir,
    // the god's rune glowing on it in the colour of its kind, a ring of small stones, a few things that
    // belong to the god, and a faint light at night. All of it is static (nothing to break or carry off):
    // the game builds it again from this prefab whenever the place is loaded.
    static class StoneBuilder
    {
        internal const string Group = "SSoV_Stones";

        static readonly string[] Pillars = { "Vegvisir_Eikthyr", "Vegvisir_GDKing", "RuneStone_Meadows" };
        const float PillarHeight = 3.8f;
        const float RingRadius = 3.4f;
        const int RingStones = 9;

        static GameObject root;
        static float faceDepth; // how far the pillar's faces are from its middle
        static Transform pillarTransform;
        static bool ownModel;   // the stone being built stands on its own model (its faces are the carving's)
        static System.Random random;

        internal static void RegisterLocations()
        {
            foreach (Stone stone in Stone.Placed())
            {
                try { Register(stone); }
                catch (System.Exception e) { Plugin.Log.LogError("Could not build " + stone.LocationName + ": " + e); }
            }
            StoneModels.Done();
        }

        static void Register(Stone stone)
        {
            root = ZoneManager.Instance.CreateLocationContainer(stone.LocationName);
            random = new System.Random(stone.Id.GetHashCode());

            Bounds b;
            GameObject pillar = StoneModels.Make(stone, root.transform);
            ownModel = pillar != null;
            if (ownModel) b = LocalBounds(pillar);
            else
            {
                pillar = Copy(Pillars);
                if (pillar == null)
                {
                    Plugin.Log.LogWarning("No pillar prefab found; " + stone.LocationName + " left out.");
                    return;
                }
                b = LocalBounds(pillar);
                if (b.size.y > 0.01f) pillar.transform.localScale = Vector3.one * (PillarHeight / b.size.y);
                b = LocalBounds(pillar);
                // Its faces look along z (the carvings and props are laid out that way).
                if (b.size.x < b.size.z)
                {
                    pillar.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    b = LocalBounds(pillar);
                }
                Move(pillar, b, new Vector3(0f, -0.35f, 0f));
                b = LocalBounds(pillar);
                Tint(pillar, stone.Glow);
            }
            Plugin.Debug(stone.LocationName + (ownModel ? " own model" : "") + " pillar size " + b.size.ToString("F2") + ", from " + b.min.ToString("F2"));
            pillar.AddComponent<StandingStone>().m_stoneId = stone.Id;
            Carvings(stone, b, pillar.transform);
            Light(stone, b);
            Ring();
            faceDepth = Mathf.Max(b.max.z, -b.min.z);
            pillarTransform = pillar.transform;
            Props(stone);
            Level();

            LocationConfig config = new LocationConfig();
            config.Biome = stone.Biome;
            config.BiomeArea = stone.Coast ? Heightmap.BiomeArea.Everything : Heightmap.BiomeArea.Median;
            config.Quantity = Plugin.CopiesPerStone.Value;
            config.Priotized = true;
            config.ExteriorRadius = 12f; // also how far around the ground must be fairly flat
            config.ClearArea = true;
            config.RandomRotation = true;
            config.MinTerrainDelta = 0f;
            config.MaxTerrainDelta = 2.5f;
            // Altitude is above the sea. The shore stone stands just above the waves; the swamp is low.
            config.MinAltitude = stone.Coast ? 0.6f : stone.Biome == Heightmap.Biome.Swamp ? 0.1f : 1f;
            config.MaxAltitude = stone.Coast ? 4f : 1000f;
            config.Group = Group;
            config.MinDistanceFromSimilar = Plugin.StoneSpacing.Value;
            root.AddComponent<Location>().m_applyRandomDamage = false;
            ZoneManager.Instance.AddCustomLocation(new CustomLocation(root, false, config));
            Plugin.Log.LogInfo("Registered location " + stone.LocationName + " (" + config.Quantity + " copies in " + stone.Biome + ")");
        }

        // The vegvisir's glow (its emissive runes, lights and particles) in the colour of the stone's kind.
        internal static void Tint(GameObject go, Color glow)
        {
            if (!Runes.CanDraw) return; // a server without a screen
            foreach (Renderer renderer in go.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is ParticleSystemRenderer) continue;
                Material[] materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material m = materials[i];
                    if (m == null) continue;
                    LogMaterial(renderer.name, m);
                    if (!m.HasProperty("_EmissionColor")) continue;
                    Color e = m.GetColor("_EmissionColor");
                    float strength = Mathf.Max(e.r, Mathf.Max(e.g, e.b));
                    if (strength < 0.01f) continue;
                    Material copy = new Material(m);
                    copy.name = m.name + "_SSoV";
                    copy.SetColor("_EmissionColor", glow * strength);
                    materials[i] = copy;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
            foreach (Light light in go.GetComponentsInChildren<Light>(true)) light.color = glow;
            foreach (ParticleSystem particles in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = particles.main;
                Color start = main.startColor.color;
                main.startColor = new Color(glow.r, glow.g, glow.b, start.a);
            }
        }

        static void LogMaterial(string renderer, Material m)
        {
            if (!Plugin.DebugLog.Value) return;
            string text = "  material " + m.name + " on " + renderer + " shader " + (m.shader != null ? m.shader.name : "?");
            if (m.HasProperty("_EmissionColor")) text += " emission " + m.GetColor("_EmissionColor");
            if (m.HasProperty("_Color")) text += " color " + m.GetColor("_Color");
            Plugin.Debug(text);
        }

        // The god's rune, glowing on both faces of the pillar, about two thirds of the way up. The faces
        // aren't flat, so each rune settles onto its face when the stone is loaded (RuneCarving).
        static void Carvings(Stone stone, Bounds b, Transform pillar)
        {
            Sprite sprite = Runes.Carving(stone);
            float size = Mathf.Min(1.1f, b.size.x * 0.4f);
            float height = b.min.y + b.size.y * 0.62f;
            if (ownModel) StoneModels.RuneAt(stone, out height, out size);
            for (int side = 0; side < 2; side++)
            {
                GameObject go = new GameObject("SSoV_Rune");
                go.transform.SetParent(root.transform, false);
                float z = side == 0 ? b.min.z - 0.04f : b.max.z + 0.04f;
                go.transform.localPosition = new Vector3(ownModel ? 0f : b.center.x, height, z);
                go.transform.localRotation = Quaternion.Euler(0f, side == 0 ? 0f : 180f, 0f);
                go.transform.localScale = Vector3.one * size;
                SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
                renderer.sprite = sprite;
                renderer.color = Color.white;
                go.AddComponent<RuneCarving>().m_pillar = pillar;
            }
        }

        // A faint light in the stone's colour that comes on at dusk.
        static void Light(Stone stone, Bounds b)
        {
            GameObject go = new GameObject("SSoV_NightLight");
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = new Vector3(0f, b.min.y + b.size.y * 0.55f, 0f);
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = stone.Glow;
            light.range = 9f;
            light.intensity = 0f;
            light.shadows = LightShadows.None;
            go.AddComponent<StoneGlow>();
        }

        // A ring of small stones around the pillar, each a little different.
        static void Ring()
        {
            for (int i = 0; i < RingStones; i++)
            {
                float deg = i * 360f / RingStones + Range(-8f, 8f);
                float rad = deg * Mathf.Deg2Rad;
                Vector3 at = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * (RingRadius + Range(-0.2f, 0.25f));
                GameObject rock = Copy(new[] { "Rock_3", "rock4_coast" });
                if (rock == null) return;
                rock.transform.localRotation = Quaternion.Euler(0f, Range(0f, 360f), 0f);
                Bounds b = LocalBounds(rock);
                float height = Range(0.55f, 0.9f);
                float width = Range(0.6f, 0.9f);
                rock.transform.localScale = new Vector3(width / Mathf.Max(b.size.x, 0.01f), height / Mathf.Max(b.size.y, 0.01f), width / Mathf.Max(b.size.z, 0.01f));
                b = LocalBounds(rock);
                Move(rock, b, at + Vector3.down * (0.3f * b.size.y));
            }
        }

        // What belongs to each god, inside the ring, in front of (side -1) or behind (side 1) the pillar's
        // faces: x along the face, d metres out from it. Weapons and shields lean on the front face.
        static void Props(Stone stone)
        {
            switch (stone.Id)
            {
                case "Tyr":
                    Leaning("ShieldWood", -0.45f, -1, 1.1f);
                    Leaning("SwordBronze", 0.35f, -1, 1.2f);
                    Lying("SpearFlint", 0.2f, 1.1f, 1, 100f, 1.8f);
                    break;
                case "Bragi":
                    Standing("fire_pit", 0f, 1.5f, -1, 0f, 1.3f);
                    Standing("Tankard", 1.2f, 1.2f, -1, 40f, 0.3f);
                    Standing("Tankard", -1.2f, 1.3f, -1, 160f, 0.3f);
                    break;
                case "Frigg":
                    Standing("piece_spinningwheel", -1f, 1.3f, -1, 20f, 1.5f);
                    Standing("Pickable_Flax_Wild", 1f, 0.9f, -1, 0f, 1f);
                    Standing("Pickable_Flax_Wild", 1.4f, 1.5f, -1, 80f, 1f);
                    break;
                case "Freyr":
                    Leaning("AxeBronze", 0.4f, -1, 1f);
                    Leaning("PickaxeAntler", -0.4f, -1, 1.1f);
                    Lying("FishingRod", 0.2f, 1.1f, 1, 80f, 1.8f);
                    Standing("Pickable_Barley_Wild", -1.2f, 1.3f, 1, 0f, 1f);
                    break;
                case "Ullr":
                    Leaning("Bow", 0.3f, -1, 1.4f);
                    Lying("ArrowWood", -0.9f, 1f, -1, 140f, 0.8f);
                    Lying("ArrowWood", -1.2f, 1.3f, -1, 120f, 0.8f);
                    Lying("TrophyDeer", 0.3f, 1.1f, 1, 200f, 0.8f);
                    break;
                case "Hel":
                    Standing("crypt_skeleton_laying", 0f, 1.3f, -1, 90f, 1.7f);
                    Standing("bone_stack", -1.2f, 1f, -1, 0f, 0.9f);
                    Lying("TrophyDraugr", 0.8f, 1f, 1, 160f, 0.7f);
                    break;
                case "Eir":
                    Standing("Pickable_Thistle", 1f, 0.9f, -1, 0f, 0.8f);
                    Standing("Pickable_Thistle", -1.1f, 1.1f, -1, 90f, 0.8f);
                    Standing("Pickable_Dandelion", 0.9f, 1f, 1, 0f, 0.6f);
                    Standing("Pickable_Dandelion", -0.8f, 1.2f, 1, 45f, 0.6f);
                    break;
                case "Skadi":
                    Leaning("SpearWolfFang", 0.4f, -1, 1.8f);
                    Lying("WolfPelt", -0.8f, 1f, -1, 120f, 0.9f);
                    Lying("BowHuntsman", 0.2f, 1.1f, 1, 70f, 1.5f); // (a wolf's head stood in the air there, its cut neck showing)
                    break;
                case "Heimdall":
                    Leaning("ShieldSilver", -0.45f, -1, 1.1f);
                    Leaning("SwordSilver", 0.35f, -1, 1.3f);
                    Standing("piece_groundtorch_wood", -1.4f, 1f, -1, 0f, 1.4f);
                    break;
                case "Thor":
                    Standing("StatueThor", -1.1f, 1.4f, -1, 180f, 1.4f);
                    Leaning("SledgeIron", 0.5f, -1, 1.5f);
                    break;
                case "Baldr":
                    Leaning("ShieldBlackmetal", 0f, -1, 1.1f);
                    Standing("Pickable_Dandelion", 1.1f, 1f, -1, 0f, 0.6f);
                    Standing("Pickable_Dandelion", -1.1f, 1.1f, -1, 60f, 0.6f);
                    break;
                case "Odin":
                    Leaning("StaffFireball", 0.4f, -1, 1.8f);
                    Leaning("StaffGreenRoots", -0.4f, -1, 1.8f);
                    Standing("Eitr", 0.2f, 1f, 1, 0f, 0.4f);
                    break;
                case "Freyja":
                    Lying("CapeFeather", 0f, 1.1f, -1, 20f, 1.4f);
                    Standing("Feathers", -1.1f, 1f, -1, 0f, 0.4f);
                    Standing("AmberPearl", 0.9f, 1f, 1, 0f, 0.3f);
                    break;
                case "Loki":
                    Leaning("ShieldFlametal", -0.45f, -1, 1.1f);
                    Leaning("KnifeSkollAndHati", 0.35f, -1, 1f);
                    Lying("KnifeBlackMetal", 0.3f, 1.1f, 1, 130f, 1.1f);
                    break;
                case "Vidarr":
                    Leaning("AxeJotunBane", 0.4f, -1, 1.4f);
                    Leaning("AxeBerzerkr", -0.4f, -1, 1.4f);
                    Lying("TrophyFenring", 0.2f, 1.1f, 1, 200f, 0.8f);
                    break;
                // The four gods of 1.2.0: the game's things at their own size (or a little bigger), so they
                // don't look like toys next to the pillar. Sizes below 0 are times the game's own size.
                case "Idun": // the keeper of the apples of youth: her garden of berry bushes
                    // Two in front and two behind, out at the sides: the rune and the pillar stay clear.
                    Prop(new[] { "BlueberryBush" }, -1.45f, 1.5f, -1, 0f, -1f, Rest.Pivot);
                    Prop(new[] { "RaspberryBush" }, 1.45f, 1.5f, -1, 70f, -1f, Rest.Pivot);
                    Prop(new[] { "CloudberryBush", "BlueberryBush" }, -1.3f, 1.4f, 1, 30f, -1.2f, Rest.Pivot);
                    Prop(new[] { "RaspberryBush" }, 1.4f, 1.5f, 1, 160f, -0.9f, Rest.Pivot);
                    break;
                case "Mimir": // the well of wisdom (a simmering cauldron), and the wise head
                    Prop(new[] { "piece_cauldron" }, -1.1f, 1.4f, -1, 20f, -1f, Rest.Pivot);
                    Prop(new[] { "giant_skull", "TrophySkeleton" }, 1.2f, 1.3f, -1, 200f, 1.4f, Rest.Bottom);
                    break;
                case "Hermod": // the messenger's road: a loaded cart resting on its shafts
                    Cart(0f, 1.6f, -1, 90f);
                    break;
                case "Sigyn": // the bowl she holds over Loki (at work), and the chains that bind him
                    Prop(new[] { "piece_MeadCauldron", "piece_cauldron" }, -0.9f, 1.4f, -1, 30f, -1f, Rest.Pivot);
                    Prop(new[] { "Chain" }, 0.9f, 1.1f, -1, 40f, 0.9f, Rest.Lying);
                    Prop(new[] { "Chain" }, 1.35f, 1.6f, -1, 150f, 0.7f, Rest.Lying);
                    break;
                case "Njord":
                    Lying("FishingRod", 0.9f, 1f, -1, 30f, 1.8f);
                    Lying("Fish1", -1f, 1f, -1, 120f, 0.6f);
                    Lying("TrophySerpent", 0.2f, 1.2f, 1, 200f, 1.2f);
                    break;
            }
        }
        // Paths and fields don't run through a stone ring: the ground inside is levelled and bare.
        static void Level()
        {
            GameObject go = new GameObject("SSoV_Level");
            go.transform.SetParent(root.transform, false);
            TerrainModifier modifier = go.AddComponent<TerrainModifier>();
            modifier.m_level = true;
            modifier.m_levelRadius = RingRadius + 1f;
            modifier.m_levelOffset = 0f;
            modifier.m_smooth = true;
            modifier.m_smoothRadius = RingRadius + 4f;
            modifier.m_smoothPower = 3f;
            modifier.m_paintCleared = true;
            modifier.m_paintRadius = RingRadius + 0.6f;
            modifier.m_paintType = TerrainModifier.PaintType.Dirt;
        }

        // How a prop rests on the ground. Pivot: as the game plants it, its origin on the ground (bushes and
        // building pieces: their foot goes a little into the soil). Bottom: its lowest point on the ground.
        // Lying: its thinnest side down, its lowest point on the ground.
        enum Rest { Pivot, Bottom, Lying }

        // A thing at the given size: size > 0 is its largest extent in metres, size < 0 is times the game's own
        // size. When the stone loads it settles onto the ground (SettleOnGround). Its distance steps (LODs)
        // are taken off: made smaller than the game made it, it would vanish a few steps away.
        static void Prop(string[] names, float x, float d, int side, float rotY, float size, Rest rest)
        {
            GameObject go = Copy(names, false);
            if (go == null) return;
            Working(go);
            Strip(go);
            NoLod(go);
            Quaternion turn = Quaternion.Euler(0f, rotY, 0f);
            if (rest == Rest.Lying) turn = turn * Quaternion.FromToRotation(Axis(Smallest(OwnBounds(go).size)), Vector3.up);
            go.transform.localRotation = turn;
            Bounds b = LocalBounds(go);
            float extent = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (extent > 0.01f) go.transform.localScale = go.transform.localScale * (size > 0f ? size / extent : -size);
            Place(go, x, side * (faceDepth + d), rest, size < 0f ? extent : 0f);
        }

        // Puts a prop down at (x, z) the way it rests, and has it settle onto the ground when the stone loads.
        static void Place(GameObject go, float x, float z, Rest rest, float ownSize)
        {
            Bounds b = LocalBounds(go);
            float sink = 0f;
            if (rest == Rest.Pivot)
            {
                Vector3 p = go.transform.localPosition;
                sink = 0.02f * b.size.y;
                go.transform.localPosition = new Vector3(p.x + x - b.center.x, -sink, p.z + z - b.center.z);
            }
            else Move(go, b, new Vector3(x, 0f, z));
            SettleOnGround settle = go.AddComponent<SettleOnGround>();
            settle.m_sink = sink;
            settle.m_byPivot = rest == Rest.Pivot;
            Plugin.Debug("  " + go.name + " " + rest + ", size " + b.size.ToString("F2") + (ownSize > 0f ? " (the game's own: " + ownSize.ToString("F2") + ")" : ""));
        }

        // A crafting station looks at work: its fire (the cauldron's simmering pot) and its in-use parts.
        static void Working(GameObject go)
        {
            CraftingStation station = go.GetComponent<CraftingStation>();
            if (station == null) return;
            if (station.m_haveFireObject != null) station.m_haveFireObject.SetActive(true);
            if (station.m_inUseObject != null) station.m_inUseObject.SetActive(true);
        }

        // Only the nearest LOD's renderers are kept, drawn at every distance.
        static void NoLod(GameObject go)
        {
            foreach (LODGroup group in go.GetComponentsInChildren<LODGroup>(true))
            {
                LOD[] lods = group.GetLODs();
                HashSet<Renderer> keep = new HashSet<Renderer>();
                if (lods.Length > 0)
                    foreach (Renderer r in lods[0].renderers) if (r != null) keep.Add(r);
                for (int i = 1; i < lods.Length; i++)
                    foreach (Renderer r in lods[i].renderers)
                        if (r != null && !keep.Contains(r)) r.enabled = false;
                Object.DestroyImmediate(group);
            }
        }

        // Hermod's cart at the game's own size, with its load, parked the way a cart left alone rests: tipped
        // forward on its wheels until its shafts lie on the ground. The tip angle is worked out from its parts:
        // the wheels are the lowest part, the shafts the part reaching furthest out on the side of the hitch.
        static void Cart(float x, float d, int side, float rotY)
        {
            GameObject go = Copy(new[] { "Cart" }, false);
            if (go == null) return;
            Vector3 hitch = Vector3.zero;
            bool haveHitch = false;
            Vagon vagon = go.GetComponent<Vagon>();
            if (vagon != null && vagon.m_attachPoint != null)
            {
                hitch = go.transform.InverseTransformPoint(vagon.m_attachPoint.position);
                haveHitch = true;
            }
            Strip(go);
            NoLod(go);
            Vector3 contact;
            float tilt = CartTilt(go, hitch, haveHitch, out contact);
            go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f) * Quaternion.Euler(tilt, 0f, 0f);
            // Put down by where its wheels touch the ground, not by its bounds: a tipped part's box reaches
            // lower than the part itself, and the cart stood that much in the air.
            Bounds b = LocalBounds(go);
            float wheelY = root.transform.InverseTransformPoint(go.transform.TransformPoint(contact)).y;
            Vector3 p = go.transform.localPosition;
            go.transform.localPosition = new Vector3(p.x + x - b.center.x, p.y - wheelY, p.z + side * (faceDepth + d) - b.center.z);
            SettleOnGround settle = go.AddComponent<SettleOnGround>();
            settle.m_byPivot = true;
            settle.m_sink = -go.transform.localPosition.y; // its origin stays this high over the ground
            Plugin.Debug("  Cart tipped " + tilt.ToString("F1") + " degrees, wheels touch at " + contact.ToString("F2"));
        }

        // A little more than the tips' boxes say, so the shaft tips go just into the ground rather than hang
        // over it.
        const float ShaftTips = 1.5f;

        // The tip angle, and where the wheels touch the ground (in the cart's own frame).
        static float CartTilt(GameObject go, Vector3 hitch, bool haveHitch, out Vector3 contact)
        {
            const float fallback = 14f;
            contact = Vector3.zero;
            // Each part's box corners, in the cart's own frame.
            List<Vector3[]> parts = new List<Vector3[]>();
            float low = float.MaxValue;
            int wheel = -1;
            foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || !ActiveBelow(filter.transform, go.transform)) continue;
                Renderer renderer = filter.GetComponent<Renderer>();
                if (renderer == null || !renderer.enabled) continue;
                Bounds mb = filter.sharedMesh.bounds;
                Vector3[] corners = new Vector3[8];
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    corners[i] = go.transform.InverseTransformPoint(filter.transform.TransformPoint(c));
                    if (corners[i].y < low) { low = corners[i].y; wheel = parts.Count; }
                }
                parts.Add(corners);
            }
            float guess = haveHitch && hitch.z < 0f ? -fallback : fallback;
            if (wheel < 0) return guess;
            Bounds wb = new Bounds(parts[wheel][0], Vector3.zero);
            foreach (Vector3 c in parts[wheel]) wb.Encapsulate(c);
            contact = new Vector3(wb.center.x, low, wb.center.z);
            if (wb.size.z > 1.5f) return guess; // the lowest part isn't a wheel
            float axle = wb.center.z;
            // The hitch side: where the attach point is, else the side reaching furthest.
            float reachPlus = 0f, reachMinus = 0f;
            foreach (Vector3[] corners in parts)
                foreach (Vector3 c in corners) { reachPlus = Mathf.Max(reachPlus, c.z - axle); reachMinus = Mathf.Max(reachMinus, axle - c.z); }
            float s = haveHitch && Mathf.Abs(hitch.z - axle) > 0.3f ? Mathf.Sign(hitch.z - axle) : reachPlus >= reachMinus ? 1f : -1f;
            // Tipped towards that side, the first corner beyond the wheel to touch the ground.
            float best = 90f;
            float clear = wb.size.y * 0.5f + 0.1f;
            for (int p = 0; p < parts.Count; p++)
            {
                if (p == wheel) continue;
                foreach (Vector3 c in parts[p])
                {
                    float out_ = s * (c.z - axle);
                    if (out_ < clear) continue;
                    best = Mathf.Min(best, Mathf.Atan2(c.y - low, out_) * Mathf.Rad2Deg);
                }
            }
            if (best < 3f || best > 35f) return (fallback + ShaftTips) * s;
            // A turn about x by a positive angle lowers +z.
            return (best + ShaftTips) * s;
        }

        // An item lying flat on the ground, its thinnest side down, at most maxSize across.
        static void Lying(string name, float x, float d, int side, float rotY, float maxSize)
        {
            GameObject go = Copy(new[] { name });
            if (go == null) return;
            Bounds own = OwnBounds(go);
            go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f) * Quaternion.FromToRotation(Axis(Smallest(own.size)), Vector3.up);
            Shrink(go, maxSize);
            Bounds b = LocalBounds(go);
            Move(go, b, new Vector3(x, 0.02f, side * (faceDepth + d))); // on the ground, not in it: thin things vanish in grass and ash
            Drop(go);
            Plugin.Debug("  " + name + " lying, size " + b.size.ToString("F2"));
        }
        // A weapon or shield laid on the ground, a shield with its face up (the side away from the hand).
        static void Laid(string name, float x, float d, int side, float rotY, float maxSize)
        {
            GameObject go = Copy(new[] { name });
            if (go == null) return;
            Bounds own = OwnBounds(go);
            int thin = Smallest(own.size);
            Transform attach = FindChild(go.transform, "attach");
            Vector3 up = Axis(thin);
            if (attach != null && (go.transform.InverseTransformPoint(attach.position) - own.center)[thin] > 0f) up = -up;
            go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f) * Quaternion.FromToRotation(up, Vector3.up);
            Shrink(go, maxSize);
            Bounds b = LocalBounds(go);
            Move(go, b, new Vector3(x, 0.01f, side * (faceDepth + d)));
            Drop(go);
            Plugin.Debug("  " + name + " laid down, size " + b.size.ToString("F2"));
        }

        static void Standing(string name, float x, float d, int side, float rotY, float maxSize)
        {
            GameObject go = Copy(new[] { name });
            if (go == null) return;
            go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
            Shrink(go, maxSize);
            Bounds b = LocalBounds(go);
            Move(go, b, new Vector3(x, -0.02f * b.size.y, side * (faceDepth + d)));
        }

        // A weapon or shield leant against the pillar's face (side -1 front, 1 back), the way one stands a
        // sword and shield against a wall: upright, tipped a little towards the stone, a weapon's grip up and
        // a shield's face out. Which end is the grip and which side the face comes from the item's "attach"
        // point (where the hand holds it). When the stone loads, LeanOnStone moves it up to the face.
        static void Leaning(string name, float x, int side, float maxSize)
        {
            // A carved face stays clear: there they are laid down before it, as offerings are.
            if (ownModel) { Laid(name, x * 1.7f, 0.85f, side, x < 0f ? 25f : -35f, maxSize); return; }
            GameObject go = Copy(new[] { name });
            if (go == null) return;
            Bounds own = OwnBounds(go);
            Transform attach = FindChild(go.transform, "attach");
            Vector3 grip = attach != null ? go.transform.InverseTransformPoint(attach.position) - own.center : Vector3.zero;
            Vector3 size = own.size;
            int thin = Smallest(size), longest = Largest(size);
            bool shield = size[thin] < 0.35f * size[3 - thin - longest] && size[longest] < 2f * size[3 - thin - longest];
            Vector3 up = Axis(longest);
            Vector3 facing = Axis(thin);
            if (shield)
            {
                // The face is the side away from the arm; it looks out from the stone.
                if (grip[thin] > 0f) facing = -facing; // facing now points out of the face
                facing = side < 0 ? -facing : facing;  // what ends up looking along +z
            }
            else if (grip[longest] < 0f) up = -up;     // the grip end goes up
            Quaternion stand = Quaternion.Inverse(Quaternion.LookRotation(facing, up));
            float tilt = shield ? 12f : 9f;
            go.transform.localRotation = Quaternion.Euler(-side * tilt, 0f, 0f) * stand;
            Shrink(go, maxSize);
            Bounds b = LocalBounds(go);
            Move(go, b, new Vector3(x, -0.02f, side * (faceDepth + b.size.z * 0.5f)));
            LeanOnStone lean = go.AddComponent<LeanOnStone>();
            lean.m_pillar = pillarTransform;
            lean.m_side = side;
            Plugin.Debug("  " + name + " leaning (" + (shield ? "shield" : "weapon") + ", grip " + (attach != null ? grip.ToString("F2") : "none") + "), size " + b.size.ToString("F2"));
        }

        // Bounds of an item's meshes in its own (unturned) frame.
        static Bounds OwnBounds(GameObject go)
        {
            bool any = false;
            Bounds result = new Bounds();
            foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || !ActiveBelow(filter.transform, go.transform)) continue;
                Bounds mb = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = go.transform.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (!any) { result = new Bounds(p, Vector3.zero); any = true; }
                    else result.Encapsulate(p);
                }
            }
            return result;
        }

        static int Smallest(Vector3 v) { return v.x <= v.y && v.x <= v.z ? 0 : v.y <= v.z ? 1 : 2; }
        static int Largest(Vector3 v) { return v.x >= v.y && v.x >= v.z ? 0 : v.y >= v.z ? 1 : 2; }
        static Vector3 Axis(int i) { return i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward; }

        static Transform FindChild(Transform t, string name)
        {
            foreach (Transform child in t.GetComponentsInChildren<Transform>(true))
                if (child.name == name) return child;
            return null;
        }
        static void Shrink(GameObject go, float maxSize)
        {
            Bounds b = LocalBounds(go);
            float extent = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (extent > maxSize && extent > 0.01f) go.transform.localScale = go.transform.localScale * (maxSize / extent);
        }

        // A copy of the first of the candidates that exists, with every script and rigidbody taken off:
        // a static mesh with its collider. Made inside the inactive location container, so no script on it
        // ever wakes up.
        static GameObject Copy(string[] candidates, bool strip = true)
        {
            foreach (string name in candidates)
            {
                GameObject prefab = PrefabManager.Instance.GetPrefab(name);
                if (prefab == null) continue;
                GameObject go = Object.Instantiate(prefab, root.transform, false);
                go.name = prefab.name;
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                if (strip) Strip(go);
                return go;
            }
            Plugin.Debug("None of " + string.Join(", ", candidates) + " found");
            return null;
        }

        static void Strip(GameObject go)
        {
            bool item = go.GetComponent<ItemDrop>() != null;
            for (int pass = 0; pass < 4; pass++)
            {
                MonoBehaviour[] scripts = go.GetComponentsInChildren<MonoBehaviour>(true);
                if (scripts.Length == 0) break;
                for (int i = scripts.Length - 1; i >= 0; i--) Object.DestroyImmediate(scripts[i]);
            }
            // Joints first: a rigidbody held by one (the cart's) can't be taken off, and would leave it moving.
            foreach (Joint joint in go.GetComponentsInChildren<Joint>(true)) Object.DestroyImmediate(joint);
            foreach (Rigidbody body in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(body);
            if (!item) return;
            // Items shine to show they can be picked up; decoration shouldn't. The glint is a particle
            // system on the item itself: silence it for good.
            foreach (ParticleSystem shine in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (shine.gameObject != go) { shine.gameObject.SetActive(false); continue; }
                ParticleSystem.MainModule main = shine.main;
                main.playOnAwake = false;
                ParticleSystem.EmissionModule emission = shine.emission;
                emission.enabled = false;
                ParticleSystemRenderer drawn = shine.GetComponent<ParticleSystemRenderer>();
                if (drawn != null) drawn.enabled = false;
            }
        }

        // A turned thing's box reaches lower than the thing itself, so put down by its box it hangs in the air (the wolf's
        // head behind Skadi's stone): lowered by the difference, where its mesh can be read.
        static void Drop(GameObject go)
        {
            float box = float.MaxValue, real = float.MaxValue;
            foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || !ActiveBelow(filter.transform, go.transform)) continue;
                if (!mesh.isReadable) { Plugin.Debug("  " + go.name + "'s mesh can't be read; it stays on its box"); return; }
                Bounds mb = mesh.bounds;
                for (int i = 0; i < 8; i++)
                    box = Mathf.Min(box, root.transform.InverseTransformPoint(filter.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)))).y);
                foreach (Vector3 v in mesh.vertices) real = Mathf.Min(real, root.transform.InverseTransformPoint(filter.transform.TransformPoint(v)).y);
            }
            if (real == float.MaxValue || real <= box) return;
            go.transform.localPosition += Vector3.up * (box - real);
            Plugin.Debug("  " + go.name + " lowered " + (real - box).ToString("F2") + " m onto the ground");
        }

        // Puts the bottom centre of b at pos.
        static void Move(GameObject go, Bounds b, Vector3 pos)
        {
            Vector3 p = go.transform.localPosition;
            go.transform.localPosition = new Vector3(p.x + pos.x - b.center.x, p.y + pos.y - b.min.y, p.z + pos.z - b.center.z);
        }

        // Bounds in the location's space of the meshes that would be visible (Renderer.bounds is empty
        // while the location container is inactive).
        static Bounds LocalBounds(GameObject go)
        {
            bool any = false;
            Bounds result = new Bounds();
            foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || !ActiveBelow(filter.transform, go.transform)) continue;
                Bounds mb = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = root.transform.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (!any) { result = new Bounds(p, Vector3.zero); any = true; }
                    else result.Encapsulate(p);
                }
            }
            return result;
        }

        // Whether t and its parents up to top are active (LOD copies and switched-off parts aren't).
        static bool ActiveBelow(Transform t, Transform top)
        {
            for (Transform c = t; c != null && c != top; c = c.parent)
                if (!c.gameObject.activeSelf) return false;
            return top.gameObject.activeSelf;
        }

        static float Range(float min, float max)
        {
            return min + (float)random.NextDouble() * (max - min);
        }
    }

    // A rune carving settles onto the pillar's face when the stone is loaded: the face isn't flat, so it
    // looks for the face with a ray from in front and sits just on it, turned the way the face is.
    class RuneCarving : MonoBehaviour
    {
        public Transform m_pillar;

        // The stone answers (chosen, found): the rune swells and a ring of its glow spreads from it, for a
        // moment. Up on the pillar's face, above the player's head, so nothing hides it.
        Vector3 baseScale;
        bool haveBase;
        GameObject ring;

        internal void Flare()
        {
            // A flare cut short by the next one: its size and ring are put right first.
            StopAllCoroutines();
            if (!haveBase)
            {
                baseScale = transform.localScale;
                haveBase = true;
            }
            transform.localScale = baseScale;
            if (ring != null) Destroy(ring);
            StartCoroutine(Flaring());
        }

        System.Collections.IEnumerator Flaring()
        {
            SpriteRenderer rune = GetComponent<SpriteRenderer>();
            if (rune == null) yield break;
            Vector3 size = baseScale;
            ring = new GameObject("SSoV_RuneFlare");
            ring.transform.SetParent(transform, false);
            ring.transform.localPosition = new Vector3(0f, 0f, -0.01f);
            SpriteRenderer glow = ring.AddComponent<SpriteRenderer>();
            glow.sprite = rune.sprite;
            glow.sortingOrder = rune.sortingOrder + 1;
            const float time = 1.4f;
            for (float t = 0f; t < time; t += Time.deltaTime)
            {
                float k = t / time;
                transform.localScale = size * (1f + 0.4f * Mathf.Sin(k * Mathf.PI)); // swells and settles
                ring.transform.localScale = Vector3.one * (1f + 1.6f * k);            // the ring spreads...
                glow.color = new Color(1f, 1f, 1f, 0.9f * (1f - k));                   // ...and fades
                yield return null;
            }
            transform.localScale = size;
            Destroy(ring);
        }

        void Start()
        {
            if (m_pillar == null) return;
            Vector3 inward = transform.forward;
            Ray ray = new Ray(transform.position - inward * 1.5f, inward);
            bool found = false;
            RaycastHit best = new RaycastHit();
            foreach (Collider collider in m_pillar.GetComponentsInChildren<Collider>())
            {
                RaycastHit hit;
                if (!collider.enabled || !collider.Raycast(ray, out hit, 4f)) continue;
                if (!found || hit.distance < best.distance) best = hit;
                found = true;
            }
            if (!found) return;
            transform.position = best.point + best.normal * 0.03f;
            transform.rotation = Quaternion.LookRotation(-best.normal, Vector3.up);
        }
    }

    // A weapon or shield leant on the pillar: when the stone loads it moves straight towards the face until
    // its nearest point (its top, as it leans) just touches the stone. The face isn't flat, so this can only
    // be worked out against the real collider.
    class LeanOnStone : MonoBehaviour
    {
        public Transform m_pillar;
        public int m_side;

        void Start()
        {
            Transform root = transform.parent;
            if (root == null || m_pillar == null) return;
            Vector3 wallward = root.TransformDirection(new Vector3(0f, 0f, -m_side)).normalized;
            Collider[] stone = m_pillar.GetComponentsInChildren<Collider>();
            const float back = 2.5f;
            // How far it can move: the smallest gap between any corner of its meshes and the stone ahead.
            float move = float.MaxValue;
            foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                Bounds mb = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 p = filter.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    Ray ray = new Ray(p - wallward * back, wallward);
                    foreach (Collider collider in stone)
                    {
                        RaycastHit hit;
                        if (collider.enabled && collider.Raycast(ray, out hit, back + 3f)) move = Mathf.Min(move, hit.distance - back);
                    }
                }
            }
            if (move == float.MaxValue) return;
            transform.position += wallward * (move - 0.02f);
        }
    }

    // A prop set down on the ground when the stone loads, once the levelled ground is in place: its origin
    // (m_byPivot, as the game plants bushes and building pieces) or else its lowest visible point is put on
    // the ground, m_sink lower.
    class SettleOnGround : MonoBehaviour
    {
        public float m_sink;
        public bool m_byPivot;

        System.Collections.IEnumerator Start()
        {
            yield return new WaitForSeconds(1.5f);
            RaycastHit ground;
            int mask = LayerMask.GetMask("terrain");
            if (m_byPivot)
            {
                if (Physics.Raycast(transform.position + Vector3.up * 5f, Vector3.down, out ground, 15f, mask))
                    transform.position += Vector3.up * (ground.point.y - m_sink - transform.position.y);
                yield break;
            }
            Bounds b = new Bounds();
            bool any = false;
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || renderer is ParticleSystemRenderer) continue;
                if (!any) { b = renderer.bounds; any = true; }
                else b.Encapsulate(renderer.bounds);
            }
            if (!any) yield break;
            Vector3 from = new Vector3(b.center.x, b.max.y + 5f, b.center.z);
            if (Physics.Raycast(from, Vector3.down, out ground, b.size.y + 15f, mask))
                transform.position += Vector3.up * (ground.point.y - m_sink - b.min.y);
        }
    }

    // The stone's light: off by day, fading in at dusk.
    class StoneGlow : MonoBehaviour
    {
        Light lamp;
        const float NightIntensity = 0.9f;

        void Awake()
        {
            lamp = GetComponent<Light>();
        }

        float flareUntil;

        // A burst of the stone's light (chosen, found), day or night, fading back in a moment.
        internal void Flare()
        {
            if (lamp == null) return;
            lamp.intensity = 4f;
            lamp.enabled = true;
            flareUntil = Time.time + 1.5f;
        }

        void Update()
        {
            if (lamp == null) return;
            float target = EnvMan.IsNight() ? NightIntensity : 0f;
            float speed = Time.time < flareUntil ? 2.5f : 0.3f;
            lamp.intensity = Mathf.MoveTowards(lamp.intensity, target, Time.deltaTime * speed);
            lamp.enabled = lamp.intensity > 0.01f;
        }
    }

    // A stone answering the player: its runes flare and its light bursts (see RuneCarving, StoneGlow).
    static class StoneFlare
    {
        internal static void At(Transform pillar)
        {
            Transform root = pillar != null ? pillar.parent : null;
            if (root == null) return;
            foreach (RuneCarving rune in root.GetComponentsInChildren<RuneCarving>()) rune.Flare();
            foreach (StoneGlow light in root.GetComponentsInChildren<StoneGlow>()) light.Flare();
        }
    }
}
