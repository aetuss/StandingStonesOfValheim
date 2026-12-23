using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // Like the game's traders: once a character comes near a standing stone, it shows on their map with a
    // white rune, and stays there. Each character has their own (per world); the pins aren't the map's own
    // saved pins, so they can't be removed by hand and don't fill the pin list.
    static class MapPins
    {
        static readonly Dictionary<string, Minimap.PinData> pins = new Dictionary<string, Minimap.PinData>();
        static Minimap pinsOn;
        static Player pinsFor;
        static string pinnedList;
        static float next;

        // Stones around the player right now (each StandingStone adds itself while it's loaded).
        internal static readonly List<StandingStone> Loaded = new List<StandingStone>();

        internal static void Changed() { pinnedList = null; next = 0f; }

        internal static void Tick()
        {
            Player player = Player.m_localPlayer;
            Minimap map = Minimap.instance;
            if (player == null || map == null || !Plugin.MapPinsOn.Value)
            {
                Clear();
                return;
            }
            if (Time.time < next) return;
            next = Time.time + 1f;
            if (!OldFinds.HasMap(map)) return; // (pins put on before that would go when the map is read)
            if (map != pinsOn || player != pinsFor)
            {
                // Another game or character: the old pins went with the old map. (The same map after a quick respawn:
                // they come off it first.)
                Clear();
                pinsOn = map;
                pinsFor = player;
                pinnedList = null;
            }

            OldFinds.Tick(player, map);

            // Stones near enough are seen.
            float reach = Plugin.MapPinDistance.Value;
            foreach (StandingStone stone in Loaded)
            {
                if (stone == null || string.IsNullOrEmpty(stone.m_stoneId)) continue;
                Vector3 p = stone.transform.position;
                if (Vector3.Distance(p, player.transform.position) > reach) continue;
                if (See(player, stone.m_stoneId, p)) Plugin.Debug("Map: " + stone.m_stoneId + "'s stone at " + p.ToString("F0") + " seen");
            }
            string seen = StoneData.SeenHere(player);
            if (seen != pinnedList) Rebuild(map, seen);
        }

        // On this character's map from now on; false if it was already (the same stone, give or take a step).
        internal static bool See(Player player, string id, Vector3 p)
        {
            string seen = StoneData.SeenHere(player);
            string key = Key(id, p);
            if ((";" + seen + ";").Contains(";" + key + ";")) return false;
            foreach (string known in seen.Split(';'))
            {
                string[] parts = known.Split(':');
                int x, z;
                if (parts.Length == 3 && parts[0] == id && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out x) &&
                    int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out z) && Mathf.Abs(x - p.x) < 4f && Mathf.Abs(z - p.z) < 4f) return false;
            }
            StoneData.SetSeenHere(player, seen.Length == 0 ? key : seen + ";" + key);
            return true;
        }

        // "Tyr:120:-340", whole metres: the same stone always gives the same key.
        static string Key(string id, Vector3 p)
        {
            return id + ":" + Mathf.RoundToInt(p.x).ToString(CultureInfo.InvariantCulture) + ":" + Mathf.RoundToInt(p.z).ToString(CultureInfo.InvariantCulture);
        }

        static void Rebuild(Minimap map, string seen)
        {
            pinnedList = seen;
            HashSet<string> wanted = new HashSet<string>();
            foreach (string key in seen.Split(';'))
            {
                if (key.Length == 0) continue;
                wanted.Add(key);
                if (pins.ContainsKey(key)) continue;
                string[] parts = key.Split(':');
                Stone stone = parts.Length == 3 ? Stone.Find(parts[0]) : null;
                int x, z;
                if (stone == null || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out x) ||
                    !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out z)) continue;
                // Drawn like the game's own location icons (a trader's): no name, the icon set right away.
                Minimap.PinData pin = map.AddPin(new Vector3(x, 0f, z), Minimap.PinType.None, "", false, false);
                pin.m_icon = Runes.MapIcon(stone);
                pin.m_doubleSize = true;
                pins[key] = pin;
            }
            List<string> gone = new List<string>();
            foreach (string key in pins.Keys)
                if (!wanted.Contains(key)) gone.Add(key);
            foreach (string key in gone)
            {
                map.RemovePin(pins[key]);
                pins.Remove(key);
            }
        }

        static void Clear()
        {
            if (pins.Count > 0 && Minimap.instance != null && Minimap.instance == pinsOn)
                foreach (Minimap.PinData pin in pins.Values) Minimap.instance.RemovePin(pin);
            pins.Clear();
            pinnedList = null;
        }
    }
}
