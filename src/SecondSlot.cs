using UnityEngine;

namespace StandingStonesOfValheim
{
    // The second stone slot. It opens for a character once they have bound enough stones to the rune altar
    // and the boss of the swamp (by default) is down in the world they're in; from then on it stays open
    // for that character. Two stones of one kind can't be chosen together, and the second slot's stone gives
    // only part of what it gives (Stone.V); its cost is in full.
    static class SecondSlot
    {
        internal static bool Enabled { get { return Plugin.SecondSlotOn.Value; } }
        internal static float Strength { get { return Mathf.Clamp01(Plugin.SecondSlotStrength.Value / 100f); } }

        // The slot is open for this character (and turned on).
        internal static bool Counts(Player player)
        {
            return player != null && Enabled && StoneData.Slot2Open(player);
        }

        // The second slot's stone, if it works now: the slot counts, and it isn't the same kind as the first
        // slot's (which can't be chosen, but a changed config or old data shouldn't give two).
        internal static Stone Working(Player player)
        {
            if (!Counts(player)) return null;
            Stone second = StoneData.Active2(player);
            Stone first = StoneData.Active(player);
            if (second == null || (first != null && (first == second || first.Kind == second.Kind))) return null;
            return second;
        }

        internal static bool IsIn(Player player, string id)
        {
            Stone stone = Working(player);
            return stone != null && stone.Id == id;
        }

        // ---- opening ----

        static string BossKey { get { return (Plugin.SecondSlotBoss.Value ?? "").Trim(); } }

        static bool BossDown()
        {
            string key = BossKey;
            return key.Length == 0 || (ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey(key));
        }

        // The boss's name for the texts: "defeated_bonemass" -> $enemy_bonemass.
        static string BossToken()
        {
            string key = BossKey;
            if (!key.StartsWith("defeated_")) return key;
            string name = key.Substring("defeated_".Length);
            return "$enemy_" + (name == "queen" ? "seekerqueen" : name);
        }

        // Called every few seconds and after binding a stone.
        internal static void Check(Player player)
        {
            if (player == null || !Enabled || StoneData.Slot2Open(player)) return;
            if (StoneData.Bound(player).Count < Plugin.SecondSlotBound.Value || !BossDown()) return;
            StoneData.OpenSlot2(player);
            player.Message(MessageHud.MessageType.Center, Texts.Get("ssov_slot2_unlocked"), 0, null);
            Effects.Moment("slot2", player.transform.position);
            Plugin.Debug("Second slot opened");
        }

        // A line for the altar: how far the character is from the second slot, or that it's open.
        internal static string StatusText(Player player)
        {
            if (!Enabled || player == null) return "";
            if (StoneData.Slot2Open(player)) return Texts.Get("ssov_slot2_open", Mathf.RoundToInt(Strength * 100f).ToString());
            string boss = BossKey.Length == 0 ? "" : " " + Texts.Get(BossDown() ? "ssov_slot2_boss_done" : "ssov_slot2_boss_todo", Texts.EachWordCapital(Localization.instance.Localize(BossToken())));
            return Texts.Get("ssov_slot2_locked", Mathf.Min(StoneData.Bound(player).Count, Plugin.SecondSlotBound.Value).ToString(), Plugin.SecondSlotBound.Value.ToString()) + boss;
        }

        // ---- choosing ----

        // At a stone (Shift+E): in place of a chosen stone of the same kind, else into an empty slot, else
        // into the first slot.
        internal static int SlotFor(Player player, Stone stone)
        {
            if (!Counts(player)) return 1;
            Stone first = StoneData.Active(player), second = StoneData.Active2(player);
            if (first != null && first.Kind == stone.Kind) return 1;
            if (second != null && second.Kind == stone.Kind) return 2;
            if (first == null) return 1;
            if (second == null) return 2;
            return 1;
        }

        // Puts the stone in a slot; the text says what happened (or why not). A stone already in the other
        // slot changes places with this slot's stone.
        internal static bool Put(Player player, Stone stone, int slot, out string text)
        {
            bool two = Counts(player);
            Stone first = StoneData.Active(player);
            Stone second = two ? StoneData.Active2(player) : null;
            if (slot == 2 && !two) slot = 1;
            // Nothing chosen yet: the first stone goes into the first slot (the second gives only part).
            if (slot == 2 && first == null) slot = 1;
            // The second slot turned off in the config: what's kept there mustn't clash with the new choice
            // when it's turned on again.
            if (!two)
            {
                Stone kept = StoneData.Active2(player);
                if (kept != null && (kept == stone || kept.Kind == stone.Kind)) StoneData.SetActive2(player, null);
            }
            Stone here = slot == 1 ? first : second;
            Stone other = slot == 1 ? second : first;
            if (here == stone)
            {
                text = Texts.Get("ssov_already_chosen", stone.NameToken);
                return false;
            }
            if (other == stone && slot == 2 && here == null)
            {
                // The first slot's stone into an empty second slot would only leave the first one empty.
                text = Texts.Get("ssov_already_chosen", stone.NameToken);
                return false;
            }
            if (other == stone)
            {
                // From one slot to the other: the stones change places.
                StoneData.SetActive(player, slot == 1 ? stone : here);
                StoneData.SetActive2(player, slot == 1 ? here : stone);
            }
            else
            {
                if (other != null && other.Kind == stone.Kind)
                {
                    text = Texts.Get("ssov_same_kind", other.NameToken);
                    return false;
                }
                if (slot == 1) StoneData.SetActive(player, stone);
                else StoneData.SetActive2(player, stone);
            }
            StoneEffects.Apply(player);
            Changed(stone);
            text = Texts.Get(two && slot == 2 ? "ssov_chosen_slot2" : "ssov_chosen", stone.NameToken);
            return true;
        }

        // The same press or click twice mustn't undo itself: choosing and letting go are the same key at a stone, and at
        // the altar the one button becomes the other.
        static string changedId = "";
        static float changedAt;

        static void Changed(Stone stone) { changedId = stone.Id; changedAt = Time.time; }
        internal static bool JustChanged(Stone stone) { return stone != null && stone.Id == changedId && Time.time - changedAt < 1f; }

        // Lets go of a chosen stone, whichever slot it's in; false if it isn't chosen. The second slot's stone moves
        // up when the first is let go of: a stone alone gives all it has.
        internal static bool LetGo(Player player, Stone stone, out string text)
        {
            text = "";
            if (player == null || stone == null || !StoneData.IsActive(player, stone.Id)) return false;
            if (StoneData.IsActive1(player, stone.Id))
            {
                Stone second = Working(player);
                StoneData.SetActive(player, second);
                if (second != null) StoneData.SetActive2(player, null);
                else StoneData.SetLetGo(player, true);
            }
            else StoneData.SetActive2(player, null);
            StoneEffects.Apply(player);
            Changed(stone);
            text = Texts.Get("ssov_released", stone.NameToken);
            return true;
        }
    }
}
