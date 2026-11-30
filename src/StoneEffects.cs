using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // The chosen stone works as a status effect on the player: it shows as an icon by the others on the HUD,
    // with its effect as the tooltip, and most effects are the game's own status effect hooks. The rest are
    // patches (Powers) that ask whether the local player's stone is a given one.
    class SE_Stone : SE_Stats
    {
        internal string StoneId;

        internal Stone Stone { get { return Stone.Find(StoneId); } }

        public override string GetTooltipString()
        {
            Stone stone = Stone;
            if (stone == null) return base.GetTooltipString();
            // The icon's name is only the god's (the game puts the names side by side and long ones run
            // into each other); the tooltip starts with the stone's full name and kind.
            string head = Texts.Get("ssov_tooltip_head", stone.NameToken, "$ssov_kind_" + stone.Kind.ToString().ToLowerInvariant());
            // What it does, then (a little apart, softer) the key, the second slot and today's power.
            List<string> notes = new List<string>();
            if (Powers.IsCalled(stone.Id)) notes.Add(Texts.Get("ssov_daily_key", DailyPower.KeyText()));
            if (SecondSlot.IsIn(m_character as Player, stone.Id)) notes.Add(Texts.Get("ssov_slot2_note", Mathf.RoundToInt(SecondSlot.Strength * 100f).ToString()));
            string daily = stone.DailyText(m_character as Player);
            if (daily.Length > 0) notes.Add(daily);
            string text = head + Texts.Gap + stone.EffectText(false);
            if (notes.Count > 0) text += Texts.Gap + "<color=#c8c0ae>" + string.Join("\n", notes.ToArray()) + "</color>";
            // No line break at the end: the compendium puts the next effect one empty line below, as for the game's own.
            return text;
        }

        // Path stones: their skills rise faster (added like the game's own skill bonuses).
        public override void ModifyRaiseSkill(Skills.SkillType skill, ref float value)
        {
            base.ModifyRaiseSkill(skill, ref value);
            Stone stone = Stone;
            if (stone != null && stone.Kind == StoneKind.Path && System.Array.IndexOf(stone.Skills, skill) >= 0) value += stone.P(0);
        }

        public override void ModifyHealthRegen(ref float regenMultiplier)
        {
            base.ModifyHealthRegen(ref regenMultiplier);
            // Added, like the game adds its own regen bonuses (so the order of the effects doesn't matter).
            if (StoneId == "Eir") regenMultiplier += Stone.P(0);
        }

        // Idun: stamina comes back faster.
        public override void ModifyStaminaRegen(ref float staminaRegen)
        {
            base.ModifyStaminaRegen(ref staminaRegen);
            if (StoneId == "Idun") staminaRegen += Stone.P(0); // added, like the game's own regen bonuses
        }

        public override void ModifyMaxCarryWeight(float baseLimit, ref float limit)
        {
            base.ModifyMaxCarryWeight(baseLimit, ref limit);
            if (StoneId == "Thor") limit += Stone.V(0);
        }

        // Frigg's cost: slower running (walking, swimming and sneaking are as they were).
        public override void ModifySpeed(float baseSpeed, ref float speed, Character character, Vector3 dir)
        {
            base.ModifySpeed(baseSpeed, ref speed, character, dir);
            if (StoneId == "Frigg" && character != null && character.IsRunning()) speed -= baseSpeed * Stone.P(1);
        }

        public override void ModifyAttack(Skills.SkillType skill, ref HitData hitData)
        {
            base.ModifyAttack(skill, ref hitData);
            Stone stone = Stone;
            if (stone == null || hitData == null) return;
            switch (StoneId)
            {
                case "Hel": // stronger while near death
                    if (m_character != null && m_character.GetHealthPercentage() < stone.P(1)) hitData.m_damage.Modify(1f + stone.P(0));
                    break;
                case "Vidarr":
                    if (Powers.IsMelee(skill)) hitData.m_damage.Modify(1f + stone.P(0));
                    break;
                case "Loki": // the weapon's sneak attack bonus, set just before this, goes up
                    if (hitData.m_backstabBonus > 1f) hitData.m_backstabBonus *= 1f + stone.P(0);
                    break;
            }
        }

        // Loki: quieter while sneaking.
        public override void ModifyNoise(float baseNoise, ref float noise)
        {
            base.ModifyNoise(baseNoise, ref noise);
            if (StoneId == "Loki" && m_character != null && m_character.IsCrouching()) noise -= baseNoise * Stone.P(1);
        }

        // Njord: swimming costs less stamina.
        public override void ModifySwimStaminaUsage(float baseStaminaUse, ref float staminaUse)
        {
            base.ModifySwimStaminaUsage(baseStaminaUse, ref staminaUse);
            if (StoneId == "Njord") staminaUse -= baseStaminaUse * Stone.P(1);
        }

        static readonly List<HitData.DamageModPair> frostResistant = new List<HitData.DamageModPair>
        {
            new HitData.DamageModPair { m_type = HitData.DamageType.Frost, m_modifier = HitData.DamageModifier.Resistant }
        };

        // Skadi: resistant to frost, like a frost resistance mead (so the cold can chill but not freeze).
        public override void ModifyDamageMods(ref HitData.DamageModifiers modifiers)
        {
            base.ModifyDamageMods(ref modifiers);
            if (StoneId == "Skadi" && Stone.V(1) >= 0.5f) modifiers.Apply(frostResistant);
            if (StoneId == "Sigyn")
            {
                HitData.DamageModifier fire = SigynFire(Stone.V(0));
                if (fire != HitData.DamageModifier.Normal) modifiers.Apply(FireMods(fire));
            }
        }

        static readonly Dictionary<HitData.DamageModifier, List<HitData.DamageModPair>> fireMods = new Dictionary<HitData.DamageModifier, List<HitData.DamageModPair>>();

        static List<HitData.DamageModPair> FireMods(HitData.DamageModifier modifier)
        {
            List<HitData.DamageModPair> list;
            if (!fireMods.TryGetValue(modifier, out list))
                fireMods[modifier] = list = new List<HitData.DamageModPair> { new HitData.DamageModPair { m_type = HitData.DamageType.Fire, m_modifier = modifier } };
            return list;
        }

        // What that step takes off fire's damage, in percent (for the texts).
        internal static float SigynShown(float percent)
        {
            switch (SigynFire(percent))
            {
                case HitData.DamageModifier.VeryResistant: return 75f;
                case HitData.DamageModifier.Resistant: return 50f;
                case HitData.DamageModifier.SlightlyResistant: return 25f;
                default: return 0f;
            }
        }

        // Sigyn's percent as the game's steps (in the second slot, 50 becomes 25: slightly resistant).
        static HitData.DamageModifier SigynFire(float percent)
        {
            if (percent >= 62.5f) return HitData.DamageModifier.VeryResistant;
            if (percent >= 37.5f) return HitData.DamageModifier.Resistant;
            if (percent >= 12.5f) return HitData.DamageModifier.SlightlyResistant;
            return HitData.DamageModifier.Normal;
        }
    }

    static class StoneEffects
    {
        static readonly Dictionary<string, int> hashes = new Dictionary<string, int>();
        internal static readonly System.Reflection.FieldInfo effectTime = AccessTools.Field(typeof(StatusEffect), "m_time");

        internal static bool Ready { get { return hashes.Count > 0; } }

        internal static void Register()
        {
            foreach (Stone stone in Stone.All)
            {
                SE_Stone se = ScriptableObject.CreateInstance<SE_Stone>();
                se.name = stone.EffectName;
                se.StoneId = stone.Id;
                se.m_name = "$" + stone.Key + "_god";
                se.m_tooltip = "";
                se.m_icon = Runes.Icon(stone);
                se.m_ttl = 0f; // as long as it is chosen
                ItemManager.Instance.AddStatusEffect(new CustomStatusEffect(se, false));
                hashes[stone.Id] = stone.EffectName.GetStableHashCode();
            }
            Powers.RegisterEffects();
            Plugin.Debug("Registered " + hashes.Count + " stone effects");
        }

        // Puts the player's chosen stone's effect on them, taking any other stone's off.
        internal static void Apply(Player player)
        {
            if (player == null) return;
            SEMan seman = player.GetSEMan();
            Stone active = StoneData.Active(player);
            Stone second = SecondSlot.Working(player);
            foreach (Stone stone in Stone.All)
            {
                int hash;
                if (!hashes.TryGetValue(stone.Id, out hash)) continue;
                bool wanted = stone == active || stone == second;
                bool has = seman.HaveStatusEffect(hash);
                if (has && !wanted) seman.RemoveStatusEffect(hash, true);
                else if (!has && wanted) seman.AddStatusEffect(hash, false, 0, 0f, 0);
            }
            Powers.OnStoneChanged(player);
        }

        // A stone's effect is on the player that's in neither working slot.
        internal static bool HasUnwanted(Player player)
        {
            SEMan seman = player.GetSEMan();
            Stone active = StoneData.Active(player);
            Stone second = SecondSlot.Working(player);
            foreach (Stone stone in Stone.All)
            {
                int hash;
                if (stone != active && stone != second && hashes.TryGetValue(stone.Id, out hash) && seman.HaveStatusEffect(hash)) return true;
            }
            return false;
        }

        // Only adds the chosen stone's effect again (Apply also resets the cold for Skadi, not wanted here).
        internal static bool PutBack(Player player, Stone stone)
        {
            int hash;
            if (!hashes.TryGetValue(stone.Id, out hash)) return false;
            return player.GetSEMan().AddStatusEffect(hash, false, 0, 0f, 0) != null;
        }

        // The local player's chosen stone, if it is this one.
        internal static bool LocalHas(string id)
        {
            Player player = Player.m_localPlayer;
            int hash;
            return player != null && StoneData.IsActive(player, id) && hashes.TryGetValue(id, out hash) && player.GetSEMan().HaveStatusEffect(hash);
        }

        internal static bool Has(Character character, string id)
        {
            Player player = character as Player;
            return player != null && player == Player.m_localPlayer && LocalHas(id);
        }

        // Status effects aren't kept over a logout or a death: the stone's goes on again whenever the
        // player appears, and so does Hel's mark if it's still on them.
        [HarmonyPatch(typeof(Player), "OnSpawned")]
        static class SpawnPatch
        {
            static void Postfix(Player __instance)
            {
                if (__instance != Player.m_localPlayer) return;
                StoneData.AwakenOldFinds(__instance);
                Apply(__instance);
                HelMark.Refresh(__instance, true);
            }
        }

        // Bragi: Rested lasts longer. The game works the time out from the comfort around you whenever you
        // rest; this does the same with the stone's bonus on top.
        [HarmonyPatch(typeof(SE_Rested), "UpdateTTL")]
        static class RestedPatch
        {
            static void Postfix(SE_Rested __instance)
            {
                Player player = __instance.m_character as Player;
                if (player == null || !Has(player, "Bragi")) return;
                float ttl = (__instance.m_baseTTL + (player.GetComfortLevel() - 1) * __instance.m_TTLPerComfortLevel) * (1f + Stone.Find("Bragi").P(0));
                if (ttl > __instance.GetRemaningTime())
                {
                    __instance.m_ttl = ttl;
                    effectTime.SetValue(__instance, 0f);
                }
            }
        }

        // Frigg: food lasts longer. The game takes a second off every food per second (times its food
        // rate); with Frigg the rate is lower for this player only while their food is updated.
        [HarmonyPatch(typeof(Player), "UpdateFood")]
        static class FoodPatch
        {
            static void Prefix(Player __instance, out float __state)
            {
                __state = Game.m_foodRate;
                if (Has(__instance, "Frigg")) Game.m_foodRate = __state / (1f + Stone.Find("Frigg").P(0));
            }

            static void Postfix(float __state)
            {
                Game.m_foodRate = __state;
            }
        }
    }
}
