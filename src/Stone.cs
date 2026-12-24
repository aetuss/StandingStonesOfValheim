using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // What a stone does, shown by the colour of its runes: path stones speed up a group of skills (blue),
    // always-on stones just help (green), cost stones help more but take something (red), daily stones
    // give a power once a day (gold).
    enum StoneKind { Path, Always, Cost, Daily }

    // A number in a stone's effect, editable in the config ("Stone - Tyr" / "SkillGain" ...). Effect texts
    // show them as {0}, {1}... in this order.
    // What a number is to the player: something the stone gives (weaker in the second slot), its cost (always
    // in full), or a setting such as a threshold (never changed).
    enum ValueRole { Bonus, Cost, Fixed }

    class StoneValue
    {
        internal readonly string Name;
        internal readonly float Default;
        internal readonly float Max;
        internal readonly string Description;
        internal readonly ValueRole Role;
        internal ConfigEntry<float> Entry;

        internal StoneValue(string name, float value, float max, string description, ValueRole role = ValueRole.Bonus)
        {
            Name = name;
            Default = value;
            Max = max;
            Description = description;
            Role = role;
        }
    }

    // One thing to bring to the rune altar to bind a stone there: a vanilla item and how many.
    class Offering
    {
        internal readonly string Item;
        internal readonly int Amount;
        internal Offering(string item, int amount) { Item = item; Amount = amount; }
    }

    // The twenty standing stones, each a Norse god's, placed in the land of the game that fits it.
    class Stone
    {
        internal readonly string Id;            // also the location name: SSoV_<Id>
        internal readonly StoneKind Kind;
        internal readonly Heightmap.Biome Biome;
        internal readonly bool Coast;           // Njord's: on any shore, a little above the sea
        internal readonly string Land;          // the text key of its land, shared by the stones of one land
        internal readonly Rune Rune;
        internal readonly Skills.SkillType[] Skills;
        internal readonly StoneValue[] Values;
        internal readonly Offering[] Offerings;

        internal string Key { get { return "ssov_" + Id.ToLowerInvariant(); } }
        internal string NameToken { get { return "$" + Key; } }
        internal string LocationName { get { return "SSoV_" + Id; } }
        internal string EffectName { get { return "SSoV_SE_" + Id; } }
        internal Color Glow { get { return KindColor(Kind); } }

        Stone(string id, StoneKind kind, Heightmap.Biome biome, string land, Rune rune,
            Skills.SkillType[] skills, StoneValue[] values, Offering[] offerings)
        {
            Id = id;
            Kind = kind;
            Biome = biome;
            Land = land;
            Coast = land == "ssov_land_coast";
            Rune = rune;
            Skills = skills ?? new Skills.SkillType[0];
            Values = values ?? new StoneValue[0];
            Offerings = offerings;
        }

        internal static Color KindColor(StoneKind kind)
        {
            switch (kind)
            {
                case StoneKind.Path: return new Color(0.35f, 0.65f, 1f);
                case StoneKind.Always: return new Color(0.4f, 1f, 0.45f);
                case StoneKind.Cost: return new Color(1f, 0.28f, 0.22f);
                default: return new Color(1f, 0.78f, 0.3f);
            }
        }

        // A number of the stone as it works for the local player: what it gives is weaker while the stone is in
        // their second slot; costs and settings are as set.
        internal float V(int index)
        {
            StoneValue value = Values[index];
            float v = value.Entry != null ? value.Entry.Value : value.Default;
            if (value.Role == ValueRole.Bonus && SecondSlot.IsIn(Player.m_localPlayer, Id)) v *= SecondSlot.Strength;
            return v;
        }

        // A number for a text: whole if it is, else with one decimal (in the language's own way).
        internal static string Num(float v)
        {
            if (Mathf.Abs(v - Mathf.Round(v)) < 0.05f) return Mathf.RoundToInt(v).ToString();
            string text = v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            return Localization.instance != null && Localization.instance.GetSelectedLanguage() == "Turkish" ? text.Replace('.', ',') : text;
        }

        // V as a fraction: 25 (%) -> 0.25.
        internal float P(int index)
        {
            return V(index) / 100f;
        }

        // The effect, with this world's numbers filled in.
        internal string EffectText(bool withKey = true)
        {
            string[] args = new string[Values.Length];
            for (int i = 0; i < Values.Length; i++) args[i] = Num(V(i));
            // Sigyn's resistance is one of the game's steps (25, 50 or 75%): the text says the one she gives.
            if (Id == "Sigyn") args[0] = Num(SE_Stone.SigynShown(V(0)));
            // Skadi without the frost resistance (FrostResistant = 0) has a text without it.
            string key = Id == "Skadi" && V(1) < 0.5f ? "ssov_skadi_effect_cold" : Key + "_effect";
            string text = KeepTogether(Texts.Get(key, args));
            if (withKey && Powers.IsCalled(Id)) text += "\n" + Texts.Get("ssov_daily_key", DailyPower.KeyText());
            return text;
        }

        static readonly System.Text.RegularExpressions.Regex percent = new System.Text.RegularExpressions.Regex(@"(%\d+(?:[.,]\d+)?|\d+(?:[.,]\d+)?%) "); // "%12,5 " / "12.5% ", not "%5, "

        // A percent stays on the line with the word after it ("%5 daha hızlı" never breaks after "%5").
        internal static string KeepTogether(string text)
        {
            return percent.Replace(text, "$1 ");
        }

        // What a bargain stone takes: the last line of its text ("Cost: ..."), broken into short lines for the hover
        // text; "" for the other kinds.
        internal string CostText()
        {
            if (Kind != StoneKind.Cost) return "";
            string text = EffectText(false);
            int at = text.LastIndexOf('\n');
            if (at < 0) return "";
            System.Text.StringBuilder lines = new System.Text.StringBuilder();
            int length = 0;
            foreach (string word in text.Substring(at + 1).Split(' '))
            {
                if (length > 0 && length + 1 + word.Length > 60) { lines.Append('\n'); length = 0; }
                else if (length > 0) { lines.Append(' '); length++; }
                lines.Append(word);
                length += word.Length;
            }
            return lines.ToString();
        }

        // For a daily stone: whether its power is ready today, for the tooltip.
        internal string DailyText(Player player)
        {
            if (Kind != StoneKind.Daily || player == null) return "";
            return Texts.Get(Powers.UsedToday(player, Id) ? "ssov_daily_used" : "ssov_daily_ready");
        }

        internal static Stone Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (Stone stone in All)
                if (stone.Id == id) return stone;
            return null;
        }

        // Asked for every tree and rock while the game generates a zone, so it's a lookup, not a search.
        static Dictionary<string, Stone> byLocation;

        internal static Stone ByLocation(string locationName)
        {
            if (locationName == null) return null;
            if (byLocation == null)
            {
                Dictionary<string, Stone> map = new Dictionary<string, Stone>();
                foreach (Stone stone in All) map[stone.LocationName] = stone;
                byLocation = map;
            }
            Stone found;
            return byLocation.TryGetValue(locationName, out found) ? found : null;
        }

        internal static void BindConfig(ConfigFile config)
        {
            foreach (Stone stone in All)
                foreach (StoneValue value in stone.Values)
                    value.Entry = config.Bind("Stone - " + stone.Id, value.Name, value.Default,
                        new ConfigDescription(value.Description + Plugin.ServerNow, new AcceptableValueRange<float>(0f, value.Max), Plugin.Admin()));
        }

        static StoneValue Gain()
        {
            return new StoneValue("SkillGain", 25f, 300f, "How much faster its skills rise, in percent.");
        }

        static Offering[] Gift(string item, int amount, string item2, int amount2)
        {
            return item2 == null ? new[] { new Offering(item, amount) } : new[] { new Offering(item, amount), new Offering(item2, amount2) };
        }

        const Heightmap.Biome Shore = Heightmap.Biome.Meadows | Heightmap.Biome.BlackForest | Heightmap.Biome.Plains;

        internal static readonly Stone[] All =
        {
            // Meadows
            new Stone("Tyr", StoneKind.Path, Heightmap.Biome.Meadows, "ssov_land_meadows", Rune.Tiwaz,
                new[] { global::Skills.SkillType.Swords, global::Skills.SkillType.Knives, global::Skills.SkillType.Clubs, global::Skills.SkillType.Polearms,
                        global::Skills.SkillType.Spears, global::Skills.SkillType.Axes, global::Skills.SkillType.Unarmed, global::Skills.SkillType.Blocking },
                new[] { Gain() }, Gift("Flint", 10, "DeerHide", 5)),
            new Stone("Bragi", StoneKind.Always, Heightmap.Biome.Meadows, "ssov_land_meadows", Rune.Mannaz, null,
                new[] { new StoneValue("RestedLonger", 50f, 300f, "How much longer Rested lasts, in percent.") }, Gift("Flint", 10, "DeerHide", 5)),
            new Stone("Frigg", StoneKind.Cost, Heightmap.Biome.Meadows, "ssov_land_meadows", Rune.Othala, null,
                new[] { new StoneValue("FoodLonger", 50f, 300f, "How much longer food lasts, in percent."),
                        new StoneValue("RunSlower", 10f, 90f, "The cost: how much slower you run, in percent.", ValueRole.Cost) }, Gift("Flint", 10, "DeerHide", 5)),
            // Black Forest
            new Stone("Freyr", StoneKind.Path, Heightmap.Biome.BlackForest, "ssov_land_blackforest", Rune.Ingwaz,
                new[] { global::Skills.SkillType.WoodCutting, global::Skills.SkillType.Pickaxes, global::Skills.SkillType.Fishing, global::Skills.SkillType.Farming },
                new[] { Gain() }, Gift("Copper", 10, "TrollHide", 2)),
            new Stone("Ullr", StoneKind.Path, Heightmap.Biome.BlackForest, "ssov_land_blackforest", Rune.Eihwaz,
                new[] { global::Skills.SkillType.Bows, global::Skills.SkillType.Crossbows, global::Skills.SkillType.Sneak },
                new[] { Gain() }, Gift("Copper", 10, "TrollHide", 2)),
            new Stone("Idun", StoneKind.Always, Heightmap.Biome.BlackForest, "ssov_land_blackforest", Rune.Jera, null,
                new[] { new StoneValue("StaminaRegen", 25f, 300f, "How much faster your stamina comes back, in percent.") }, Gift("Copper", 10, "TrollHide", 2)),
            // Swamp
            new Stone("Hel", StoneKind.Cost, Heightmap.Biome.Swamp, "ssov_land_swamp", Rune.Hagalaz, null,
                new[] { new StoneValue("LowHealthDamage", 40f, 300f, "How much more damage you deal while your health is low, in percent."),
                        new StoneValue("LowHealthBelow", 30f, 90f, "Below how much of your health (in percent) the extra damage starts.", ValueRole.Fixed),
                        new StoneValue("MarkWeakness", 25f, 90f, "The cost: Hel's mark after you die with her stone takes this much (in percent) from your max health and stamina, until you take your things back from your grave or a day goes by.", ValueRole.Cost) },
                Gift("Iron", 10, "Guck", 5)),
            new Stone("Eir", StoneKind.Always, Heightmap.Biome.Swamp, "ssov_land_swamp", Rune.Berkano, null,
                new[] { new StoneValue("HealthRegen", 50f, 300f, "How much faster your health comes back, in percent.") }, Gift("Iron", 10, "Guck", 5)),
            new Stone("Mimir", StoneKind.Daily, Heightmap.Biome.Swamp, "ssov_land_swamp", Rune.Perthro, null,
                new[] { new StoneValue("MapRadius", 300f, 2000f, "Once a day, the daily power key shows your map this far around you (metres).") }, Gift("Iron", 10, "Guck", 5)),
            // Mountain
            new Stone("Skadi", StoneKind.Always, Heightmap.Biome.Mountain, "ssov_land_mountain", Rune.Isa, null,
                new[] { new StoneValue("ColdLess", 50f, 100f, "How much of the cold's and freezing's penalties it takes away, in percent."),
                        new StoneValue("FrostResistant", 1f, 1f, "1: you are resistant to frost damage (and the cold can't freeze you, only chill you, as with a frost resistance mead). 0: no.", ValueRole.Fixed) },
                Gift("Silver", 10, "WolfPelt", 3)),
            new Stone("Heimdall", StoneKind.Always, Heightmap.Biome.Mountain, "ssov_land_mountain", Rune.Algiz, null,
                new[] { new StoneValue("Range", 40f, 150f, "How far away (metres) an enemy coming for you shows on the minimap.") }, Gift("Silver", 10, "WolfPelt", 3)),
            // Plains
            new Stone("Thor", StoneKind.Always, Heightmap.Biome.Plains, "ssov_land_plains", Rune.Thurisaz, null,
                new[] { new StoneValue("CarryWeight", 100f, 1000f, "How much more you can carry.") }, Gift("BlackMetal", 10, "LoxPelt", 2)),
            new Stone("Baldr", StoneKind.Daily, Heightmap.Biome.Plains, "ssov_land_plains", Rune.Sowilo, null,
                new[] { new StoneValue("HealthLeft", 20f, 100f, "Once a day, a blow that would kill you leaves you with this much of your health (percent) instead."),
                        new StoneValue("UnharmedSeconds", 3f, 30f, "For how many seconds after that nothing can hurt you.") },
                Gift("BlackMetal", 10, "LoxPelt", 2)),
            new Stone("Hermod", StoneKind.Daily, Heightmap.Biome.Plains, "ssov_land_plains", Rune.Raidho, null,
                new[] { new StoneValue("RunFaster", 10f, 100f, "Once a day, the daily power key: while it lasts, running costs no stamina and you run this much faster (percent)."),
                        new StoneValue("Seconds", 60f, 600f, "How long his gift lasts.") },
                Gift("BlackMetal", 10, "LoxPelt", 2)),
            // Mistlands
            new Stone("Odin", StoneKind.Path, Heightmap.Biome.Mistlands, "ssov_land_mistlands", Rune.Ansuz,
                new[] { global::Skills.SkillType.ElementalMagic, global::Skills.SkillType.BloodMagic },
                new[] { Gain() }, Gift("Eitr", 5, "BlackCore", 1)),
            new Stone("Freyja", StoneKind.Daily, Heightmap.Biome.Mistlands, "ssov_land_mistlands", Rune.Fehu, null,
                new[] { new StoneValue("Damage", 15f, 300f, "How much more damage you deal while her blessing lasts, in percent."),
                        new StoneValue("KillHeal", 10f, 100f, "How much of your max health (percent) each kill gives back while it lasts."),
                        new StoneValue("Seconds", 60f, 600f, "How long her blessing lasts.") },
                Gift("Eitr", 5, "BlackCore", 1)),
            // Ashlands
            new Stone("Loki", StoneKind.Cost, Heightmap.Biome.AshLands, "ssov_land_ashlands", Rune.Kenaz, null,
                new[] { new StoneValue("SneakAttack", 50f, 300f, "How much harder your sneak attacks hit, in percent."),
                        new StoneValue("Quieter", 50f, 100f, "How much quieter you are while sneaking, in percent."),
                        new StoneValue("LessHealth", 20f, 90f, "The cost: how much less max health you have, in percent.", ValueRole.Cost) },
                Gift("FlametalNew", 10, null, 0)), // the Ashlands' flametal ("Flametal" is the old Ancient Metal)
            new Stone("Sigyn", StoneKind.Always, Heightmap.Biome.AshLands, "ssov_land_ashlands", Rune.Naudiz, null,
                new[] { new StoneValue("FireResistance", 50f, 75f, "How much less fire damage you take, in percent: 25, 50 or 75 (the game's slightly resistant, resistant, very resistant; the nearest one counts).") },
                Gift("FlametalNew", 10, null, 0)),
            // Deep North
            new Stone("Vidarr", StoneKind.Cost, Heightmap.Biome.DeepNorth, "ssov_land_deepnorth", Rune.Uruz, null,
                new[] { new StoneValue("MeleeDamage", 20f, 300f, "How much more damage your melee attacks deal, in percent."),
                        new StoneValue("WeakerBlock", 50f, 90f, "The cost: how much weaker your blocks are, in percent.", ValueRole.Cost) },
                Gift("FrostCore", 3, "Frostwood", 10)), // Frostcore, Timberwood
            // Any shore
            new Stone("Njord", StoneKind.Always, Shore, "ssov_land_coast", Rune.Laguz, null,
                new[] { new StoneValue("ShipSpeed", 10f, 100f, "How much faster a ship you steer sails, in percent."),
                        new StoneValue("SwimStamina", 50f, 100f, "How much less stamina swimming costs, in percent.") },
                Gift("SerpentScale", 5, null, 0)),
        };

        internal static IEnumerable<Stone> Placed()
        {
            return All;
        }
    }
}
