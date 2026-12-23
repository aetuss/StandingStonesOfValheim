using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // Stones in worlds that were made before the mod. Valheim decides where locations go when a world is
    // created, so an older world has none of the stones. Once per world, the server (or the host) counts
    // each god's stones and adds the missing ones:
    // - the first missing copy of a god's stone in land players have already explored (a generated zone),
    //   built there at once, the way the game builds a location when a zone is first generated;
    // - the others in land nobody has been to yet, registered like any location, so the game builds them
    //   when someone gets there.
    // A spot in explored land must be fairly flat, in the stone's land, not near water or lava, away from
    // the game's own locations and from anything players built, and clear of big rocks. Trees, bushes and
    // rocks right in the stone ring go; nothing a player built is ever touched, and the ground isn't dug.
    // When it's done a world key is set, so it doesn't run again - unless a god has no stone left: saved once
    // without the mod (or with an older one), the game forgets the places it doesn't know. Then the stones already built are put back on
    // the game's list where they stand, and the others get new places.
    static class ExistingWorlds
    {
        // v2 (1.2.0): four more gods; a world that had its pass gets another for their stones (it only adds
        // what's missing).
        internal const string DoneKey = "standingstones_existing_v2";
        const float BuildingDistance = 50f;   // no stone this close to a player's piece
        const float RingClear = 5f;          // natural things inside this radius are removed
        const float NaturalScoreRadius = 12f;

        static readonly System.Reflection.MethodInfo registerLocation = AccessTools.Method(typeof(ZoneSystem), "RegisterLocation");
        static readonly System.Reflection.MethodInfo spawnLocation = AccessTools.Method(typeof(ZoneSystem), "SpawnLocation");
        static readonly System.Reflection.FieldInfo generatedZones = AccessTools.Field(typeof(ZoneSystem), "m_generatedZones");
        static readonly System.Reflection.FieldInfo objectsByID = AccessTools.Field(typeof(ZDOMan), "m_objectsByID");

        static bool started;
        static bool running;
        static float readySince = -1f;

        // The game's methods this needs, with the parameters the mod knows. After a game update that changes
        // them, nothing is placed (rather than clearing trees and then failing).
        static bool GameMatches()
        {
            return generatedZones != null && objectsByID != null && registerLocation != null && spawnLocation != null &&
                Matches(registerLocation, typeof(ZoneSystem.ZoneLocation), typeof(Vector3), typeof(bool)) &&
                Matches(spawnLocation, typeof(ZoneSystem.ZoneLocation), typeof(int), typeof(Vector3), typeof(Quaternion), typeof(ZoneSystem.SpawnMode),
                    typeof(List<GameObject>), typeof(bool));
        }

        static bool Matches(System.Reflection.MethodInfo method, params System.Type[] types)
        {
            System.Reflection.ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length != types.Length) return false;
            for (int i = 0; i < types.Length; i++)
                if (parameters[i].ParameterType != types[i]) return false;
            return true;
        }

        // Called every frame (StoneUpdater): waits until the world and its locations are ready on the
        // server, then runs the pass once if this world hasn't had it.
        internal static void Tick()
        {
            if (ZNet.instance == null)
            {
                started = false; // back at the main menu: the next world gets its own check
                readySince = -1f;
                return;
            }
            if (started || !Plugin.PlaceInExistingWorlds.Value) return;
            ZoneSystem zones = ZoneSystem.instance;
            if (ZNet.instance == null || !ZNet.instance.IsServer() || zones == null || ZNetScene.instance == null || ZDOMan.instance == null ||
                WorldGenerator.instance == null || !zones.LocationsGenerated)
            {
                readySince = -1f;
                return;
            }
            if (readySince < 0f) readySince = Time.time;
            if (Time.time - readySince < 10f || running) return; // let the world settle first (and a pass started by hand finish)
            started = true;
            if (zones.GetGlobalKey(DoneKey) && !Lost(zones))
            {
                Plugin.Debug("Stones in existing worlds: this world already had its pass.");
                return;
            }
            Plugin.Instance.StartCoroutine(Run(null));
        }

        // From the console (ssov_placestones, here or from an admin's game): run again now, whether or not
        // the world had its pass. tell gets the result.
        internal static void RunNow(System.Action<string> tell)
        {
            if (running)
            {
                tell("Stones in existing worlds: already looking; the result follows when it's done.");
                return;
            }
            Plugin.Instance.StartCoroutine(Run(tell));
        }

        // ---- what's around a spot ----

        // Building: a player's piece, or a grave (a stone never goes near those). Terrain: a zone's record of
        // ground players dug or levelled.
        enum Thing { Other, Building, Natural, BigRock, Terrain }

        static readonly Dictionary<int, Thing> kinds = new Dictionary<int, Thing>();

        static Thing KindOf(int prefabHash)
        {
            Thing kind;
            if (kinds.TryGetValue(prefabHash, out kind)) return kind;
            kind = Thing.Other;
            GameObject prefab = ZNetScene.instance.GetPrefab(prefabHash);
            if (prefab != null)
            {
                if (prefab.GetComponent<Piece>() != null || prefab.GetComponent<TombStone>() != null) kind = Thing.Building;
                else if (prefab.GetComponent<TerrainComp>() != null) kind = Thing.Terrain;
                else if (prefab.GetComponent<Character>() != null || prefab.GetComponent<ItemDrop>() != null || prefab.GetComponent<Container>() != null ||
                         prefab.GetComponent<TombStone>() != null || prefab.GetComponent<Ship>() != null || prefab.GetComponent<RuneStone>() != null ||
                         prefab.GetComponent<Vegvisir>() != null || prefab.GetComponent<LocationProxy>() != null) kind = Thing.Other;
                else if (prefab.GetComponent<MineRock5>() != null || prefab.GetComponent<MineRock>() != null) kind = Thing.BigRock;
                else if (prefab.GetComponent<TreeBase>() != null || prefab.GetComponent<TreeLog>() != null || prefab.GetComponent<Destructible>() != null ||
                         prefab.GetComponent<Pickable>() != null) kind = Thing.Natural;
            }
            kinds[prefabHash] = kind;
            return kind;
        }

        // The world's networked things that matter here, by zone: players' pieces, rocks, trees and bushes.
        class Index
        {
            internal readonly Dictionary<Vector2s, List<ZDO>> Buildings = new Dictionary<Vector2s, List<ZDO>>();
            internal readonly Dictionary<Vector2s, List<ZDO>> Nature = new Dictionary<Vector2s, List<ZDO>>();
            internal readonly HashSet<Vector2s> Terraformed = new HashSet<Vector2s>();
        }

        static Index BuildIndex()
        {
            Index index = new Index();
            IDictionary all = objectsByID != null ? objectsByID.GetValue(ZDOMan.instance) as IDictionary : null;
            if (all == null) return index;
            foreach (object value in all.Values)
            {
                ZDO zdo = value as ZDO;
                if (zdo == null) continue;
                Thing kind = KindOf(zdo.GetPrefab());
                if (kind == Thing.Other) continue;
                Vector2s zone = ZoneSystem.GetZone(zdo.GetPosition());
                if (kind == Thing.Terrain)
                {
                    index.Terraformed.Add(zone);
                    continue;
                }
                Dictionary<Vector2s, List<ZDO>> map = kind == Thing.Building ? index.Buildings : index.Nature;
                List<ZDO> list;
                if (!map.TryGetValue(zone, out list)) map[zone] = list = new List<ZDO>();
                list.Add(zdo);
            }
            return index;
        }

        static IEnumerable<ZDO> Near(Dictionary<Vector2s, List<ZDO>> map, Vector3 p, float radius)
        {
            Vector2s zone = ZoneSystem.GetZone(p);
            int reach = Mathf.CeilToInt(radius / 64f);
            for (int dx = -reach; dx <= reach; dx++)
                for (int dy = -reach; dy <= reach; dy++)
                {
                    List<ZDO> list;
                    if (!map.TryGetValue(new Vector2s(zone.x + dx, zone.y + dy), out list)) continue;
                    foreach (ZDO zdo in list)
                    {
                        Vector3 q = zdo.GetPosition();
                        if (new Vector2(q.x - p.x, q.z - p.z).sqrMagnitude <= radius * radius) yield return zdo;
                    }
                }
        }

        // A god the world had no spot for at all is noted, so the pass isn't run for it again at every start.
        const string NoSpotKey = "standingstones_nospot_";

        // The world had its pass, and now the game knows of no stone of some god.
        static bool Lost(ZoneSystem zones)
        {
            if (Plugin.CopiesPerStone.Value <= 0) return false;
            HashSet<string> there = new HashSet<string>();
            foreach (ZoneSystem.LocationInstance instance in zones.GetLocationList())
            {
                Stone stone = instance.m_location != null ? Stone.ByLocation(instance.m_location.m_prefabName) : null;
                if (stone != null) there.Add(stone.Id);
            }
            foreach (Stone stone in Stone.All)
            {
                if (there.Contains(stone.Id) || zones.GetGlobalKey(NoSpotKey + stone.Id.ToLowerInvariant())) continue;
                Plugin.Log.LogInfo("Stones in existing worlds: this world was saved without the mod or with an older version, and the places of some stones are gone; putting them back.");
                return true;
            }
            return false;
        }

        // Stones that were built stay in the world as the game's location proxies: any the game's list doesn't have
        // goes back on it, so it isn't replaced by another one elsewhere.
        static void Relist(ZoneSystem zones)
        {
            IDictionary all = objectsByID.GetValue(ZDOMan.instance) as IDictionary;
            if (all == null) return;
            Dictionary<int, ZoneSystem.ZoneLocation> ours = new Dictionary<int, ZoneSystem.ZoneLocation>();
            foreach (ZoneSystem.ZoneLocation l in zones.m_locations)
                if (l != null && l.m_prefabName != null && Stone.ByLocation(l.m_prefabName) != null) ours[l.m_prefabName.GetStableHashCode()] = l;
            int back = 0;
            foreach (object value in all.Values)
            {
                ZDO zdo = value as ZDO;
                if (zdo == null) continue;
                GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
                if (prefab == null || prefab != zones.m_locationProxyPrefab && prefab.GetComponent<LocationProxy>() == null) continue;
                ZoneSystem.ZoneLocation location;
                if (!ours.TryGetValue(zdo.GetInt(ZDOVars.s_location), out location)) continue;
                Vector3 at = zdo.GetPosition();
                if (zones.m_locationInstances.ContainsKey(ZoneSystem.GetZone(at))) continue;
                registerLocation.Invoke(zones, new object[] { location, at, true });
                back++;
            }
            if (back > 0) Plugin.Log.LogInfo("Stones in existing worlds: " + back + " stones that stand in the world are back on the game's list.");
        }

        // ---- the pass ----

        static IEnumerator Run(System.Action<string> tell)
        {
            running = true;
            try
            {
                IEnumerator pass = Pass(tell);
                while (true)
                {
                    object step = null;
                    bool more = false;
                    try
                    {
                        more = pass.MoveNext();
                        if (more) step = pass.Current;
                    }
                    catch (System.Exception e)
                    {
                        Plugin.Log.LogError("Stones in existing worlds: stopped by an error; the world isn't marked, so it's tried again next time. " + e);
                        if (tell != null) tell("Stones in existing worlds: stopped by an error (see the log).");
                    }
                    if (!more) break;
                    yield return step;
                }
            }
            finally
            {
                running = false;
            }
        }

        // The world was left while the pass ran (back to the menu, or another world loaded).
        static bool Left(ZoneSystem zones)
        {
            return ZoneSystem.instance != zones || ZNet.instance == null || ZDOMan.instance == null;
        }

        static IEnumerator Pass(System.Action<string> tell)
        {
            ZoneSystem zones = ZoneSystem.instance;
            HashSet<Vector2s> generated = generatedZones != null && zones != null ? generatedZones.GetValue(zones) as HashSet<Vector2s> : null;
            if (generated == null || !GameMatches())
            {
                Plugin.Log.LogWarning("Stones in existing worlds: this version of the game isn't the one the mod knows; nothing placed.");
                if (tell != null) tell("Stones in existing worlds: this version of the game isn't the one the mod knows; nothing placed.");
                yield break;
            }
            Plugin.Log.LogInfo("Stones in existing worlds: looking for missing stones...");
            Relist(zones);
            Index index = BuildIndex();
            yield return null;
            if (Left(zones)) yield break;

            List<Vector3> stones = new List<Vector3>();
            Dictionary<string, int> counts = new Dictionary<string, int>();
            foreach (ZoneSystem.LocationInstance instance in zones.GetLocationList())
            {
                if (instance.m_location == null) continue;
                Stone stone = Stone.ByLocation(instance.m_location.m_prefabName);
                if (stone == null) continue;
                stones.Add(instance.m_position);
                int n;
                counts.TryGetValue(stone.Id, out n);
                counts[stone.Id] = n + 1;
            }

            // The land of every zone nobody has been to yet (and with no location), worked out once: a small
            // land like the Meadows is only a few hundred of the world's ~25,000 zones, too few to hit by
            // picking zones at random.
            Dictionary<Vector2s, Heightmap.Biome> unexplored = new Dictionary<Vector2s, Heightmap.Biome>();
            const int reach = 158; // zones out from the middle: a 10 km world radius
            int checkedZones = 0;
            for (int x = -reach; x <= reach; x++)
            {
                for (int y = -reach; y <= reach; y++)
                {
                    Vector2s zone = new Vector2s(x, y);
                    Vector3 center = ZoneSystem.GetZonePos(zone);
                    if (center.magnitude > 9800f || generated.Contains(zone) || zones.m_locationInstances.ContainsKey(zone)) continue;
                    unexplored[zone] = WorldGenerator.instance.GetBiome(center);
                    checkedZones++;
                }
                if (x % 16 == 0)
                {
                    yield return null;
                    if (Left(zones)) yield break;
                }
            }
            Plugin.Debug("Stones in existing worlds: " + checkedZones + " unexplored zones, " + generated.Count + " explored");

            System.Random random = new System.Random(WorldGenerator.instance.GetSeed() ^ 0x55a1);
            Dictionary<string, int> placed = new Dictionary<string, int>();
            Dictionary<string, int> placedExplored = new Dictionary<string, int>();
            // Round 1: one stone of each god in explored land, so no god takes all of a small explored
            // patch. Round 2: the rest where nobody has been yet (explored land if there's no room there).
            for (int round = 1; round <= 2; round++)
            {
                foreach (Stone stone in Stone.All)
                {
                    ZoneSystem.ZoneLocation location = null;
                    foreach (ZoneSystem.ZoneLocation l in zones.m_locations)
                        if (l != null && l.m_prefabName == stone.LocationName) { location = l; break; }
                    if (location == null) continue;
                    int have, done;
                    counts.TryGetValue(stone.Id, out have);
                    placed.TryGetValue(stone.Id, out done);
                    int missing = Plugin.CopiesPerStone.Value - have - done;
                    if (missing <= 0) continue;
                    if (round == 1) missing = 1;
                    for (int copy = 0; copy < missing; copy++)
                    {
                        if (Left(zones)) yield break;
                        Vector3 spot;
                        bool explored;
                        ResetWhy();
                        if (round == 1)
                        {
                            if (!FindExplored(stone, generated, index, stones, random, out spot))
                            {
                                Plugin.Debug("Stones in existing worlds: no spot in explored land for " + stone.Id + " (turned down: " + WhyText() + ")");
                                break;
                            }
                            explored = true;
                        }
                        else
                        {
                            Found found = new Found();
                            // Run here (not as a coroutine of its own), so an error in it is caught like any other.
                            IEnumerator search = FindUnexplored(stone, unexplored, stones, random, found);
                            while (search.MoveNext())
                            {
                                yield return search.Current;
                                if (Left(zones)) yield break;
                            }
                            if (Left(zones)) yield break;
                            spot = found.Spot;
                            if (found.Ok) explored = false;
                            else if (FindExplored(stone, generated, index, stones, random, out spot)) explored = true;
                            else
                            {
                                Plugin.Debug("Stones in existing worlds: no spot anywhere for another " + stone.Id + " (turned down: " + WhyText() + ")");
                                break;
                            }
                        }
                        if (explored)
                        {
                            if (!Build(location, stone, spot, index, random))
                            {
                                if (tell != null) tell("Stones in existing worlds: the game refused to build a stone; stopped (see the log).");
                                yield break; // the world isn't marked: it's tried again next time
                            }
                        }
                        else
                        {
                            registerLocation.Invoke(zones, new object[] { location, spot, false });
                            unexplored.Remove(ZoneSystem.GetZone(spot));
                        }
                        stones.Add(spot);
                        Add(placed, stone.Id);
                        if (explored) Add(placedExplored, stone.Id);
                        yield return null;
                    }
                    yield return null;
                }
            }

            int inExplored = 0, inUnexplored = 0;
            List<string> report = new List<string>();
            foreach (Stone stone in Stone.All)
            {
                int n, e;
                if (!placed.TryGetValue(stone.Id, out n)) continue;
                placedExplored.TryGetValue(stone.Id, out e);
                inExplored += e;
                inUnexplored += n - e;
                report.Add(stone.Id + " " + n + (e > 0 ? " (" + e + " in explored land)" : ""));
            }
            List<string> short_ = new List<string>(), none = new List<string>();
            foreach (Stone stone in Stone.All)
            {
                int have, n;
                counts.TryGetValue(stone.Id, out have);
                placed.TryGetValue(stone.Id, out n);
                if (have + n < Plugin.CopiesPerStone.Value) short_.Add(stone.Id + " " + (have + n));
                if (have + n == 0) none.Add(stone.Id);
            }
            if (short_.Count > 0) Plugin.Log.LogInfo("Stones in existing worlds: no good spot left for every copy of: " + string.Join(", ", short_.ToArray()) + " (stones now in the world)");

            if (Left(zones)) yield break;
            zones.SetGlobalKey(DoneKey);
            if (Plugin.CopiesPerStone.Value > 0) foreach (string id in none) zones.SetGlobalKey(NoSpotKey + id.ToLowerInvariant());
            string summary = report.Count == 0 ? "every god already had its stones; nothing added."
                : "added " + (inExplored + inUnexplored) + " stones, " + inExplored + " in explored land and " + inUnexplored + " where nobody has been yet: " + string.Join(", ", report.ToArray()) + ".";
            Plugin.Log.LogInfo("Stones in existing worlds: " + summary);
            if (tell != null) tell("Stones in existing worlds: " + summary);
        }

        static void Add(Dictionary<string, int> map, string id)
        {
            int n;
            map.TryGetValue(id, out n);
            map[id] = n + 1;
        }

        // Builds the stone at once in a zone that already exists, as the game does when it generates a
        // zone: the location is registered as placed and a location proxy (saved with the world) is made.
        // false if the game refused (then nothing was changed, and no more are tried).
        static bool Build(ZoneSystem.ZoneLocation location, Stone stone, Vector3 spot, Index index, System.Random random)
        {
            ZoneSystem zones = ZoneSystem.instance;
            Vector2s zone = ZoneSystem.GetZone(spot);
            try
            {
                registerLocation.Invoke(zones, new object[] { location, spot, true });
                Quaternion rotation = Quaternion.Euler(0f, random.Next(16) * 22.5f, 0f);
                spawnLocation.Invoke(zones, new object[] { location, random.Next(), spot, rotation, ZoneSystem.SpawnMode.Full, new List<GameObject>(), false });
            }
            catch (System.Exception e)
            {
                ZoneSystem.LocationInstance instance;
                if (zones.m_locationInstances.TryGetValue(zone, out instance) && instance.m_location == location) zones.m_locationInstances.Remove(zone);
                Plugin.Log.LogError("Stones in existing worlds: the game refused to build " + stone.Id + "; stopping. " + e);
                return false;
            }
            // Natural things right in the ring go (never a player's piece: those were kept 50 m away). The
            // list was made at the start, and the game reuses its records: each is checked again first.
            int removed = 0;
            foreach (ZDO zdo in new List<ZDO>(Near(index.Nature, spot, RingClear)))
            {
                if (!zdo.IsValid()) continue;
                Thing kind = KindOf(zdo.GetPrefab());
                Vector3 q = zdo.GetPosition();
                if ((kind != Thing.Natural && kind != Thing.BigRock) || new Vector2(q.x - spot.x, q.z - spot.z).sqrMagnitude > RingClear * RingClear) continue;
                if (!zdo.IsOwner()) zdo.SetOwner(ZDOMan.GetSessionID());
                ZDOMan.instance.DestroyZDO(zdo);
                removed++;
            }
            Plugin.Debug("Stones in existing worlds: built " + stone.Id + " at " + spot.ToString("F0") + " in explored land (" + removed + " trees/rocks cleared)");
            return true;
        }

        // ---- where ----

        // Ground that suits the stone: its land (well inside it), the right height above the sea, fairly
        // flat around, no lava, away from other stones and from the game's other locations.
        // Why spots were turned down, counted for the log (DebugLog), so a land with no stone can be explained.
        enum Why { Building, Height, Land, NearStone, NearPlace, LandEdge, Slope, Lava, BigRock, Terraformed, Count }
        static readonly int[] why = new int[(int)Why.Count];

        static void ResetWhy() { System.Array.Clear(why, 0, why.Length); }

        static string WhyText()
        {
            List<string> parts = new List<string>();
            for (int i = 0; i < why.Length; i++)
                if (why[i] > 0) parts.Add(((Why)i).ToString() + " " + why[i]);
            return parts.Count == 0 ? "no spots looked at" : string.Join(", ", parts.ToArray());
        }

        static bool No(Why reason)
        {
            why[(int)reason]++;
            return false;
        }

        // Metres up and down within 12 m: as in a new world (StoneBuilder; on a steeper place it stood in a pit).
        internal static float MaxSlope(Stone stone) { return stone.Biome == Heightmap.Biome.Mountain ? 2.5f : 1.8f; }

        static bool Suits(Stone stone, Vector3 p, List<Vector3> stones, out float height)
        {
            WorldGenerator world = WorldGenerator.instance;
            height = world.GetHeight(p.x, p.z);
            float altitude = height - 30f; // above the sea
            float min = stone.Coast ? 0.6f : stone.Biome == Heightmap.Biome.Swamp ? 0.1f : 1f;
            float max = stone.Coast ? 4f : 1000f;
            if (altitude < min || altitude > max) return No(Why.Height);
            if ((world.GetBiome(p) & stone.Biome) == 0) return No(Why.Land);
            // Cheap checks first: other stones, the game's own locations (dungeons, villages, ruins...).
            float spacing = Plugin.StoneSpacing.Value;
            foreach (Vector3 s in stones)
                if (new Vector2(s.x - p.x, s.z - p.z).sqrMagnitude < spacing * spacing) return No(Why.NearStone);
            Vector2s zone = ZoneSystem.GetZone(p);
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    ZoneSystem.LocationInstance other;
                    if (!ZoneSystem.instance.m_locationInstances.TryGetValue(new Vector2s(zone.x + dx, zone.y + dy), out other) || other.m_location == null) continue;
                    if (dx == 0 && dy == 0) return No(Why.NearPlace); // one location per zone
                    float keep = Mathf.Max(other.m_location.m_exteriorRadius, other.m_location.m_interiorRadius) + 20f;
                    if (new Vector2(other.m_position.x - p.x, other.m_position.z - p.z).sqrMagnitude < keep * keep) return No(Why.NearPlace);
                }
            if (!stone.Coast)
                for (int i = 0; i < 4; i++)
                {
                    float rad = i * Mathf.PI / 2f;
                    if ((world.GetBiome(p + new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * 24f) & stone.Biome) == 0) return No(Why.LandEdge);
                }
            float low = height, high = height;
            for (int ring = 1; ring <= 2; ring++)
                for (int i = 0; i < 8; i++)
                {
                    float rad = (i * 45f + ring * 22.5f) * Mathf.Deg2Rad;
                    float h = world.GetHeight(p.x + Mathf.Sin(rad) * ring * 6f, p.z + Mathf.Cos(rad) * ring * 6f);
                    low = Mathf.Min(low, h);
                    high = Mathf.Max(high, h);
                    if (high - low > MaxSlope(stone)) return No(Why.Slope);
                }
            if (LavaCheck.NearLava(p)) return No(Why.Lava);
            return true;
        }

        // The ground here is worked out from the world's seed, which doesn't know what players dug or
        // levelled. The game keeps that per zone; a spot whose ring reaches into such a zone is skipped.
        static bool NearTerraformed(Index index, Vector3 p)
        {
            if (index.Terraformed.Count == 0) return false;
            const float reach = 16f;
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                    if (index.Terraformed.Contains(ZoneSystem.GetZone(p + new Vector3(dx * reach, 0f, dz * reach)))) return true;
            return false;
        }

        static float BigRockRadius(Stone stone)
        {
            return (stone.Biome & (Heightmap.Biome.AshLands | Heightmap.Biome.Mountain | Heightmap.Biome.DeepNorth)) != 0 ? 26f : 14f;
        }

        // The best spot in land players have been to: no building near, no big rock near, and the fewest
        // trees and rocks in the way.
        static bool FindExplored(Stone stone, HashSet<Vector2s> generated, Index index, List<Vector3> stones, System.Random random, out Vector3 spot)
        {
            spot = Vector3.zero;
            float best = float.MaxValue;
            float bigRocks = BigRockRadius(stone);
            // The explored zones of the stone's land, in a random order; a big world has thousands, so
            // only a few hundred are looked at, and the search stops once it has enough good spots.
            List<Vector2s> candidates = new List<Vector2s>();
            foreach (Vector2s zone in generated)
                if (stone.Coast || (WorldGenerator.instance.GetBiome(ZoneSystem.GetZonePos(zone)) & stone.Biome) != 0) candidates.Add(zone);
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                Vector2s swap = candidates[i]; candidates[i] = candidates[j]; candidates[j] = swap;
            }
            int good = 0;
            for (int z = 0; z < candidates.Count && z < 600 && good < 30; z++)
            {
                Vector3 center = ZoneSystem.GetZonePos(candidates[z]);
                for (int tries = 0; tries < 3; tries++)
                {
                    Vector3 p = center + new Vector3((float)random.NextDouble() * 48f - 24f, 0f, (float)random.NextDouble() * 48f - 24f);
                    bool blocked = false;
                    foreach (ZDO building in Near(index.Buildings, p, BuildingDistance)) { blocked = true; break; }
                    if (blocked) { No(Why.Building); continue; }
                    if (NearTerraformed(index, p)) { No(Why.Terraformed); continue; }
                    float height;
                    if (!Suits(stone, p, stones, out height)) continue;
                    p.y = height;
                    float score = 0f;
                    foreach (ZDO thing in Near(index.Nature, p, bigRocks))
                    {
                        if (KindOf(thing.GetPrefab()) == Thing.BigRock) { blocked = true; No(Why.BigRock); break; }
                        Vector3 q = thing.GetPosition();
                        if (new Vector2(q.x - p.x, q.z - p.z).sqrMagnitude <= NaturalScoreRadius * NaturalScoreRadius) score += 1f;
                    }
                    if (blocked) continue;
                    good++;
                    if (score >= best) continue;
                    best = score;
                    spot = p;
                }
            }
            return best < float.MaxValue;
        }

        // A random good spot where nobody has been yet (the game builds it when somebody gets there), from
        // the zones of the stone's land (for the shore stone: land and sea zones, the shore is between).
        // Bumpy lands (mountains, the Mistlands) have few flat spots, so every zone of the land may be
        // looked at; it runs a slice at a time so the game doesn't stop.
        class Found
        {
            internal bool Ok;
            internal Vector3 Spot;
        }

        static IEnumerator FindUnexplored(Stone stone, Dictionary<Vector2s, Heightmap.Biome> unexplored, List<Vector3> stones, System.Random random, Found result)
        {
            result.Ok = false;
            Heightmap.Biome lands = stone.Coast ? stone.Biome | Heightmap.Biome.Ocean : stone.Biome;
            List<Vector2s> candidates = new List<Vector2s>();
            foreach (KeyValuePair<Vector2s, Heightmap.Biome> pair in unexplored)
                if ((pair.Value & lands) != 0 && !ZoneSystem.instance.m_locationInstances.ContainsKey(pair.Key)) candidates.Add(pair.Key);
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                Vector2s swap = candidates[i]; candidates[i] = candidates[j]; candidates[j] = swap;
            }
            for (int z = 0; z < candidates.Count; z++)
            {
                Vector3 center = ZoneSystem.GetZonePos(candidates[z]);
                for (int tries = 0; tries < 5; tries++)
                {
                    Vector3 p = center + new Vector3((float)random.NextDouble() * 48f - 24f, 0f, (float)random.NextDouble() * 48f - 24f);
                    float height;
                    if (!Suits(stone, p, stones, out height)) continue;
                    p.y = height;
                    result.Spot = p;
                    result.Ok = true;
                    yield break;
                }
                if (z % 150 == 149) yield return null;
            }
        }
    }
}
