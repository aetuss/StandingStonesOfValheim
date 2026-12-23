using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // The stone effects that aren't simple status effect numbers: daily powers (Baldr, Freyja), Hel's mark,
    // Skadi and the cold, Víðarr's weaker block, Njord's ship, and the max health / stamina costs.
    static class Powers
    {
        internal const string Freyja = "Freyja";
        internal const string Baldr = "Baldr";
        internal const string BaldrWardName = "SSoV_SE_BaldrWard";
        internal const string BlessingName = "SSoV_SE_FreyjaBlessing";

        internal static readonly int BaldrWardHash = BaldrWardName.GetStableHashCode();
        internal static readonly int BlessingHash = BlessingName.GetStableHashCode();
        static readonly int coldHash = "Cold".GetStableHashCode();
        static readonly int freezingHash = "Freezing".GetStableHashCode();
        static readonly int corpseRunHash = "CorpseRun".GetStableHashCode();


        internal static bool IsMelee(Skills.SkillType skill)
        {
            switch (skill)
            {
                case Skills.SkillType.Swords:
                case Skills.SkillType.Knives:
                case Skills.SkillType.Clubs:
                case Skills.SkillType.Polearms:
                case Skills.SkillType.Spears:
                case Skills.SkillType.Axes:
                case Skills.SkillType.Unarmed:
                    return true;
                default:
                    return false;
            }
        }

        // In-game days, as the game counts them (they turn over at dawn).
        internal static int Today()
        {
            return EnvMan.instance != null ? EnvMan.instance.GetDay() : 0;
        }

        // Used on this very day of this world (a day from another world, or an older one, doesn't count).
        internal static bool UsedToday(Player player, string id)
        {
            return StoneData.LastDaily(player, id) == Today();
        }

        internal static void RegisterEffects()
        {
            Stone baldr = Stone.Find(Baldr), freyja = Stone.Find(Freyja), hel = Stone.Find("Hel");
            SE_Timed ward = ScriptableObject.CreateInstance<SE_Timed>();
            ward.name = BaldrWardName;
            ward.m_name = "$ssov_baldr_ward";
            ward.TooltipKey = "ssov_baldr_ward_tooltip";
            ward.m_icon = Runes.Icon(baldr.Rune, Color.white, "BaldrWard");
            ItemManager.Instance.AddStatusEffect(new CustomStatusEffect(ward, false));

            SE_Blessing blessing = ScriptableObject.CreateInstance<SE_Blessing>();
            blessing.name = BlessingName;
            blessing.m_name = "$ssov_freyja_blessing";
            blessing.m_icon = Runes.Icon(freyja.Rune, new Color(1f, 0.55f, 0.7f), "FreyjaBlessing");
            ItemManager.Instance.AddStatusEffect(new CustomStatusEffect(blessing, false));

            SE_Hermod hermod = ScriptableObject.CreateInstance<SE_Hermod>();
            hermod.name = HermodName;
            hermod.m_name = "$ssov_hermod_gift";
            hermod.m_icon = Runes.Icon(Stone.Find(Hermod).Rune, new Color(0.55f, 0.85f, 1f), "HermodGift");
            ItemManager.Instance.AddStatusEffect(new CustomStatusEffect(hermod, false));

            SE_HelMark mark = ScriptableObject.CreateInstance<SE_HelMark>();
            mark.name = HelMark.EffectName;
            mark.m_name = "$ssov_hel_mark";
            mark.m_icon = Runes.Icon(hel.Rune, new Color(0.6f, 0.45f, 0.9f), "HelMark");
            ItemManager.Instance.AddStatusEffect(new CustomStatusEffect(mark, false));
        }

        // Skadi changes how the cold holds you: the game puts Cold and Freezing on again at once, softened
        // or not, so taking them off is enough.
        internal static void OnStoneChanged(Player player)
        {
            SEMan seman = player.GetSEMan();
            softened.Clear();
            if (seman.HaveStatusEffect(coldHash)) seman.RemoveStatusEffect(coldHash, true);
            if (seman.HaveStatusEffect(freezingHash)) seman.RemoveStatusEffect(freezingHash, true);
        }

        static readonly HashSet<StatusEffect> softened = new HashSet<StatusEffect>();

        // Skadi: the cold's and freezing's penalties, softened on this player's copy of the effect.
        static void Soften(StatusEffect effect)
        {
            SE_Stats stats = effect as SE_Stats;
            if (stats == null) return;
            // Copies of the cold that are off the player again are forgotten (the list would grow all game).
            if (softened.Count > 8 && effect.m_character != null)
            {
                List<StatusEffect> on = effect.m_character.GetSEMan().GetStatusEffects();
                softened.RemoveWhere(e => e == null || !on.Contains(e));
            }
            if (!softened.Add(effect)) return;
            float k = Stone.Find("Skadi").P(0);
            Plugin.Debug("Skadi softens " + effect.name + ": health regen " + stats.m_healthRegenMultiplier + ", stamina regen " + stats.m_staminaRegenMultiplier +
                ", eitr regen " + stats.m_eitrRegenMultiplier + ", health per tick " + stats.m_healthPerTick + ", speed " + stats.m_speedModifier);
            stats.m_healthRegenMultiplier = Mathf.Lerp(stats.m_healthRegenMultiplier, 1f, k);
            stats.m_staminaRegenMultiplier = Mathf.Lerp(stats.m_staminaRegenMultiplier, 1f, k);
            stats.m_eitrRegenMultiplier = Mathf.Lerp(stats.m_eitrRegenMultiplier, 1f, k);
            stats.m_healthPerTick *= 1f - k;
            stats.m_speedModifier *= 1f - k;
            stats.m_staminaDrainPerSec *= 1f - k;
        }

        // Every status effect that goes on the local player passes here: Cold and Freezing for Skadi, and
        // Corpse Run, which the game gives when you take your things back from your grave: Hel lifts her mark.
        [HarmonyPatch(typeof(SEMan), "Internal_AddStatusEffect")]
        static class AddEffectPatch
        {
            static void Postfix(Character ___m_character, int nameHash, StatusEffect __result)
            {
                if (__result == null || Player.m_localPlayer == null || ___m_character != Player.m_localPlayer) return;
                if (nameHash == corpseRunHash) HelMark.Lift(Player.m_localPlayer);
                else if ((nameHash == coldHash || nameHash == freezingHash) && StoneEffects.LocalHas("Skadi")) Soften(__result);
            }
        }

        // Max health and stamina come from food; Loki's cost and Hel's mark take their share of the total. Last of
        // all: Path of Valheiman works the total out anew after the game, and the share taken before it was given back.
        [HarmonyPatch(typeof(Player), "GetTotalFoodValue")]
        static class FoodValuePatch
        {
            [HarmonyPriority(Priority.Last)]
            static void Postfix(Player __instance, ref float hp, ref float stamina)
            {
                if (__instance != Player.m_localPlayer) return;
                if (StoneEffects.LocalHas("Loki")) hp *= 1f - Stone.Find("Loki").P(2);
                if (HelMark.IsMarked(__instance))
                {
                    float keep = 1f - Stone.Find("Hel").P(2);
                    hp *= keep;
                    stamina *= keep;
                }
            }
        }

        // Baldr: once a day, a killing blow leaves you standing; then nothing hurts you for a moment.
        // Also, a creature killed by a player tells that player (for Freyja's healing and the trials).
        [HarmonyPatch(typeof(Character), "ApplyDamage")]
        static class DamagePatch
        {
            static bool Prefix(Character __instance, HitData hit, out bool __state)
            {
                __state = !__instance.IsDead() && __instance.GetHealth() > 0f;
                Player player = __instance as Player;
                if (player == null || player != Player.m_localPlayer || hit == null) return true;
                if (player.GetSEMan().HaveStatusEffect(BaldrWardHash)) return false;
                return !BaldrSaves(player, hit);
            }

            static void Postfix(Character __instance, HitData hit, bool __state)
            {
                // Your own tamed animals don't count for Freyja's healing.
                if (!__state || hit == null || __instance is Player || __instance.IsTamed() || __instance.GetHealth() > 0f) return;
                Character attacker = hit.GetAttacker();
                Player killer = attacker as Player;
                Skills.SkillType skill = hit.m_skill;
                // Finished by burning or poison (no attacker): the player who hit it last.
                if (attacker == null) killer = Trials.LastHitter(__instance, out skill);
                // Killed by a summon (Dead Raiser's skeletons, the Staff of the Wild's roots): its summoner's kill.
                else if (killer == null) killer = Summoner(attacker, out skill);
                if (killer == null) return;
                // What the trials need to know of the kill, worked out here (where the creature is).
                TrialEvents.Send(killer, TrialEvents.Kill, (int)skill, Vector3.Distance(killer.transform.position, __instance.transform.position));
            }
        }

        // A summon's summoner, by the game's own rule for what a summon's fights teach its owner
        // (Character.RaiseSkill): a tamed creature with an owner skill, following a player. Tamed animals
        // (wolves, boars, lox) have no owner skill and stay out.
        internal static Player Summoner(Character attacker, out Skills.SkillType skill)
        {
            skill = Skills.SkillType.None;
            if (attacker == null || !attacker.IsTamed()) return null;
            Tameable tameable = attacker.GetComponent<Tameable>();
            MonsterAI ai = attacker.GetComponent<MonsterAI>();
            if (tameable == null || ai == null || tameable.m_levelUpOwnerSkill == Skills.SkillType.None) return null;
            GameObject target = ai.GetFollowTarget();
            Player owner = target != null ? target.GetComponent<Player>() : null;
            // The follow target is only known on the game that runs the summon. Elsewhere (another player's
            // game runs the creature it killed) the summon's saved follow name tells, as the game reads it
            // back itself (Tameable.UpdateSavedFollowTarget).
            if (owner == null)
            {
                ZNetView view = attacker.GetComponent<ZNetView>();
                string name = view != null && view.IsValid() ? view.GetZDO().GetString(ZDOVars.s_follow, "") : "";
                if (name.Length > 0)
                    foreach (Player player in Player.GetAllPlayers())
                        if (player.GetPlayerName() == name) { owner = player; break; }
            }
            if (owner != null) skill = tameable.m_levelUpOwnerSkill;
            return owner;
        }

        static bool BaldrSaves(Player player, HitData hit)
        {
            if (!StoneEffects.LocalHas(Baldr) || player.InGodMode()) return false;
            float damage = hit.GetTotalDamage() * Game.m_localDamgeTakenRate;
            if (player.GetHealth() - damage > 0f || UsedToday(player, Baldr)) return false;
            Stone baldr = Stone.Find(Baldr);
            StoneData.SetLastDaily(player, Baldr, Today());
            player.SetHealth(Mathf.Max(1f, player.GetMaxHealth() * baldr.P(0)));
            StatusEffect ward = player.GetSEMan().AddStatusEffect(BaldrWardHash, true, 0, 0f, 0);
            if (ward != null) ward.m_ttl = baldr.V(1);
            player.Message(MessageHud.MessageType.Center, "$ssov_baldr_saved", 0, null);
            Effects.Moment("baldr", player.transform.position, player.transform);
            Plugin.Debug("Baldr turned aside a blow of " + damage.ToString("F0"));
            return true;
        }

        internal const string Mimir = "Mimir";
        internal const string Hermod = "Hermod";
        internal const string HermodName = "SSoV_SE_HermodGift";
        internal static readonly int HermodHash = HermodName.GetStableHashCode();
        static readonly string[] Called = { Freyja, Mimir, Hermod };
        static readonly System.Reflection.MethodInfo explore = AccessTools.Method(typeof(Minimap), "Explore", new[] { typeof(Vector3), typeof(float) });

        // The power stones whose power the daily power key calls (Baldr's comes by itself).
        internal static bool IsCalled(string id)
        {
            return System.Array.IndexOf(Called, id) >= 0;
        }

        // The daily power key: calls the power of the chosen power stone (in either slot; two power stones
        // can't be chosen together).
        internal static void CallDaily(Player player)
        {
            string id = null;
            foreach (string called in Called)
                if (StoneEffects.LocalHas(called)) { id = called; break; }
            if (id == null)
            {
                player.Message(MessageHud.MessageType.Center, "$ssov_no_power", 0, null);
                return;
            }
            Stone stone = Stone.Find(id);
            if (UsedToday(player, id))
            {
                player.Message(MessageHud.MessageType.Center, id == Freyja ? Texts.Get("ssov_freyja_used") : Texts.Get("ssov_power_used", "$" + stone.Key + "_god"), 0, null);
                return;
            }
            // No map (a no-map world): Mimir has nothing to show, and the day's power isn't spent.
            if (id == Mimir && (Minimap.instance == null || explore == null || (ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey(GlobalKeys.NoMap))))
            {
                player.Message(MessageHud.MessageType.Center, Texts.Get("ssov_mimir_nomap"), 0, null);
                return;
            }
            StoneData.SetLastDaily(player, id, Today());
            switch (id)
            {
                case Freyja:
                    // Its strength is fixed when it's called (moving the stone to the other slot meanwhile
                    // doesn't change it).
                    SE_Blessing blessing = player.GetSEMan().AddStatusEffect(BlessingHash, true, 0, 0f, 0) as SE_Blessing;
                    if (blessing != null)
                    {
                        blessing.m_ttl = stone.V(2);
                        blessing.Damage = stone.V(0);
                        blessing.Heal = stone.V(1);
                    }
                    break;
                case Mimir:
                    // The map opens around the player, as if they had walked it (the game redraws its fog).
                    explore.Invoke(Minimap.instance, new object[] { player.transform.position, stone.V(0) });
                    break;
                case Hermod:
                    SE_Hermod gift = player.GetSEMan().AddStatusEffect(HermodHash, true, 0, 0f, 0) as SE_Hermod;
                    if (gift != null)
                    {
                        gift.m_ttl = stone.V(1);
                        gift.Bonus = stone.V(0);
                    }
                    break;
            }
            player.Message(MessageHud.MessageType.Center, "$" + stone.Key + "_called", 0, null);
            Effects.Moment(stone.Id, player.transform.position, player.transform); // the god's own effect, going along with the player
        }

        internal static void HealIfBlessed()
        {
            Player player = Player.m_localPlayer;
            if (player == null) return;
            SE_Blessing blessing = player.GetSEMan().GetStatusEffect(BlessingHash) as SE_Blessing;
            if (blessing == null) return;
            player.Heal(player.GetMaxHealth() * blessing.HealNow() / 100f, true);
        }

        [HarmonyPatch(typeof(Game), "Start")]
        static class RpcPatch
        {
            static void Postfix()
            {
                TrialEvents.RegisterRpcs();
                Hints.RegisterRpcs();
                OldFinds.RegisterRpcs();
                Commands.RegisterRpcs();
            }
        }

        // Víðarr's cost: weaker blocks. The game asks the shield for its block power while a block is
        // worked out; only that one is made weaker (the tooltip keeps the shield's own number).
        static bool weakBlock;

        [HarmonyPatch(typeof(Humanoid), "BlockAttack")]
        static class BlockPatch
        {
            static void Prefix(Humanoid __instance) { weakBlock = StoneEffects.Has(__instance, "Vidarr"); }
            static void Postfix() { weakBlock = false; }
        }

        [HarmonyPatch(typeof(ItemDrop.ItemData), "GetBlockPower", new[] { typeof(float) })]
        static class BlockPowerPatch
        {
            static void Postfix(ref float __result)
            {
                if (weakBlock) __result *= 1f - Stone.Find("Vidarr").P(1);
            }
        }

        // Njord: the ship the player steers sails and rows faster.
        static bool Steering(Ship ship)
        {
            Player player = Player.m_localPlayer;
            // (Asked for every ship on every physics step: the ship they steer first, which rules out nearly all.)
            return player != null && player.GetControlledShip() == ship && ship.IsOwner() && StoneEffects.LocalHas("Njord");
        }

        [HarmonyPatch(typeof(Ship), "GetSailForce")]
        static class SailPatch
        {
            static void Postfix(Ship __instance, ref Vector3 __result)
            {
                if (Steering(__instance)) __result *= 1f + Stone.Find("Njord").P(0);
            }
        }

        [HarmonyPatch(typeof(Ship), "CustomFixedUpdate")]
        static class RowPatch
        {
            static void Prefix(Ship __instance, out float __state)
            {
                __state = __instance.m_backwardForce;
                if (Steering(__instance)) __instance.m_backwardForce = __state * (1f + Stone.Find("Njord").P(0));
            }

            static void Postfix(Ship __instance, float __state)
            {
                __instance.m_backwardForce = __state;
            }
        }
    }

    // An effect that only shows for a while (its time is set when it goes on), with a text tooltip.
    class SE_Timed : StatusEffect
    {
        internal string TooltipKey;

        public override string GetTooltipString()
        {
            return TooltipKey != null ? Texts.Get(TooltipKey) : base.GetTooltipString();
        }
    }

    // Hermod's gift: running costs no stamina, and is faster, while it lasts.
    class SE_Hermod : SE_Timed
    {
        // How much faster, in percent, fixed when the power is called (0: not set, the stone's own number).
        internal float Bonus;

        float BonusNow() { return Bonus > 0f ? Bonus : Stone.Find(Powers.Hermod).V(0); }

        public override string GetTooltipString()
        {
            return Stone.KeepTogether(Texts.Get("ssov_hermod_gift_tooltip", Stone.Num(BonusNow())));
        }

        // Running costs nothing: after every effect has had its say (others may add to the cost after this one).
        [HarmonyPatch(typeof(SEMan), "ModifyRunStaminaDrain")]
        static class DrainPatch
        {
            [HarmonyPriority(Priority.Last)] // (Path of Valheiman asks more for the speed)
            static void Postfix(SEMan __instance, ref float drain)
            {
                if (__instance.HaveStatusEffect(Powers.HermodHash)) drain = 0f;
            }
        }

        public override void ModifySpeed(float baseSpeed, ref float speed, Character character, Vector3 dir)
        {
            base.ModifySpeed(baseSpeed, ref speed, character, dir);
            if (character != null && character.IsRunning()) speed += baseSpeed * BonusNow() / 100f;
        }
    }

    // Freyja's blessing: more damage while it lasts (kills heal: Powers.HealIfBlessed).
    class SE_Blessing : SE_Timed
    {
        // Fixed when the power is called, in percent (0: not set, the stone's own numbers).
        internal float Damage;
        internal float Heal;

        float DamageNow() { return Damage > 0f ? Damage : Stone.Find(Powers.Freyja).V(0); }
        internal float HealNow() { return Heal > 0f ? Heal : Stone.Find(Powers.Freyja).V(1); }

        public override string GetTooltipString()
        {
            return Stone.KeepTogether(Texts.Get("ssov_freyja_blessing_tooltip", Stone.Num(DamageNow()), Stone.Num(HealNow())));
        }

        public override void ModifyAttack(Skills.SkillType skill, ref HitData hitData)
        {
            base.ModifyAttack(skill, ref hitData);
            if (hitData != null) hitData.m_damage.Modify(1f + DamageNow() / 100f);
        }
    }
}
