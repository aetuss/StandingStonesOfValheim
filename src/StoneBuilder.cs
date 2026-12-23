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
        const int RingStones = 8;

        static GameObject root;
        static float faceDepth; // how far the pillar's faces are from its middle
        static float halfWidth; // ... and its sides
        static bool deep;       // it stands in snow or ash
        static readonly List<Bounds> taken = new List<Bounds>(); // where the stone's things are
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
            faceDepth = Mathf.Max(b.max.z, -b.min.z);
            halfWidth = Mathf.Max(b.max.x, -b.min.x);
            taken.Clear();
            deep = stone.Biome == Heightmap.Biome.Mountain || stone.Biome == Heightmap.Biome.AshLands;
            Props(stone);
            Ring(stone);
            GameObject things = new GameObject("SSoV_Things");
            things.transform.SetParent(root.transform, false);
            things.AddComponent<StoneThings>();
            Level(stone);

            LocationConfig config = new LocationConfig();
            config.Biome = stone.Biome;
            config.BiomeArea = stone.Coast ? Heightmap.BiomeArea.Everything : Heightmap.BiomeArea.Median;
            config.Quantity = Plugin.CopiesPerStone.Value;
            config.Priotized = true;
            config.ExteriorRadius = 12f; // also how far around the ground must be fairly flat
            config.ClearArea = true;
            config.RandomRotation = true;
            config.MinTerrainDelta = 0f;
            config.MaxTerrainDelta = ExistingWorlds.MaxSlope(stone);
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

        // A faint light in the stone's colour before each face, so the carving is read at night too; by day it's only
        // enough to lift a face that lies in the shade out of the game's deep blue.
        static void Light(Stone stone, Bounds b)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject go = new GameObject("SSoV_NightLight");
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = new Vector3(0f, 2.1f, (side < 0 ? b.min.z : b.max.z) + side * 1.5f);
                Light light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = stone.Glow;
                light.range = 5f;
                light.intensity = 0f;
                light.shadows = LightShadows.None;
                go.AddComponent<StoneGlow>().m_glow = stone.Glow;
            }
        }

        // A ring of small stones around the pillar, each a little different.
        // They stand clear of the ways to its two faces.
        static void Ring(Stone stone)
        {
            bool bare = deep || stone.Biome == Heightmap.Biome.DeepNorth; // no moss grows there
            for (int i = 0; i < RingStones; i++)
            {
                float deg = (i + 0.5f) * 360f / RingStones + Range(-6f, 6f);
                float rad = deg * Mathf.Deg2Rad;
                Vector3 at = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * (RingRadius + Range(-0.2f, 0.25f));
                GameObject rock = Copy(new[] { "Rock_3", "rock4_coast" });
                if (rock == null) return;
                rock.transform.localRotation = Quaternion.Euler(0f, Range(0f, 360f), 0f);
                Bounds b = LocalBounds(rock);
                float height = Range(0.85f, 1.35f);
                float width = Range(0.75f, 1.15f);
                rock.transform.localScale = new Vector3(width / Mathf.Max(b.size.x, 0.01f), height / Mathf.Max(b.size.y, 0.01f), width / Mathf.Max(b.size.z, 0.01f));
                b = LocalBounds(rock);
                Move(rock, b, at + Vector3.down * (0.22f * b.size.y));
                b = LocalBounds(rock);
                bool room = true;
                foreach (Bounds thing in taken) if (thing.Intersects(b)) room = false;
                if (!room) { Object.DestroyImmediate(rock); continue; }
                if (bare) Mossless(rock);
            }
        }

        static readonly Dictionary<Material, Material> mossless = new Dictionary<Material, Material>();

        static void Mossless(GameObject rock)
        {
            if (!Runes.CanDraw) return;
            foreach (Renderer r in rock.GetComponentsInChildren<Renderer>(true))
            {
                Material own = r.sharedMaterial, plain;
                if (own == null || !own.HasProperty("_MossAlpha")) continue;
                if (!mossless.TryGetValue(own, out plain))
                {
                    plain = new Material(own);
                    plain.name = own.name + "_SSoV";
                    plain.SetFloat("_MossAlpha", 0f);
                    mossless[own] = plain;
                }
                r.sharedMaterial = plain;
            }
        }

        // What belongs to each god, inside the ring, before (side -1) or behind (side 1) the pillar: x along the face, d
        // metres out from it. Low things may lie before the carving; tall ones stand at its sides. Sizes over 0 are
        // metres, under 0 times the game's own size.
        static void Props(Stone stone)
        {
            const int front = -1, back = 1;
            switch (stone.Id)
            {
                case "Tyr": // the god of oaths and war, and the wolf's bond
                    Prop("ShieldBanded", -0.6f, 0.95f, front, 25f, -1.15f, Rest.Face);
                    Prop("SwordIron", -0.6f, 0.95f, front, 68f, -1.3f, Rest.Lying, 0.13f);
                    Prop("Chain", 0.6f, 0.85f, front, 70f, 1f, Rest.Lying);
                    Prop("Chain", 1.05f, 1.15f, front, 15f, 1f, Rest.Lying);
                    Prop("SpearFlint", 0.1f, 1f, back, 97f, -0.9f, Rest.Lying);
                    break;
                case "Bragi": // the poet: horn, cup and cask
                    Prop("TankardOdin", 0.6f, 0.85f, front, 50f, -1.5f, Rest.Lying);
                    Prop("Tankard", -0.5f, 0.85f, front, 40f, -1.6f, Rest.Bottom);
                    Prop("Tankard", -0.95f, 1.1f, front, 200f, -1.6f, Rest.Bottom);
                    Prop("barrell_static|barrell", -1.75f, 0.8f, front, 20f, -1f, Rest.Bottom);
                    Prop("barrell_static|barrell", 1.45f, 0.8f, back, 75f, -1f, Rest.Bottom);
                    break;
                case "Frigg": // she spins the clouds
                    Prop("piece_spinningwheel", -1.95f, 0.75f, front, 25f, 2.1f, Rest.Bottom);
                    Prop("LinenThread", 0.45f, 0.8f, front, 65f, -0.9f, Rest.Lying);
                    Prop("LinenThread", 0.75f, 1.1f, front, 110f, -0.9f, Rest.Lying);
                    Prop("Pickable_Flax_Wild", 1.5f, 0.75f, front, 0f, -1f, Rest.Pivot);
                    Prop("Pickable_Flax_Wild", 1.95f, 1.35f, front, 80f, -1f, Rest.Pivot);
                    Prop("Pickable_Flax_Wild", -1.4f, 0.9f, back, 140f, -1f, Rest.Pivot);
                    break;
                case "Njord": // the sea's gifts
                    Prop("Fish1", -0.95f, 0.95f, front, 12f, -0.85f, Rest.Lying);
                    Prop("Fish1", -0.5f, 0.9f, front, 0f, -0.8f, Rest.Lying);
                    Prop("Fish1", -0.05f, 0.95f, front, -10f, -0.85f, Rest.Lying);
                    Prop("SpearChitin", 0.95f, 1f, front, 62f, -0.75f, Rest.Lying);
                    Prop("TrophySerpent", -0.75f, 1f, back, 190f, 1.05f, Rest.Bottom);
                    break;
                case "Freyr": // fields, and his boar
                    Prop("Pickable_Barley_Wild", -1.75f, 0.8f, front, 0f, -1f, Rest.Pivot);
                    Prop("Pickable_Barley_Wild", 1.8f, 0.8f, front, 110f, -1f, Rest.Pivot);
                    Prop("Cultivator", 0.5f, 0.9f, front, 72f, -0.9f, Rest.Lying);
                    // (their leaves held the roots up in the air: a little into the soil)
                    Prop("Turnip", -0.55f, 0.85f, front, 60f, -0.7f, Rest.Lying, -0.1f);
                    Prop("Carrot", -0.95f, 1.15f, front, 110f, -0.9f, Rest.Lying, -0.08f);
                    Prop("Carrot", -0.8f, 0.8f, back, 30f, -0.9f, Rest.Lying, -0.08f);
                    Prop("Carrot", -0.35f, 1f, back, 70f, -0.9f, Rest.Lying, -0.08f);
                    Prop("Turnip", 0.4f, 0.9f, back, 20f, -0.7f, Rest.Lying, -0.1f);
                    Prop("Turnip", 0.95f, 0.9f, back, 120f, -0.7f, Rest.Lying, -0.1f);
                    break;
                case "Ullr": // the hunter
                    Prop("BowFineWood", 0.6f, 0.85f, front, 95f, -0.95f, Rest.Lying);
                    Prop("ArrowWood", -0.75f, 0.75f, front, 78f, -0.6f, Rest.Lying);
                    Prop("ArrowWood", -0.75f, 0.9f, front, 88f, -0.6f, Rest.Lying);
                    Prop("ArrowWood", -0.75f, 1.05f, front, 98f, -0.6f, Rest.Lying);
                    Prop("rug_deer", 0f, 1.3f, back, 45f, 2.2f, Rest.Bottom, 0.03f);
                    Prop("KnifeCopper", 0.3f, 1.2f, back, 35f, -1.3f, Rest.Lying, 0.05f);
                    Prop("ArrowFlint", -0.3f, 1.1f, back, 80f, -0.6f, Rest.Lying, 0.05f);
                    Prop("ArrowFlint", -0.3f, 1.3f, back, 94f, -0.6f, Rest.Lying, 0.05f);
                    break;
                case "Hel":
                    Prop("crypt_skeleton_laying", 0.15f, 1f, front, 90f, -0.95f, Rest.Bottom);
                    Prop("bone_stack", -1.65f, 0.7f, front, 15f, -0.95f, Rest.Bottom);
                    Prop("Pickable_ForestCryptRemains01", 0.6f, 0.9f, back, 200f, -1f, Rest.Bottom);
                    Prop("BoneFragments", -0.6f, 0.9f, back, 60f, -1f, Rest.Bottom);
                    break;
                case "Eir": // the healer's herbs
                    Prop("Pickable_Thistle", -1.65f, 0.7f, front, 90f, -0.9f, Rest.Pivot);
                    Prop("Pickable_Thistle", -1.95f, 1.15f, front, 200f, -0.75f, Rest.Pivot);
                    Prop("Pickable_Thistle", 1.7f, 0.75f, front, 0f, -0.95f, Rest.Pivot);
                    Prop("Pickable_Thistle", 1.95f, 1.2f, front, 130f, -0.7f, Rest.Pivot);
                    for (int i = 0; i < 5; i++) Prop("Pickable_Dandelion", -1.1f + 0.55f * i, 0.85f + 0.3f * (i % 2), back, 73f * i, -1.15f, Rest.Pivot);
                    break;
                case "Skadi": // the huntress of the snows
                    Prop("rug_wolf", 0f, 1.3f, front, 90f, 2.3f, Rest.Bottom, 0.07f);
                    Prop("SpearWolfFang", 0.1f, 1.25f, front, 78f, -0.8f, Rest.Lying, 0.14f);
                    Prop("BowHuntsman", 0.4f, 0.9f, back, 85f, -0.75f, Rest.Lying);
                    Prop("ArrowFrost", -0.8f, 0.8f, back, 78f, -0.6f, Rest.Lying);
                    Prop("ArrowFrost", -0.8f, 1f, back, 92f, -0.6f, Rest.Lying);
                    break;
                case "Heimdall": // the watchman: his fires burn
                    Prop("piece_groundtorch", -1.7f, 0.7f, front, 0f, -1.25f, Rest.Bottom, -0.3f);
                    Prop("piece_groundtorch", 1.7f, 0.7f, front, 0f, -1.25f, Rest.Bottom, -0.3f);
                    Prop("ShieldSilver", -0.5f, 0.9f, front, 20f, -1.3f, Rest.Face, -0.09f); // (its grip under the snow, its rim on it)
                    Prop("SwordSilver", 0.5f, 0.9f, front, 75f, -0.95f, Rest.Lying);
                    break;
                case "Thor":
                    Prop("SledgeIron", 0.4f, 0.95f, front, 80f, -1.15f, Rest.Lying);
                    Prop("Thunderstone", -0.75f, 0.8f, front, 20f, -1.1f, Rest.Bottom);
                    Prop("Thunderstone", -1.35f, 1.4f, front, 65f, -0.9f, Rest.Bottom);
                    Prop("Thunderstone", 0.7f, 0.9f, back, 40f, -1.1f, Rest.Bottom);
                    Prop("Thunderstone", -0.5f, 1f, back, 160f, -0.9f, Rest.Bottom);
                    break;
                case "Baldr": // where he goes, flowers grow
                    for (int i = 0; i < 7; i++)
                    {
                        float a = (-75f + 25f * i) * Mathf.Deg2Rad;
                        Prop("Pickable_Dandelion", Mathf.Sin(a) * 1.65f, 0.55f + Mathf.Cos(a) * 0.75f, front, 67f * i, -1.2f, Rest.Pivot);
                    }
                    for (int i = 0; i < 3; i++) Prop("Pickable_Dandelion", -0.8f + 0.8f * i, 0.9f + 0.25f * (i % 2), back, 95f * i, -1.2f, Rest.Pivot);
                    break;
                case "Odin": // his spear and horn, and the hood he wanders in
                    Prop("SpearSplitner", 0.3f, 0.85f, front, 84f, -0.8f, Rest.Lying);
                    Prop("TankardOdin", -0.85f, 1.3f, front, 60f, -1.9f, Rest.Lying);
                    Prop("HelmetOdin", 0f, 0.95f, back, 160f, -1.2f, Rest.Bottom, -0.06f);
                    break;
                case "Freyja": // gold and amber, her tears
                    Prop("Amber", -0.5f, 0.8f, front, 20f, -1.3f, Rest.Bottom);
                    Prop("Amber", -0.95f, 0.95f, front, 100f, -1.3f, Rest.Bottom);
                    Prop("AmberPearl", -0.7f, 1.1f, front, 0f, -1.4f, Rest.Bottom);
                    Prop("AmberPearl", -0.3f, 1.05f, front, 90f, -1.2f, Rest.Bottom);
                    Prop("Ruby", -0.05f, 0.85f, front, 50f, -1.2f, Rest.Bottom);
                    Prop("Coins", 0.25f, 1.1f, front, 0f, -1.4f, Rest.Bottom);
                    Prop("Amber", 0.7f, 0.85f, front, 160f, -1.1f, Rest.Bottom);
                    Prop("Amber", 0.4f, 0.85f, back, 60f, -1.3f, Rest.Bottom);
                    Prop("AmberPearl", 0f, 1f, back, 0f, -1.4f, Rest.Bottom);
                    Prop("Coins", -0.45f, 0.95f, back, 200f, -1.3f, Rest.Bottom);
                    break;
                case "Loki": // his knives and his bonds
                    Prop("KnifeSkollAndHati", 0.6f, 0.85f, front, 30f, -1.2f, Rest.Lying);
                    Prop("Chain", -0.35f, 0.85f, front, 75f, 1.1f, Rest.Lying);
                    Prop("Chain", -0.95f, 1.15f, front, 25f, 1.1f, Rest.Lying);
                    Prop("KnifeBlackMetal", -0.4f, 0.9f, back, 60f, -1.3f, Rest.Lying);
                    Prop("Chain", 0.5f, 1f, back, 100f, 1.1f, Rest.Lying);
                    break;
                case "Vidarr": // the silent avenger, and the scraps of leather his shoe is made of
                    Prop("AxeJotunBane", 0.55f, 0.85f, front, 60f, -1.3f, Rest.Lying);
                    Prop("AxeBerzerkr", -0.6f, 0.9f, front, 20f, -1.1f, Rest.Lying);
                    Prop("LeatherScraps", 1.25f, 1.1f, front, 0f, -0.8f, Rest.Bottom);
                    Prop("LeatherScraps", 0.35f, 1.05f, back, 150f, -0.95f, Rest.Bottom);
                    Prop("LeatherScraps", -0.9f, 0.9f, back, 70f, -0.8f, Rest.Bottom);
                    break;
                case "Idun": // the keeper of the apples of youth: her garden of berry bushes
                    Prop("BlueberryBush", -2f, 1.1f, front, 0f, -0.62f, Rest.Pivot);
                    Prop("RaspberryBush", 2f, 1.1f, front, 70f, -0.62f, Rest.Pivot);
                    Prop("CloudberryBush", -1.35f, 0.9f, back, 30f, -1.2f, Rest.Pivot);
                    Prop("CloudberryBush", -0.75f, 1.2f, back, 150f, -1f, Rest.Pivot);
                    Prop("RaspberryBush", 1.9f, 1.1f, back, 160f, -0.55f, Rest.Pivot);
                    break;
                case "Mimir": // the well of wisdom (a simmering cauldron), and the wise head
                    Prop("piece_cauldron", -1.8f, 0.85f, front, 20f, -1f, Rest.Pivot);
                    Prop("TrophySkeleton", 0.55f, 0.95f, back, 165f, -1.5f, Rest.Bottom);
                    Prop("TankardOdin", -0.4f, 0.9f, back, 60f, -1.4f, Rest.Lying);
                    break;
                case "Hermod": // the messenger's road: a loaded cart resting on its shafts, beside the stone
                    Cart(2.45f, 0f, 0f);
                    break;
                case "Sigyn": // the bowl she holds over Loki (at work), and the chains that bind him
                    Prop("piece_MeadCauldron|piece_cauldron", -1.85f, 0.75f, front, 25f, -1f, Rest.Pivot);
                    Prop("Chain", 0.35f, 0.85f, front, 70f, 1.1f, Rest.Lying);
                    Prop("Chain", 0.95f, 1.15f, front, 120f, 1.1f, Rest.Lying);
                    Prop("Chain", -0.2f, 0.95f, back, 95f, 1.1f, Rest.Lying);
                    break;
            }
        }

        // Paths and fields don't run through a stone ring: the ground inside is levelled and bare.
        // (Snow and ash have no grass to clear, and bare earth lay on them like a mat. In the Deep North the snow is as deep
        // as the ring's stones are high: cleared, and wide enough that the snow's edge doesn't stand before the face.)
        static void Level(Stone stone)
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
            modifier.m_paintCleared = !deep;
            modifier.m_paintRadius = RingRadius + (stone.Biome == Heightmap.Biome.DeepNorth ? 2.2f : 0.6f);
            modifier.m_paintType = TerrainModifier.PaintType.Dirt;
        }

        // How a prop rests on the ground. Pivot: as the game plants it, its origin on the ground (bushes and
        // building pieces: their foot goes a little into the soil). Bottom: as it is, its lowest point on the ground.
        // Lying: its thinnest side down. Face: a shield laid down, its face up.
        enum Rest { Pivot, Bottom, Lying, Face }

        // The first of names (| between them) the game has, at the given size: over 0 its largest extent in metres,
        // under 0 times the game's own size; lift metres over the ground (on another thing; under 0 into the soil).
        // It never reaches into the pillar: it's moved out from the face as far as it needs. When the stone loads it
        // settles onto the ground (SettleOnGround). Its distance steps (LODs) are taken off: made smaller than the
        // game made it, it would vanish a few steps away.
        static void Prop(string names, float x, float d, int side, float rotY, float size, Rest rest, float lift = 0f)
        {
            GameObject go = Copy(names.Split('|'), false);
            if (go == null) return;
            bool burns = Working(go);
            Transform attach = FindChild(go.transform, "attach");
            Strip(go);
            NoLod(go);
            // A thing's own small light (a weapon's gleam) coloured the stone behind it.
            if (!burns) foreach (Light light in go.GetComponentsInChildren<Light>(true)) light.enabled = false;
            Quaternion turn = Quaternion.Euler(0f, rotY, 0f);
            if (rest == Rest.Lying || rest == Rest.Face)
            {
                Bounds own = OwnBounds(go);
                int thin = Smallest(own.size);
                Vector3 up = Axis(thin);
                if (rest == Rest.Face && attach != null && (go.transform.InverseTransformPoint(attach.position) - own.center)[thin] > 0f) up = -up; // the hand's side down
                turn = turn * Quaternion.FromToRotation(up, Vector3.up);
            }
            go.transform.localRotation = turn;
            Bounds b = LocalBounds(go);
            float extent = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (extent > 0.01f) go.transform.localScale = go.transform.localScale * (size > 0f ? size / extent : -size);
            b = LocalBounds(go);
            float z = side * (faceDepth + d);
            if (Mathf.Abs(x) - b.extents.x < halfWidth + 0.05f) z = side * Mathf.Max(Mathf.Abs(z), faceDepth + 0.1f + b.extents.z);
            // (snow and ash are drawn a little over the ground one stands on: a flat rug or a blade was lost in them)
            float sink = -lift - (deep && lift >= 0f && rest != Rest.Pivot ? 0.12f : 0f);
            if (rest == Rest.Pivot)
            {
                Vector3 p = go.transform.localPosition;
                sink += 0.02f * b.size.y;
                go.transform.localPosition = new Vector3(p.x + x - b.center.x, -sink, p.z + z - b.center.z);
            }
            else
            {
                sink += 0.008f; // (thin things right on the ground show a line of light under them)
                Move(go, b, new Vector3(x, -sink, z));
            }
            if (rest != Rest.Pivot) Solid(go, rest, LocalBounds(go).size.y);
            taken.Add(LocalBounds(go));
            SettleOnGround settle = go.AddComponent<SettleOnGround>();
            settle.m_sink = sink;
            settle.m_byPivot = rest == Rest.Pivot;
            settle.m_low = Lowest(go);
            Plugin.Debug("  " + go.name + " " + rest + ", size " + b.size.ToString("F2") + " at " + x.ToString("F2") + ", " + z.ToString("F2"));
        }

        // The game's items stop no one: they're made to be walked over and picked up. A trophy or a horn as high as a
        // shin stops a player like any other thing standing there; what lies flat is still stepped over, and plants
        // are walked through as everywhere. (A fish is on the creatures' layer: this one is no creature.)
        static void Solid(GameObject go, Rest rest, float height)
        {
            int item = LayerMask.NameToLayer("item"), creature = LayerMask.NameToLayer("character");
            int to = height >= (rest == Rest.Bottom ? 0.3f : 0.45f) ? LayerMask.NameToLayer("static_solid") : item;
            foreach (Collider collider in go.GetComponentsInChildren<Collider>(true))
            {
                if (collider.gameObject.layer != item && collider.gameObject.layer != creature) continue;
                collider.gameObject.layer = to;
                // The game reads the shapes of solid things for its creatures' paths, and logs an error for a mesh it
                // can't read (Odin's horn): a box of the same size stands in for it.
                MeshCollider shape = collider as MeshCollider;
                if (to == item || shape == null || shape.sharedMesh == null || shape.sharedMesh.isReadable) continue;
                BoxCollider box = shape.gameObject.AddComponent<BoxCollider>();
                box.center = shape.sharedMesh.bounds.center;
                box.size = shape.sharedMesh.bounds.size;
                Object.DestroyImmediate(shape);
            }
        }

        // A crafting station looks at work: its fire (the cauldron's simmering pot) and its in-use parts; a torch burns.
        static bool Working(GameObject go)
        {
            Fireplace fire = go.GetComponent<Fireplace>();
            if (fire != null)
            {
                foreach (GameObject part in new[] { fire.m_enabledObject, fire.m_enabledObjectHigh }) if (part != null) part.SetActive(true);
                if (fire.m_enabledObjectLow != null && fire.m_enabledObjectLow != fire.m_enabledObjectHigh) fire.m_enabledObjectLow.SetActive(false);
                foreach (AudioSource sound in go.GetComponentsInChildren<AudioSource>(true)) sound.enabled = false; // (its script keeps it soft and near, and that goes)
                return true;
            }
            CraftingStation station = go.GetComponent<CraftingStation>();
            if (station == null) return false;
            if (station.m_haveFireObject != null) station.m_haveFireObject.SetActive(true);
            if (station.m_inUseObject != null) station.m_inUseObject.SetActive(true);
            return true;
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
        static void Cart(float x, float z, float rotY)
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
            go.transform.localPosition = new Vector3(p.x + x - b.center.x, p.y - wheelY, p.z + z - b.center.z);
            taken.Add(LocalBounds(go));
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
        static Vector3 Axis(int i) { return i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward; }

        static Transform FindChild(Transform t, string name)
        {
            foreach (Transform child in t.GetComponentsInChildren<Transform>(true))
                if (child.name == name) return child;
            return null;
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
                if (shine.gameObject != go && shine.GetComponentInChildren<MeshFilter>(true) == null) { shine.gameObject.SetActive(false); continue; }
                ParticleSystem.MainModule main = shine.main;
                main.playOnAwake = false;
                ParticleSystem.EmissionModule emission = shine.emission;
                emission.enabled = false;
                ParticleSystemRenderer drawn = shine.GetComponent<ParticleSystemRenderer>();
                if (drawn != null) drawn.enabled = false;
            }
        }

        // Puts the bottom centre of b at pos.
        static void Move(GameObject go, Bounds b, Vector3 pos)
        {
            Vector3 p = go.transform.localPosition;
            go.transform.localPosition = new Vector3(p.x + pos.x - b.center.x, p.y + pos.y - b.min.y, p.z + pos.z - b.center.z);
        }

        // A thing's lowest point, in its own frame. (The stone is only ever turned about the upright, so it stays the
        // lowest: worked out once here, not from every point of every mesh each time a stone loads.)
        static Vector3 Lowest(GameObject go)
        {
            Vector3 low = new Vector3(0f, float.MaxValue, 0f);
            foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                Renderer drawn = filter.GetComponent<Renderer>();
                if (filter.sharedMesh == null || drawn == null || !drawn.enabled || !ActiveBelow(filter.transform, go.transform)) continue;
                Matrix4x4 to = root.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                foreach (Vector3 v in Still.Points(filter.sharedMesh))
                {
                    Vector3 p = to.MultiplyPoint3x4(v);
                    if (p.y < low.y) low = p;
                }
            }
            return low.y == float.MaxValue ? Vector3.zero : go.transform.InverseTransformPoint(root.transform.TransformPoint(low));
        }

        // Bounds in the location's space of the meshes that would be visible (Renderer.bounds is empty while the location
        // container is inactive), by the meshes' own points where they can be read: a turned thing's box reaches
        // further than the thing, and put down by its box it hung in the air.
        static Bounds LocalBounds(GameObject go)
        {
            bool any = false;
            Bounds result = new Bounds();
            foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || !ActiveBelow(filter.transform, go.transform)) continue;
                Renderer drawn = filter.GetComponent<Renderer>();
                if (drawn != null && !drawn.enabled) continue;
                Matrix4x4 to = root.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                foreach (Vector3 v in Still.Points(filter.sharedMesh))
                {
                    Vector3 p = to.MultiplyPoint3x4(v);
                    if (!any) { result = new Bounds(p, Vector3.zero); any = true; }
                    else result.Encapsulate(p);
                }
            }
            if (any) return result;
            // (one that moves, the spinning wheel, has no plain mesh: by the shape that stops a player)
            foreach (MeshCollider shape in go.GetComponentsInChildren<MeshCollider>(true))
            {
                if (shape.sharedMesh == null || !ActiveBelow(shape.transform, go.transform)) continue;
                Matrix4x4 to = root.transform.worldToLocalMatrix * shape.transform.localToWorldMatrix;
                foreach (Vector3 v in Still.Points(shape.sharedMesh))
                {
                    Vector3 p = to.MultiplyPoint3x4(v);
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
            transform.position = best.point + best.normal * 0.018f;
            transform.rotation = Quaternion.LookRotation(-best.normal, Vector3.up);
        }
    }

    // A prop set down on the ground when the stone loads, once the levelled ground is in place: its origin
    // (m_byPivot, as the game plants bushes and building pieces) or else its lowest visible point is put on
    // the ground, m_sink lower.
    class SettleOnGround : MonoBehaviour
    {
        public float m_sink;
        public bool m_byPivot;
        public Vector3 m_low; // its lowest point, in its own frame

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
            // Its lowest real point, and the ground right under that.
            Vector3 low = transform.TransformPoint(m_low);
            if (Physics.Raycast(low + Vector3.up * 5f, Vector3.down, out ground, 15f, mask))
                transform.position += Vector3.up * (ground.point.y - m_sink - low.y);
        }
    }

    // The stone's light: a faint plain one by day, the stone's own colour from dusk.
    class StoneGlow : MonoBehaviour
    {
        public Color m_glow = Color.white;
        Light lamp;
        const float NightIntensity = 1.6f, DayIntensity = 1.15f;
        static readonly Color Day = new Color(1f, 0.93f, 0.82f);

        void Awake()
        {
            lamp = GetComponent<Light>();
        }

        float flareUntil;

        // Far off the light fades out softly and is switched off: by day it only lifts a shaded face, by night it's a
        // faint glow that carries further.
        const float DayFrom = 60f, DayTo = 85f, NightFrom = 110f, NightTo = 135f;
        float nextLook, near = 1f;
        bool night;

        // A burst of the stone's light (chosen, found), day or night, fading back in a moment.
        internal void Flare()
        {
            if (lamp == null) return;
            lamp.intensity = 4f;
            lamp.color = m_glow;
            lamp.enabled = true;
            flareUntil = Time.time + 1.5f;
        }

        void Update()
        {
            if (lamp == null) return;
            if (Time.time >= nextLook)
            {
                nextLook = Time.time + 0.25f;
                night = EnvMan.IsNight();
                near = Mathf.InverseLerp(night ? NightTo : DayTo, night ? NightFrom : DayFrom, FarAway.From(transform.position));
            }
            if (near <= 0f && !lamp.enabled && Time.time >= flareUntil) return;
            float target = (night ? NightIntensity : DayIntensity) * near;
            float speed = Time.time < flareUntil ? 2.5f : 0.3f;
            lamp.intensity = Mathf.MoveTowards(lamp.intensity, target, Time.deltaTime * speed);
            if (Time.time >= flareUntil) lamp.color = Color.Lerp(lamp.color, night ? Color.Lerp(m_glow, Color.white, 0.7f) : Day, Time.deltaTime * 0.8f);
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
