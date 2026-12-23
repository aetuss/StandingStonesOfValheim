using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Jotunn.Managers;
using Jotunn.Utils;
using UnityEngine;

// Thunderstore asks mods made with AI to say so here and in the README.
[assembly: System.Reflection.AssemblyMetadata("AI_Assisted_Creation", "This assembly was fully created with the assistance of Generative AI: the code was written by Claude (Anthropic) through Claude Code.")]
[assembly: System.Reflection.AssemblyMetadata("AI_Model_Vendor", "Anthropic")]

namespace StandingStonesOfValheim
{
    [BepInPlugin(Guid, ModName, Version)]
    [BepInDependency("com.jotunn.jotunn")]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Minor)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "StandingStonesOfValheim";
        public const string ModName = "StandingStonesOfValheim";
        public const string Version = "1.2.0";

        internal static ConfigEntry<int> CopiesPerStone;
        internal static ConfigEntry<float> StoneSpacing;
        internal static ConfigEntry<bool> PlaceInExistingWorlds;
        internal static ConfigEntry<KeyboardShortcut> DailyKey;
        internal static ConfigEntry<bool> TrialsOn;
        internal static ConfigEntry<bool> MapPinsOn;
        internal static ConfigEntry<float> MapPinDistance;
        internal static ConfigEntry<bool> SecondSlotOn;
        internal static ConfigEntry<int> SecondSlotBound;
        internal static ConfigEntry<string> SecondSlotBoss;
        internal static ConfigEntry<float> SecondSlotStrength;
        internal static ConfigEntry<bool> DebugLog;

        internal static BepInEx.Logging.ManualLogSource Log;
        internal static Plugin Instance;

        // At the end of every setting's description: whose it is, and when a change counts.
        internal const string ServerNow = " [Server: set by the host or a server admin, the same for everyone. Counts at once.]";
        const string ServerPlacing = " [Server: set by the host or a server admin. Counts for the next world made and the next time missing stones are added; stones already placed stay.]";
        const string ServerLoad = " [Server: set by the host or a server admin. Turned on, it counts at once (about ten seconds later); turned off, the next time a world is loaded.]";
        const string Yours = " [Yours: each player sets their own. Counts at once.]";

        void Awake()
        {
            Log = Logger;
            Instance = this;
            StoneModels.Begin();

            CopiesPerStone = Config.Bind("1 - World generation", "CopiesPerStone", 3,
                new ConfigDescription("How many of each god's stone a world has. The game tries this many when a world is made; in an older world the missing ones are added once (see PlaceInExistingWorlds). A copy that finds no good spot is left out." + ServerPlacing,
                    new AcceptableValueRange<int>(1, 10), Admin()));
            StoneSpacing = Config.Bind("1 - World generation", "StoneSpacing", 400f,
                new ConfigDescription("The least distance in metres between any two standing stones." + ServerPlacing,
                    new AcceptableValueRange<float>(100f, 3000f), Admin()));
            PlaceInExistingWorlds = Config.Bind("1 - World generation", "PlaceInExistingWorlds", true,
                new ConfigDescription("In a world made before this mod (or missing some stones), the server adds the missing stones once, after the world loads: one of each god's in land already explored (on open, fairly flat ground away from players' buildings and the game's own places), the rest in land nobody has been to yet. Then the world is marked, so it doesn't happen again. ssov_placestones (devcommands) runs it again by hand." + ServerLoad,
                    null, Admin()));
            TrialsOn = Config.Bind("3 - Trials and second slot", "Trials", true,
                new ConfigDescription("A stone sleeps until you pass its god's trial (given the first time you touch it); only then can you choose it or bind it to the rune altar. Stones found before the trials came are awake. false: every found stone is awake." + ServerNow,
                    null, Admin()));
            SecondSlotOn = Config.Bind("3 - Trials and second slot", "SecondSlot", true,
                new ConfigDescription("A second slot for a second stone (of another kind), opened by binding stones and beating a boss (below)." + ServerNow, null, Admin()));
            SecondSlotBound = Config.Bind("3 - Trials and second slot", "SecondSlotBoundStones", 10,
                new ConfigDescription("How many stones must be bound to the rune altar to open the second slot. A character who has opened it keeps it." + ServerNow, new AcceptableValueRange<int>(0, 20), Admin()));
            SecondSlotBoss = Config.Bind("3 - Trials and second slot", "SecondSlotBossKey", "defeated_bonemass",
                new ConfigDescription("The world key of the boss that must be beaten to open the second slot (defeated_eikthyr, defeated_gdking, defeated_bonemass, defeated_dragon, defeated_goblinking, defeated_queen, defeated_fader). Empty: no boss needed." + ServerNow,
                    null, Admin()));
            SecondSlotStrength = Config.Bind("3 - Trials and second slot", "SecondSlotStrength", 50f,
                new ConfigDescription("How much of its benefits (percent) the stone in the second slot gives. Its cost is always in full." + ServerNow,
                    new AcceptableValueRange<float>(0f, 100f), Admin()));
            MapPinsOn = Config.Bind("4 - Map", "StonesOnMap", true,
                "A standing stone you've come near shows on your map with a white rune (like the game's traders), and stays there. false: no stone shows; the ones seen come back when it's on again." + Yours);
            MapPinDistance = Config.Bind("4 - Map", "StonesOnMapDistance", 50f,
                new ConfigDescription("How near (metres) you must come to a stone for it to show on your map." + Yours, new AcceptableValueRange<float>(10f, 100f)));
            DailyKey = Config.Bind("2 - Keys", "DailyPowerKey", new KeyboardShortcut(KeyCode.H),
                "The key that calls your power stone's daily power (Freyja's, Mimir's or Hermod's). Ignored while Alt is held, so Alt+H stays free for other mods." + Yours);
            DebugLog = Config.Bind("9 - Debug", "DebugLog", false,
                "Writes what the mod does to the BepInEx log. Useful when reporting a problem. How the stones were built is only written if it was on when the game started." + Yours);
            Stone.BindConfig(Config);

            Texts.LoadOwn();
            gameObject.AddComponent<StoneUpdater>();
            PrefabManager.OnVanillaPrefabsAvailable += OnVanillaPrefabs;
            ZoneManager.OnVanillaLocationsAvailable += OnVanillaLocations;

            // Each patch on its own: if a game update renames one method, only that part stops working (and
            // says so in the log), not the whole mod.
            Harmony harmony = new Harmony(Guid);
            foreach (System.Type type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
            {
                try { harmony.CreateClassProcessor(type).Patch(); }
                catch (System.Exception e) { Log.LogError("Couldn't patch " + type.Name + " (a game update may have changed it); that part of the mod won't work. " + e.Message); }
            }
        }

        // Values that change the game for everyone come from the server (Jötunn syncs them to the players).
        internal static ConfigurationManagerAttributes Admin()
        {
            return new ConfigurationManagerAttributes { IsAdminOnly = true };
        }

        void OnVanillaPrefabs()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= OnVanillaPrefabs;
            StoneEffects.Register();
            RuneAltar.Register();
        }

        void OnVanillaLocations()
        {
            ZoneManager.OnVanillaLocationsAvailable -= OnVanillaLocations;
            StoneBuilder.RegisterLocations();
        }

        internal static void Debug(string message)
        {
            if (DebugLog.Value) Log.LogInfo(message);
        }
    }
}
