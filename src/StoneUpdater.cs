using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // Runs every frame on the plugin's object, for the things a stone does over time.
    class StoneUpdater : MonoBehaviour
    {
        void Update()
        {
            Heimdall.Tick();
            DailyPower.Tick();
            EffectKeeper.Tick();
            Trials.Tick();
            MapPins.Tick();
            AltarPanel.Tick();
            ExistingWorlds.Tick();
        }
    }

    // Heimdall: enemies that have you as their target, near enough, show as red dots on the minimap (and
    // the big map) while they come for you.
    static class Heimdall
    {
        static readonly Dictionary<BaseAI, Minimap.PinData> pins = new Dictionary<BaseAI, Minimap.PinData>();
        static readonly HashSet<BaseAI> seen = new HashSet<BaseAI>(); // reused every scan
        static readonly List<BaseAI> gone = new List<BaseAI>();
        static float nextScan;

        internal static void Tick()
        {
            Player player = Player.m_localPlayer;
            if (player == null || Minimap.instance == null || !StoneEffects.LocalHas("Heimdall"))
            {
                Clear();
                return;
            }
            if (Time.time >= nextScan)
            {
                nextScan = Time.time + 0.25f;
                Scan(player);
            }
            foreach (KeyValuePair<BaseAI, Minimap.PinData> pair in pins)
                if (pair.Key != null) pair.Value.m_pos = pair.Key.transform.position;
        }

        static void Scan(Player player)
        {
            float range = Stone.Find("Heimdall").V(0);
            seen.Clear();
            foreach (BaseAI ai in BaseAI.BaseAIInstances)
            {
                if (ai == null || Vector3.Distance(ai.transform.position, player.transform.position) > range) continue;
                Character character = ai.GetComponent<Character>();
                if (character == null || character.IsDead() || character.IsTamed()) continue;
                if (!ComingFor(ai, character, player)) continue;
                seen.Add(ai);
            }
            gone.Clear();
            foreach (BaseAI ai in pins.Keys)
                if (ai == null || !seen.Contains(ai)) gone.Add(ai);
            foreach (BaseAI ai in gone)
            {
                Minimap.instance.RemovePin(pins[ai]);
                pins.Remove(ai);
            }
            foreach (BaseAI ai in seen)
            {
                if (pins.ContainsKey(ai)) continue;
                Minimap.PinData pin = Minimap.instance.AddPin(ai.transform.position, Minimap.PinType.Icon3, "", false, false);
                pin.m_icon = Runes.Dot(); // before the map draws it (next frame)
                pins[ai] = pin;
            }
        }

        // A creature's target is only known on the game that runs it (its owner). In multiplayer another
        // player's game may run it; then the game only shares that it has a target: it counts as coming for
        // this player if it's hostile to them and they are the player closest to it.
        static bool ComingFor(BaseAI ai, Character character, Player player)
        {
            ZNetView view = ai.GetComponent<ZNetView>();
            if (view == null || !view.IsValid()) return false;
            if (view.IsOwner()) return ai.GetTargetCreature() == player;
            return ai.HaveTarget() && BaseAI.IsEnemy(character, player) && Player.GetClosestPlayer(ai.transform.position, 200f) == player;
        }

        static void Clear()
        {
            if (pins.Count == 0) return;
            if (Minimap.instance != null)
                foreach (Minimap.PinData pin in pins.Values) Minimap.instance.RemovePin(pin);
            pins.Clear();
        }
    }

    // The daily power key (H by default, rebindable): calls the chosen stone's power if it has one to call
    // (Freyja's, Mimir's, Hermod's). Not while typing, in a menu or the inventory, and not with Alt held (other mods use
    // Alt+H).
    static class DailyPower
    {
        static readonly System.Reflection.MethodInfo takeInput = AccessTools.Method(typeof(Player), "TakeInput");

        internal static string KeyText()
        {
            return Plugin.DailyKey.Value.ToString();
        }

        internal static void Tick()
        {
            Player player = Player.m_localPlayer;
            if (player == null) return;
            if (!PadPressed())
            {
                if (!Pressed(Plugin.DailyKey.Value)) return;
                bool altInShortcut = false;
                foreach (KeyCode modifier in Plugin.DailyKey.Value.Modifiers)
                    if (modifier == KeyCode.LeftAlt || modifier == KeyCode.RightAlt || modifier == KeyCode.AltGr) altInShortcut = true;
                if (!altInShortcut && (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) || Input.GetKey(KeyCode.AltGr))) return;
            }
            if (AltarPanel.IsOpen || player.IsDead() || (takeInput != null && !(bool)takeInput.Invoke(player, null))) return;
            Powers.CallDaily(player);
        }

        // On a gamepad: the Forsaken power button with the alternate-actions button held. The game itself
        // skips its Forsaken power while that button is held (Player.Update), so the two don't clash.
        static bool PadPressed()
        {
            return ZInput.IsGamepadActive() && ZInput.GetButton("JoyAltKeys") && ZInput.GetButtonDown("JoyGP");
        }

        // The key went down now, with the shortcut's modifiers (if any) held. Unlike KeyboardShortcut.IsDown,
        // other keys held at the same time (W while running, Shift, Space) don't stop it.
        static bool Pressed(BepInEx.Configuration.KeyboardShortcut shortcut)
        {
            if (shortcut.MainKey == KeyCode.None || !Input.GetKeyDown(shortcut.MainKey)) return false;
            foreach (KeyCode modifier in shortcut.Modifiers)
                if (!Input.GetKey(modifier)) return false;
            return true;
        }
    }

    // Anything that clears a player's status effects in the middle of a game (another mod, a console
    // command) would also take the chosen stone's effect off until the next respawn. Every two seconds the
    // stone's effect (and Hel's mark) is put back if it's missing.
    static class EffectKeeper
    {
        static float next;
        static Player seen;

        internal static void Tick()
        {
            Player player = Player.m_localPlayer;
            if (player == null) return;
            // A new player object (login, respawn): the game's own spawn puts the effects on first (with
            // its messages); this only checks after that.
            if (player != seen)
            {
                seen = player;
                next = Time.time + 5f;
            }
            if (Time.time < next) return;
            next = Time.time + 2f;
            if (player.IsDead() || !StoneEffects.Ready) return;
            SecondSlot.Check(player);
            foreach (Stone active in new[] { StoneData.Active(player), SecondSlot.Working(player) })
                if (active != null && !StoneEffects.LocalHas(active.Id) && StoneEffects.PutBack(player, active))
                    Plugin.Debug("The " + active.Id + " stone's effect was gone; put back");
            // A stone's effect that shouldn't be on (the second slot turned off in the config while playing).
            if (StoneEffects.HasUnwanted(player))
            {
                StoneEffects.Apply(player);
                Plugin.Debug("A stone's effect that isn't chosen any more was taken off");
            }
            HelMark.Refresh(player, false);
        }
    }

    // Trees and rocks keep clear of a stone ring. The game clears the ground only for locations in the same
    // zone as the tree or rock; one from the zone next door (a big Ashlands rock arch) could stand right in
    // the stone. Here every stone in the zone and around it counts.
    [HarmonyPatch(typeof(ZoneSystem), "InsideClearArea")]
    static class StoneClearing
    {
        // The Ashlands', mountains' and Deep North's big rocks are 20-30 m across; a rock's middle 14 m
        // away could still cover the stone there.
        const float Radius = 14f;
        const float BigRockRadius = 26f;

        static void Postfix(ZoneSystem __instance, Vector3 point, ref bool __result)
        {
            if (__result || __instance.m_locationInstances == null) return;
            Vector2s zone = ZoneSystem.GetZone(point);
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    ZoneSystem.LocationInstance instance;
                    if (!__instance.m_locationInstances.TryGetValue(new Vector2s(zone.x + dx, zone.y + dy), out instance) || instance.m_location == null) continue;
                    Stone stone = Stone.ByLocation(instance.m_location.m_prefabName);
                    if (stone == null) continue;
                    float radius = (stone.Biome & (Heightmap.Biome.AshLands | Heightmap.Biome.Mountain | Heightmap.Biome.DeepNorth)) != 0 ? BigRockRadius : Radius;
                    Vector3 at = instance.m_position;
                    if (new Vector2(at.x - point.x, at.z - point.z).sqrMagnitude < radius * radius) { __result = true; return; }
                }
        }
    }

    // The stones are registered once per game start; a CopiesPerStone or StoneSpacing changed after that (in
    // Configuration Manager) still counts for the next world made: the numbers are set again right before
    // the game places a world's locations.
    [HarmonyPatch(typeof(ZoneSystem), "GenerateLocationsIfNeeded")]
    static class LocationSettings
    {
        static void Prefix(ZoneSystem __instance)
        {
            if (__instance.m_locations == null) return;
            foreach (ZoneSystem.ZoneLocation location in __instance.m_locations)
            {
                if (location == null || Stone.ByLocation(location.m_prefabName) == null) continue;
                location.m_quantity = Plugin.CopiesPerStone.Value;
                location.m_minDistanceFromSimilar = Plugin.StoneSpacing.Value;
            }
        }
    }

    // While the game looks for a spot for a stone, it asks whether a similar location is too close. A spot
    // on lava (the Ashlands) gets a yes here, so the game tries another one.
    [HarmonyPatch(typeof(ZoneSystem), "HaveLocationInRange")]
    static class LavaCheck
    {
        static void Postfix(string group, Vector3 p, bool maxGroup, ref bool __result)
        {
            if (__result || maxGroup || group != StoneBuilder.Group) return;
            if (NearLava(p)) __result = true;
        }

        // Any lava at all (the game's lava mask above 5%) at the middle or anywhere around the ring, out
        // to 14 m, so the whole place stands on solid ground.
        internal static bool NearLava(Vector3 p)
        {
            if (ZoneSystem.IsLavaPreHeightmap(p, 0.05f)) return true;
            for (int ring = 1; ring <= 2; ring++)
                for (int i = 0; i < 12; i++)
                {
                    float rad = (i * 30f + ring * 15f) * Mathf.Deg2Rad;
                    Vector3 q = p + new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * (ring * 7f);
                    if (ZoneSystem.IsLavaPreHeightmap(q, 0.05f)) return true;
                }
            return false;
        }
    }
}
