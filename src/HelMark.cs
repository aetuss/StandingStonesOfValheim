using HarmonyLib;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // Hel's cost. Dying with her stone leaves her mark: less max health and stamina (Powers.FoodValuePatch)
    // until you take your things back from your grave (the moment the game gives Corpse Run, whether a mod
    // keeps that boost from you or not), or one
    // in-game day goes by. No grave (nothing on you, or a world that deletes your things): no mark. The mark
    // is the character's, so it stays when you switch stones and over a logout.
    static class HelMark
    {
        internal const string EffectName = "SSoV_SE_HelMark";
        static readonly int Hash = EffectName.GetStableHashCode();

        static bool dyingWithHel;
        static bool graveMade;

        internal static double Now()
        {
            return ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0;
        }

        internal static bool IsMarked(Player player)
        {
            return StoneData.MarkUntil(player) > Now();
        }

        // The mark's icon is on the player while the mark lasts (and comes back after a logout).
        internal static void Refresh(Player player, bool tell)
        {
            SEMan seman = player.GetSEMan();
            bool marked = IsMarked(player);
            if (!marked && StoneData.MarkUntil(player) > 0) StoneData.SetMarkUntil(player, 0);
            if (marked && !seman.HaveStatusEffect(Hash))
            {
                seman.AddStatusEffect(Hash, false, 0, 0f, 0);
                if (tell)
                {
                    player.Message(MessageHud.MessageType.Center, "$ssov_hel_marked", 0, null);
                    Effects.Moment("helmark", player.transform.position);
                }
            }
            else if (!marked && seman.HaveStatusEffect(Hash)) seman.RemoveStatusEffect(Hash, true);
        }

        internal static void Lift(Player player)
        {
            if (StoneData.MarkUntil(player) <= 0) return;
            StoneData.SetMarkUntil(player, 0);
            Refresh(player, false);
            player.Message(MessageHud.MessageType.Center, "$ssov_hel_lifted", 0, null);
            Effects.Moment("hellift", player.transform.position);
            Plugin.Debug("Hel's mark lifted");
        }

        [HarmonyPatch(typeof(Player), "OnDeath")]
        static class DeathPatch
        {
            static void Prefix(Player __instance)
            {
                dyingWithHel = __instance == Player.m_localPlayer && StoneEffects.LocalHas("Hel");
                graveMade = false;
            }

            static void Postfix(Player __instance)
            {
                if (dyingWithHel && graveMade && EnvMan.instance != null)
                {
                    StoneData.SetMarkUntil(__instance, Now() + EnvMan.instance.m_dayLengthSec);
                    Plugin.Debug("Hel's mark until " + StoneData.MarkUntil(__instance).ToString("F0"));
                }
                dyingWithHel = false;
            }
        }

        // Everything taken out of your own grave at once (not when some of it didn't fit and stayed there), or the grave
        // empty (when the game gives its boost; a mod
        // like ZenPlayer may take that away, and the mark stayed on).
        [HarmonyPatch(typeof(TombStone), "OnTakeAllSuccess")]
        static class TakenPatch
        {
            static readonly System.Reflection.MethodInfo isOwner = AccessTools.Method(typeof(TombStone), "IsOwner");

            static void Postfix(TombStone __instance)
            {
                if (Player.m_localPlayer == null || isOwner == null || !(bool)isOwner.Invoke(__instance, null)) return;
                Container grave = __instance.GetComponent<Container>();
                if (grave != null && grave.GetInventory() != null && grave.GetInventory().NrOfItems() > 0) return;
                Lift(Player.m_localPlayer);
            }
        }

        [HarmonyPatch(typeof(TombStone), "GiveBoost")]
        static class EmptyPatch
        {
            static readonly System.Reflection.MethodInfo findOwner = AccessTools.Method(typeof(TombStone), "FindOwner");

            static void Postfix(TombStone __instance)
            {
                Player owner = findOwner != null ? findOwner.Invoke(__instance, null) as Player : null;
                if (owner != null && owner == Player.m_localPlayer) Lift(owner);
            }
        }

        // A grave made for the dying player (only when they had something on them to leave in it).
        [HarmonyPatch(typeof(TombStone), "Setup")]
        static class GravePatch
        {
            static void Postfix(long ownerUID)
            {
                if (dyingWithHel && Player.m_localPlayer != null && ownerUID == Player.m_localPlayer.GetPlayerID()) graveMade = true;
            }
        }
    }

    // The mark's icon, with how long it has left. The time is the world's (sleeping through the night
    // counts), so it's worked out from the world clock rather than the effect's own timer.
    class SE_HelMark : StatusEffect
    {
        // The HUD asks every frame: the mark's end is read from the character once a second, and the text
        // is only made again when the second it shows changes.
        double until;
        float readAgain;
        string iconText = "";
        int iconSecond = -1;

        double Until(Player player)
        {
            if (Time.time >= readAgain)
            {
                until = StoneData.MarkUntil(player);
                readAgain = Time.time + 1f;
            }
            return until;
        }

        public override bool IsDone()
        {
            Player player = m_character as Player;
            return base.IsDone() || (player != null && Until(player) <= HelMark.Now());
        }

        public override string GetIconText()
        {
            Player player = m_character as Player;
            if (player == null) return "";
            double left = Until(player) - HelMark.Now();
            if (left <= 0) return "";
            // Numbers only (no unit letters to translate): 25:40, or 1:05:00 past an hour.
            int seconds = Mathf.CeilToInt((float)left);
            if (seconds == iconSecond) return iconText;
            iconSecond = seconds;
            int hours = seconds / 3600, minutes = seconds / 60 % 60;
            iconText = hours > 0 ? hours + ":" + minutes.ToString("00") + ":" + (seconds % 60).ToString("00") : minutes + ":" + (seconds % 60).ToString("00");
            return iconText;
        }

        public override string GetTooltipString()
        {
            return Texts.Get("ssov_hel_mark_tooltip", Mathf.RoundToInt(Stone.Find("Hel").V(2)).ToString());
        }
    }
}
