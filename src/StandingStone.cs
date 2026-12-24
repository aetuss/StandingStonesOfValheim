using UnityEngine;

namespace StandingStonesOfValheim
{
    // The pillar of a standing stone. Using it (E) reads it like a runestone: the god's lore and what the
    // stone does. Shift+E chooses it. The first touch marks the stone as found for this character.
    // Nothing about a stone is stored in the world; it's all the player's (StoneData).
    class StandingStone : MonoBehaviour, Hoverable, Interactable
    {
        public string m_stoneId;

        Stone Stone { get { return Stone.Find(m_stoneId); } }

        // The map (MapPins) looks at the stones that are loaded around the player.
        void OnEnable() { MapPins.Loaded.Add(this); }
        void OnDisable() { MapPins.Loaded.Remove(this); }

        public string GetHoverName()
        {
            Stone stone = Stone;
            return stone != null ? Localization.instance.Localize(stone.NameToken) : "";
        }

        // Asked every frame while the player looks at the stone: worked out twice a second.
        static string hoverText;
        static string hoverFor;
        static float hoverUntil;

        public string GetHoverText()
        {
            if (hoverFor == m_stoneId && Time.time < hoverUntil) return hoverText;
            hoverFor = m_stoneId;
            hoverUntil = Time.time + 0.5f;
            hoverText = MakeHoverText();
            return hoverText;
        }

        // After a choice or a trial, the next look shows it at once.
        internal static void HoverChanged() { hoverUntil = 0f; }

        string MakeHoverText()
        {
            Stone stone = Stone;
            Player player = Player.m_localPlayer;
            if (stone == null || player == null) return "";
            string text = stone.NameToken + "\n[<color=yellow><b>$KEY_Use</b></color>] $ssov_read";
            string choose = "\n[<color=yellow><b>" + (ZInput.IsGamepadActive() ? "$KEY_AltKeys + $KEY_Use" : "$KEY_AltPlace + $KEY_Use") + "</b></color>] ";
            if (StoneData.IsActive(player, stone.Id)) text += choose + "$ssov_let_go\n<color=#9fd49f>$ssov_is_chosen</color>";
            // A stone not touched yet sleeps too (its trial comes with the first touch).
            else if (!Trials.IsAwake(player, stone)) text +="\n<color=#b0b0b0>$ssov_asleep_hover</color>";
            else
            {
                text += choose + "$ssov_choose";
                // What a bargain stone takes is told before it's chosen, not only when it's read.
                string cost = stone.CostText();
                if (cost.Length > 0) text += "\n<color=#e0a080>" + cost + "</color>";
            }
            return Localization.instance.Localize(text);
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold) return false;
            Player player = user as Player;
            Stone stone = Stone;
            if (player == null || player != Player.m_localPlayer || stone == null) return false;
            HoverChanged();
            if (alt && SecondSlot.JustChanged(stone)) return true;
            // Shift+E on the chosen stone lets go of it.
            if (alt && StoneData.IsActive(player, stone.Id))
            {
                string released;
                if (!SecondSlot.LetGo(player, stone, out released)) return true;
                player.Message(MessageHud.MessageType.Center, released, 0, null);
                Effects.Moment("read", player.transform.position);
                return true;
            }
            bool first = StoneData.AddFound(player, stone.Id);
            bool chose = alt && Choose(player, stone, transform);
            if (!alt) Read(player, stone);
            if (first)
            {
                // (Found and chosen at once, with trials off: the god's own effect is enough.)
                StoneEvents.FoundFirstTime(player, stone, transform, !chose);
                Trials.Give(player, stone);
            }
            // Each reading (and the first touch) asks the server where the next unfound stone lies.
            if (first || !alt) Hints.Ask(stone, transform.position, !alt && !StoneData.HasPointed(player, stone.Id));
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item)
        {
            return false;
        }

        public float GetHoverOffset()
        {
            return 0f;
        }

        // Like reading a runestone: the god's lore, then what the stone does, and its trial while it sleeps.
        static void Read(Player player, Stone stone)
        {
            string kind = Texts.Get("ssov_kind_" + stone.Kind.ToString().ToLowerInvariant());
            string color = ColorUtility.ToHtmlStringRGB(Color.Lerp(stone.Glow, Color.white, 0.25f));
            string text = Texts.Get(stone.Key + "_lore") + "\n\n<color=#" + color + ">" + kind + "</color>\n" + stone.EffectText();
            if (!Trials.IsAwake(player, stone))
                text += "\n\n<color=#e0c080>" + Trials.Line(player, stone) + "</color>\n" + Texts.Get("ssov_trial_help");
            TextViewer.instance.ShowText(TextViewer.Style.Rune, Localization.instance.Localize(stone.NameToken), text, true);
            Effects.Moment("read", player.transform.position);
        }

        // On the ground right under the rune of the face the player is on, a little out from it: the middle of
        // that face, wherever the player stands (a point toward the player drifted to the stone's edge when they
        // stood to one side).
        internal static Vector3 InFront(Transform pillar, Player player)
        {
            RuneCarving face = null;
            Transform root = pillar != null ? pillar.parent : null;
            if (root != null && player != null)
                foreach (RuneCarving rune in root.GetComponentsInChildren<RuneCarving>())
                    if (face == null || Vector3.Distance(rune.transform.position, player.transform.position) < Vector3.Distance(face.transform.position, player.transform.position))
                        face = rune;
            if (face == null) return Effects.OnGround(pillar != null ? pillar.position : player.transform.position);
            Vector3 outward = -face.transform.forward; // a rune looks into its face
            outward.y = 0f;
            return Effects.OnGround(face.transform.position + outward.normalized * 0.9f);
        }

        // At the stone (Shift+E): see SecondSlot.SlotFor for which slot it goes into.
        // Chosen at its stone, the god answers with its own effect there (Thor's lightning, Njord's splash...).
        internal static bool Choose(Player player, Stone stone, Transform pillar)
        {
            if (!Trials.IsAwake(player, stone))
            {
                player.Message(MessageHud.MessageType.Center, Texts.Get("ssov_asleep", Trials.Text(stone)), 0, null);
                return false;
            }
            string text;
            bool done = SecondSlot.Put(player, stone, SecondSlot.SlotFor(player, stone), out text);
            player.Message(MessageHud.MessageType.Center, text, 0, done ? Runes.Icon(stone) : null);
            if (done)
            {
                StoneFlare.At(pillar);
                Effects.Moment(stone.Id, InFront(pillar, player));
            }
            return done;
        }
    }

    static class StoneEvents
    {
        static readonly System.Reflection.MethodInfo updateKnown = HarmonyLib.AccessTools.Method(typeof(Player), "UpdateKnownRecipesList");

        // The first time a character touches one of the god's stones.
        internal static void FoundFirstTime(Player player, Stone stone, Transform pillar, bool effect = true)
        {
            Vector3 at = pillar.position;
            player.Message(MessageHud.MessageType.TopLeft, Texts.Get("ssov_found", stone.NameToken), 0, Runes.Icon(stone));
            // Seen once the stone's text (opened by this touch) is closed.
            if (effect) Effects.AfterReading("found", StandingStone.InFront(pillar, player), pillar);
            RefreshRecipes(player);
            Plugin.Debug(player.GetPlayerName() + " found " + stone.Id + " at " + at.ToString("F0"));
        }

        // The rune altar can be built once a stone is found: let the hammer know at once.
        internal static void RefreshRecipes(Player player)
        {
            if (updateKnown != null && player != null) updateKnown.Invoke(player, null);
        }
    }
}
