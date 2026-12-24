using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // A "Standing stones" page in the compendium, right under Active effects: the stones this character has
    // found, the trials of the sleeping ones with how far along they are, the awake ones and whether they're
    // bound to the altar, and the slots. Written anew each time the compendium opens, so it's always current;
    // nothing is saved for it. It shows once the first stone is found.
    [HarmonyPatch(typeof(TextsDialog), "UpdateTextsList")]
    static class CompendiumPage
    {
        const string Header = "<color=#E8C66A>{0}</color>";

        // Last: other mods add their pages here too, or put the list in another order.
        [HarmonyPriority(Priority.Last)]
        static void Postfix(List<TextsDialog.TextInfo> ___m_texts)
        {
            try { Add(___m_texts); }
            catch (System.Exception e) { Plugin.Log.LogWarning("Compendium page left out: " + e.Message); }
        }

        static void Add(List<TextsDialog.TextInfo> texts)
        {
            Player player = Player.m_localPlayer;
            if (player == null || texts == null || Localization.instance == null) return;
            List<string> found = StoneData.Found(player);
            if (found.Count == 0) return;

            List<Stone> asleep = new List<Stone>(), awake = new List<Stone>();
            foreach (Stone stone in Stone.All)
            {
                if (!found.Contains(stone.Id)) continue;
                if (Trials.IsAwake(player, stone)) awake.Add(stone);
                else asleep.Add(stone);
            }

            // Room to read: each part under its heading, each stone its name and (below, set in and softer) its
            // trial or state, with a little space between stones.
            StringBuilder page = new StringBuilder();
            page.Append(Texts.Get("ssov_page_found", (asleep.Count + awake.Count).ToString(), Stone.All.Length.ToString())).Append('\n');

            // The slots: what guides you now, and how far the second slot is.
            Heading(page, "ssov_page_slots");
            Stone first = StoneData.Active(player);
            if (!SecondSlot.Enabled) page.Append(Texts.Get("ssov_page_chosen", NameOrEmpty(first))).Append('\n');
            else
            {
                page.Append(Texts.Get("ssov_page_slot1", NameOrEmpty(first))).Append('\n');
                if (SecondSlot.Counts(player)) page.Append(Texts.Get("ssov_page_slot2", NameOrEmpty(SecondSlot.Working(player)))).Append('\n');
                page.Append(Texts.SmallLine).Append(Soft(SecondSlot.StatusText(player))).Append('\n');
            }

            string hint = Hints.Last(player);
            if (hint.Length > 0) page.Append(Texts.SmallLine).Append(Soft(hint)).Append('\n');

            if (asleep.Count > 0)
            {
                Heading(page, "ssov_page_asleep");
                for (int i = 0; i < asleep.Count; i++)
                    Entry(page, asleep[i], Trials.Line(player, asleep[i], true), i > 0);
            }

            if (awake.Count > 0)
            {
                Heading(page, "ssov_page_awake");
                for (int i = 0; i < awake.Count; i++)
                    Entry(page, awake[i], Texts.Get(StoneData.HasBound(player, awake[i].Id) ? "ssov_page_bound" : "ssov_page_unbound"), i > 0);
            }

            // Right under Active effects (the game puts that first), else at the top.
            string effects = Localization.instance.Localize("$inventory_activeeffects");
            int at = 0;
            for (int i = 0; i < texts.Count; i++)
                if (texts[i] != null && texts[i].m_topic == effects) { at = i + 1; break; }
            texts.Insert(at, new TextsDialog.TextInfo(Texts.Get("ssov_page_title"), Localization.instance.Localize(page.ToString())));
        }

        static void Heading(StringBuilder page, string key)
        {
            page.Append("\n\n").Append(string.Format(Header, Texts.Get(key))).Append(Texts.Gap);
        }

        // A stone: its name and kind, what it does (as its own text says it, with this character's numbers),
        // and below that its trial or whether it's bound.
        static void Entry(StringBuilder page, Stone stone, string detail, bool gapBefore)
        {
            if (gapBefore) page.Append(Texts.SmallLine);
            string kind = Texts.Get("ssov_kind_" + stone.Kind.ToString().ToLowerInvariant());
            if (kind.IndexOf(':') > 0) kind = kind.Substring(0, kind.IndexOf(':')); // "Güç taşı", not its whole note
            page.Append(Name(stone)).Append("  <size=85%>").Append(Soft(kind)).Append("</size>\n");
            page.Append("<indent=4%>").Append("<color=#ece6d8>").Append(stone.EffectText(false)).Append("</color>\n");
            page.Append("<color=#e0c080>").Append(Stone.KeepTogether(detail)).Append("</color></indent>\n");
        }

        static string Soft(string text)
        {
            return "<color=#d6cfbf>" + text + "</color>";
        }

        // The stone's name in the colour of its kind, as on the altar.
        static string Name(Stone stone)
        {
            string color = ColorUtility.ToHtmlStringRGB(Color.Lerp(stone.Glow, Color.white, 0.25f));
            return "<color=#" + color + ">" + Localization.instance.Localize(stone.NameToken) + "</color>";
        }

        static string NameOrEmpty(Stone stone)
        {
            return stone != null ? Name(stone) : Texts.Get("ssov_page_empty");
        }
    }
}
