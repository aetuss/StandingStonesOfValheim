using System.Collections.Generic;

namespace StandingStonesOfValheim
{
    // What one character knows of the stones, saved with the character (Player.m_customData), so it goes
    // with them from world to world like their skills: the chosen stone, the stones they have found and
    // those bound to their rune altar, Hel's mark and when they last used a daily power.
    static class StoneData
    {
        const string ActiveKey = "SSoV_Active";
        const string FoundKey = "SSoV_Found";
        const string BoundKey = "SSoV_Bound";
        const string MarkKey = "SSoV_HelMarkUntil";
        const string DailyPrefix = "SSoV_Daily_";

        static string Get(Player player, string key)
        {
            string value;
            return player != null && player.m_customData.TryGetValue(key, out value) ? value : "";
        }

        static void Set(Player player, string key, string value)
        {
            if (player == null) return;
            if (string.IsNullOrEmpty(value)) player.m_customData.Remove(key);
            else player.m_customData[key] = value;
        }

        internal static Stone Active(Player player)
        {
            return Stone.Find(Get(player, ActiveKey));
        }

        internal static bool IsActive(Player player, string id)
        {
            return Get(player, ActiveKey) == id;
        }

        internal static void SetActive(Player player, Stone stone)
        {
            Set(player, ActiveKey, stone != null ? stone.Id : "");
        }

        static List<string> List(Player player, string key)
        {
            List<string> ids = new List<string>();
            foreach (string id in Get(player, key).Split(','))
                if (Stone.Find(id) != null && !ids.Contains(id)) ids.Add(id);
            return ids;
        }

        internal static List<string> Found(Player player) { return List(player, FoundKey); }
        internal static List<string> Bound(Player player) { return List(player, BoundKey); }
        internal static bool HasFound(Player player, string id) { return Found(player).Contains(id); }
        internal static bool HasBound(Player player, string id) { return Bound(player).Contains(id); }

        // true the first time.
        internal static bool AddFound(Player player, string id)
        {
            List<string> ids = Found(player);
            if (ids.Contains(id)) return false;
            ids.Add(id);
            Set(player, FoundKey, string.Join(",", ids.ToArray()));
            return true;
        }

        internal static void AddBound(Player player, string id)
        {
            List<string> ids = Bound(player);
            if (ids.Contains(id)) return;
            ids.Add(id);
            Set(player, BoundKey, string.Join(",", ids.ToArray()));
        }

        // Hel's mark and the daily powers count in a world's time, but the character goes from world to world.
        // So each world has its own entry ("SSoV_Daily_Freyja@<world>"): another world's doesn't count, and
        // it's still there when the character goes back. 1.1.0 saved one entry with no world; it's read
        // while this world has none of its own, and dropped when this world gets one.
        static string World()
        {
            // A client gets the world from the server when it connects; until then there's none.
            long uid = 0;
            try { uid = ZNet.instance != null ? ZNet.instance.GetWorldUID() : 0; }
            catch (System.NullReferenceException) { }
            return "@" + uid.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // This world's value for key; legacy: it's 1.1.0's entry (which may be another world's).
        static string ThisWorld(Player player, string key, out bool legacy)
        {
            string value = Get(player, key + World());
            legacy = value.Length == 0 && Get(player, key).Length > 0;
            return legacy ? Get(player, key) : value;
        }

        static void SetThisWorld(Player player, string key, string value)
        {
            Set(player, key, "");
            Set(player, key + World(), value);
        }

        // Hel's mark lasts until this world time (seconds); 0 or past: no mark (or it's another world's).
        internal static double MarkUntil(Player player)
        {
            bool legacy;
            double until;
            if (!double.TryParse(ThisWorld(player, MarkKey, out legacy), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out until)) return 0;
            // A mark never lasts more than a day; an old one (no world) further off than that came from
            // another world.
            if (legacy && ZNet.instance != null && EnvMan.instance != null && until - ZNet.instance.GetTimeSeconds() > EnvMan.instance.m_dayLengthSec * 1.1) return 0;
            return until;
        }

        internal static void SetMarkUntil(Player player, double until)
        {
            SetThisWorld(player, MarkKey, until > 0 ? until.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : "");
        }

        // The in-game day of this world a daily power was last used on, -1 for never (or not in this world).
        internal static int LastDaily(Player player, string id)
        {
            bool legacy;
            int day;
            return int.TryParse(ThisWorld(player, DailyPrefix + id, out legacy), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out day) ? day : -1;
        }

        internal static void SetLastDaily(Player player, string id, int day)
        {
            SetThisWorld(player, DailyPrefix + id, day.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        // Everything the mod saved on this character, in every world.
        internal static void Reset(Player player)
        {
            if (player == null) return;
            List<string> keys = new List<string>();
            foreach (string key in player.m_customData.Keys)
                if (key.StartsWith("SSoV_", System.StringComparison.Ordinal)) keys.Add(key);
            foreach (string key in keys) player.m_customData.Remove(key);
        }
    }
}
