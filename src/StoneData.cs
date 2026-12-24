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
        const string Active2Key = "SSoV_Active2";
        const string Slot2Key = "SSoV_Slot2";         // "1": the second slot is open for this character
        const string AwakeKey = "SSoV_Awake";         // stones whose trial this character has passed
        const string TrialPrefix = "SSoV_Trial_";     // a trial's progress
        const string TrialsSinceKey = "SSoV_Trials";  // "1": stones found before the trials came are awake

        static string Get(Player player, string key)
        {
            string value;
            return player != null && player.m_customData.TryGetValue(key, out value) ? value : "";
        }

        // Goes up with every change, for what only has to look when something changed (AltarBowls).
        internal static int Changes { get; private set; }

        static void Set(Player player, string key, string value)
        {
            if (player == null) return;
            Changes++;
            if (string.IsNullOrEmpty(value)) player.m_customData.Remove(key);
            else player.m_customData[key] = value;
        }

        internal static Stone Active(Player player)
        {
            return Stone.Find(Get(player, ActiveKey));
        }

        // The stone in the second slot (kept even while the slot is turned off; SecondSlot decides if it counts).
        internal static Stone Active2(Player player)
        {
            return Stone.Find(Get(player, Active2Key));
        }

        // Chosen in either slot (the second one only while it's open and counts).
        internal static bool IsActive(Player player, string id)
        {
            return Get(player, ActiveKey) == id || (Get(player, Active2Key) == id && SecondSlot.Counts(player));
        }

        internal static bool IsActive1(Player player, string id)
        {
            return Get(player, ActiveKey) == id;
        }

        internal static void SetActive(Player player, Stone stone)
        {
            Set(player, ActiveKey, stone != null ? stone.Id : "");
            if (stone != null) SetLetGo(player, false);
        }

        // "1": no stone is chosen because the player let go of it (the altar's bowls stay empty then).
        const string LetGoKey = "SSoV_LetGo";
        internal static bool LetGo(Player player) { return Get(player, LetGoKey) == "1"; }
        internal static void SetLetGo(Player player, bool value) { Set(player, LetGoKey, value ? "1" : ""); }

        internal static void SetActive2(Player player, Stone stone)
        {
            Set(player, Active2Key, stone != null ? stone.Id : "");
        }

        internal static bool Slot2Open(Player player) { return Get(player, Slot2Key) == "1"; }
        internal static void OpenSlot2(Player player) { Set(player, Slot2Key, "1"); }

        // ---- trials ----

        internal static List<string> Awake(Player player) { return List(player, AwakeKey); }
        internal static bool IsAwake(Player player, string id) { return Awake(player).Contains(id); }

        internal static void AddAwake(Player player, string id)
        {
            List<string> ids = Awake(player);
            if (!ids.Contains(id)) ids.Add(id);
            Set(player, AwakeKey, string.Join(",", ids.ToArray()));
            Set(player, TrialPrefix + id, "");
            // Mimir's trial kept the runestones read in this world; not needed once he's awake.
            if (id == "Mimir") ClearRunesRead(player);
        }

        internal static float TrialProgress(Player player, string id)
        {
            float value;
            return float.TryParse(Get(player, TrialPrefix + id), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value) ? value : 0f;
        }

        internal static void SetTrialProgress(Player player, string id, float value)
        {
            Set(player, TrialPrefix + id, value > 0f ? value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : "");
        }

        // The trials came with 1.2.0: a character's stones found before that are awake, once.
        internal static void AwakenOldFinds(Player player)
        {
            if (Get(player, TrialsSinceKey) == "1") return;
            foreach (string id in Found(player)) AddAwake(player, id);
            Set(player, OldFindsKey, Get(player, FoundKey)); // (they go on the map in each world: OldFinds)
            Set(player, TrialsSinceKey, "1");
        }

        // The gods whose stones were found before 1.2.0, and the worlds where those have gone on the map.
        const string OldFindsKey = "SSoV_OldFinds";
        const string OldFindsDoneKey = "SSoV_OldFindsOnMap";

        internal static string OldFinds(Player player) { return Get(player, OldFindsKey); }
        internal static bool OldFindsWait(Player player) { return Get(player, OldFindsKey).Length > 0 && World() != "@0" && Get(player, OldFindsDoneKey + World()).Length == 0; }
        internal static void OldFindsDone(Player player) { Set(player, OldFindsDoneKey + World(), "1"); }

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
            SetLetGo(player, false);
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

        // Mimir's trial: the game's runestones this character has read in this world ("x:z;..."). true if new.
        const string RunesKey = "SSoV_Runes";

        internal static bool AddRuneRead(Player player, string at)
        {
            string list = Get(player, RunesKey + World());
            if ((";" + list + ";").Contains(";" + at + ";")) return false;
            Set(player, RunesKey + World(), list.Length == 0 ? at : list + ";" + at);
            return true;
        }

        // Every world's list of read runestones.
        static void ClearRunesRead(Player player)
        {
            List<string> keys = new List<string>();
            foreach (string key in player.m_customData.Keys)
                if (key.StartsWith(RunesKey)) keys.Add(key);
            Changes++;
            foreach (string key in keys) player.m_customData.Remove(key);
        }

        // The stones this character has come near in this world, for the map: "Tyr:120:-340;Hel:...".
        const string SeenKey = "SSoV_Seen";

        internal static string SeenHere(Player player)
        {
            return Get(player, SeenKey + World());
        }

        internal static void SetSeenHere(Player player, string value)
        {
            Set(player, SeenKey + World(), value);
        }

        // Where the last stone read in this world pointed: "Frigg:1:2" (its stone, the direction, how far).
        const string HintKey = "SSoV_Hint";

        internal static string Hint(Player player) { return Get(player, HintKey + World()); }
        internal static void SetHint(Player player, string value) { Set(player, HintKey + World(), value); }

        // The gods whose stones have told this character the way across the screen: after that, in the corner.
        const string PointedKey = "SSoV_Pointed";
        internal static bool HasPointed(Player player, string id) { return List(player, PointedKey).Contains(id); }

        internal static void AddPointed(Player player, string id)
        {
            List<string> ids = List(player, PointedKey);
            if (ids.Contains(id)) return;
            ids.Add(id);
            Set(player, PointedKey, string.Join(",", ids.ToArray()));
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
            Changes++;
            foreach (string key in keys) player.m_customData.Remove(key);
            Set(player, TrialsSinceKey, "1"); // a fresh start: stones found from now on have their trials
        }
    }
}
