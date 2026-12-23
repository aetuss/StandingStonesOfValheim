using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // With Path of Valheiman. It holds the game's skills still and turns all their growth into experience for its own
    // tree; the path stones' share is in that already (Player.RaiseSkill adds it before the skills are asked). But it
    // takes the sneak attack bonus off every weapon, and with it went Loki's gift. So there his gift is given here: a
    // blow on a creature that hasn't noticed anyone hits that much harder. Without that mod nothing of this runs.
    static class PovSupport
    {
        const string Guid = "treextr.pathofvalheiman";
        static int here = -1;

        // The weapons have no sneak attack bonus (that mod is on).
        internal static bool NoSneakBonus
        {
            get
            {
                if (here < 0) here = BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey(Guid) ? 1 : 0;
                return here == 1;
            }
        }

        // By the game's own rule for a sneak attack: not alerted, and not the same creature again within five minutes.
        internal static bool Unseen(Character target, Character by)
        {
            BaseAI ai = target.GetBaseAI();
            if (ai == null || ai.IsAlerted() || target.IsTamed()) return false;
            return !(ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey(GlobalKeys.PassiveMobs) && ai.CanSeeTarget(by));
        }

        static readonly Dictionary<ZDOID, float> struck = new Dictionary<ZDOID, float>();

        // On the striker's own game, before the blow is sent to whoever runs the creature.
        [HarmonyPatch(typeof(Character), "Damage")]
        static class LokiPatch
        {
            static void Prefix(Character __instance, HitData hit)
            {
                Player player = Player.m_localPlayer;
                if (!NoSneakBonus || player == null || hit == null || hit.m_skill == Skills.SkillType.None || __instance is Player || !StoneEffects.LocalHas("Loki")) return;
                if (hit.GetAttacker() != player || !Unseen(__instance, player)) return;
                ZDOID id = __instance.GetZDOID();
                float last;
                if (struck.TryGetValue(id, out last) && Time.time - last < 300f) return;
                if (struck.Count > 200) struck.Clear();
                struck[id] = Time.time;
                hit.m_damage.Modify(1f + Stone.Find("Loki").P(0));
            }
        }
    }
}
