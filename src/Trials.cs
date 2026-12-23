using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // The gods' trials. The first touch of a stone gives its trial; until the character passes it the stone
    // sleeps: it can't be chosen or bound. Every found stone's trial counts at once, wherever the character
    // is. Stones found before the trials came (1.2.0) are awake. TrialsOn turns them off.
    enum TrialType { Block, Comfort, Foods, Trees, RangedKill, LowHealthKill, Poison, Freezing, Watch, Encumbered, CleanStreak, MagicKill, QuickKills, Backstab, NoShieldMeleeKill, Sail,
        Berries, Runestones, Running, Burning }

    class Trial
    {
        internal readonly TrialType Type;
        internal readonly float Goal;   // how much progress passes it
        internal readonly float Shown;  // the number in its text ({0})
        internal Trial(TrialType type, float goal, float shown) { Type = type; Goal = goal; Shown = shown; }
    }

    static class Trials
    {
        const float RangedDistance = 30f;
        const float QuickWindow = 60f;

        static readonly Dictionary<string, Trial> byStone = new Dictionary<string, Trial>
        {
            { "Tyr", new Trial(TrialType.Block, 5, 5) },
            { "Bragi", new Trial(TrialType.Comfort, 1, 5) },
            { "Frigg", new Trial(TrialType.Foods, 1, 3) },
            { "Freyr", new Trial(TrialType.Trees, 10, 10) },
            { "Ullr", new Trial(TrialType.RangedKill, 1, RangedDistance) },
            { "Hel", new Trial(TrialType.LowHealthKill, 1, 0) },  // the number is Hel's own threshold
            { "Eir", new Trial(TrialType.Poison, 1, 0) },
            { "Skadi", new Trial(TrialType.Freezing, 60, 60) },
            { "Heimdall", new Trial(TrialType.Watch, 60, 60) },
            { "Thor", new Trial(TrialType.Encumbered, 100, 100) },
            { "Baldr", new Trial(TrialType.CleanStreak, 3, 3) },
            { "Odin", new Trial(TrialType.MagicKill, 5, 5) },
            { "Freyja", new Trial(TrialType.QuickKills, 3, 3) },
            { "Loki", new Trial(TrialType.Backstab, 1, 0) },
            { "Vidarr", new Trial(TrialType.NoShieldMeleeKill, 5, 5) },
            { "Njord", new Trial(TrialType.Sail, 1000, 1000) },
            { "Idun", new Trial(TrialType.Berries, 5, 5) },  // a food can only be eaten again when it's half gone: 10 took too long
            { "Mimir", new Trial(TrialType.Runestones, 3, 3) },
            { "Hermod", new Trial(TrialType.Running, 500, 500) },
            { "Sigyn", new Trial(TrialType.Burning, 15, 15) },
        };

        static readonly string[] Berries = { "Raspberry", "Blueberries", "Cloudberry", "Vineberry" };

        internal static bool Enabled { get { return Plugin.TrialsOn.Value; } }

        internal static Trial Of(Stone stone)
        {
            Trial trial;
            return stone != null && byStone.TryGetValue(stone.Id, out trial) ? trial : null;
        }

        // Awake: its trial is passed (or trials are off, or it has none; a stone bound to the altar is awake
        // too, in case trials were turned on after it was bound).
        internal static bool IsAwake(Player player, Stone stone)
        {
            return !Enabled || Of(stone) == null || StoneData.IsAwake(player, stone.Id) || StoneData.HasBound(player, stone.Id);
        }

        // ssov_reset / ssov_awakeall: forget what's kept while playing.
        internal static void Reset()
        {
            live.Clear();
            told.Clear();
            killTimes.Clear();
            Changed();
        }

        static float ShownNumber(Stone stone, Trial trial)
        {
            return trial.Type == TrialType.LowHealthKill ? Stone.Find("Hel").V(1) : trial.Shown;
        }

        // What the trial asks, with its number.
        internal static string Text(Stone stone)
        {
            Trial trial = Of(stone);
            return trial == null ? "" : Texts.Get(stone.Key + "_trial", Stone.Num(ShownNumber(stone, trial)));
        }

        // "Trial: ... (3/5)" (short: without "Trial:", for the altar's rows).
        internal static string Line(Player player, Stone stone, bool shortLine = false)
        {
            Trial trial = Of(stone);
            if (trial == null) return "";
            return Texts.Get(shortLine ? "ssov_trial_short" : "ssov_trial_line", Text(stone), Mathf.FloorToInt(Progress(player, stone)).ToString(), Stone.Num(trial.Goal));
        }

        // ---- progress ----

        // The progress of the local player's trials, kept here while they play (and saved on whole steps).
        static readonly Dictionary<string, float> live = new Dictionary<string, float>();
        static readonly Dictionary<string, int> told = new Dictionary<string, int>(); // the best step told, per stone
        static Player liveFor;

        static float Progress(Player player, Stone stone)
        {
            if (player != liveFor)
            {
                live.Clear();
                told.Clear();
                liveFor = player;
            }
            float value;
            if (!live.TryGetValue(stone.Id, out value)) live[stone.Id] = value = StoneData.TrialProgress(player, stone.Id);
            return value;
        }

        // The found, sleeping stone of this character whose trial is of this type. Asked many times a frame,
        // so worked out once a second (or when a stone is found or wakes).
        static readonly Dictionary<TrialType, Stone> open = new Dictionary<TrialType, Stone>();
        static Player openFor;
        static float openNext;

        internal static void Changed() { openNext = 0f; }

        static Stone OpenOf(Player player, TrialType type)
        {
            if (!Enabled || player == null) return null;
            if (player != openFor || Time.time >= openNext)
            {
                openFor = player;
                openNext = Time.time + 1f;
                open.Clear();
                List<string> found = StoneData.Found(player), awake = StoneData.Awake(player), bound = StoneData.Bound(player);
                foreach (Stone stone in Stone.All)
                {
                    Trial trial = Of(stone);
                    // (A bound stone is awake too, though not on the list: bound while trials were off.)
                    if (trial != null && found.Contains(stone.Id) && !awake.Contains(stone.Id) && !bound.Contains(stone.Id) && !open.ContainsKey(trial.Type)) open[trial.Type] = stone;
                }
            }
            Stone result;
            return open.TryGetValue(type, out result) ? result : null;
        }

        static void Add(Player player, TrialType type, float amount)
        {
            Stone stone = OpenOf(player, type);
            if (stone != null) SetProgress(player, stone, Progress(player, stone) + amount, true);
        }

        // Back to nothing (a broken streak, an interrupted watch), without a message.
        static void Restart(Player player, TrialType type)
        {
            Stone stone = OpenOf(player, type);
            if (stone != null && Progress(player, stone) > 0f) SetProgress(player, stone, 0f, false);
        }

        static void SetProgress(Player player, Stone stone, float value, bool tell)
        {
            Trial trial = Of(stone);
            float before = Progress(player, stone);
            if (value >= trial.Goal)
            {
                Awaken(player, stone);
                return;
            }
            live[stone.Id] = value;
            // Saved in steps (every whole one for counts, a twentieth of the goal for time and distance);
            // Freyja's kills in the last minute aren't saved at all.
            float save = trial.Goal <= 10f ? 1f : trial.Goal / 20f;
            if (trial.Type != TrialType.QuickKills && Mathf.FloorToInt(value / save) != Mathf.FloorToInt(before / save))
                StoneData.SetTrialProgress(player, stone.Id, Mathf.Floor(value / save) * save);
            if (!tell || value <= before) return;
            // A count shows each step; time and distance every quarter.
            float step = trial.Goal <= 10f ? 1f : trial.Goal / 4f;
            int reached = Mathf.FloorToInt(value / step);
            if (reached <= Mathf.FloorToInt(before / step)) return;
            // A timed trial that started over (out of the fire, the night ended) doesn't tell the same
            // quarter again: only a new best.
            int best;
            if (trial.Goal > 10f && told.TryGetValue(stone.Id, out best) && reached <= best) return;
            told[stone.Id] = reached;
            player.Message(MessageHud.MessageType.TopLeft, Texts.Get("ssov_trial_progress", "$" + stone.Key + "_god", Mathf.FloorToInt(value).ToString(), Stone.Num(trial.Goal)), 0, Runes.Icon(stone));
        }

        internal static void Awaken(Player player, Stone stone)
        {
            StoneData.AddAwake(player, stone.Id);
            live.Remove(stone.Id);
            Changed();
            StandingStone.HoverChanged();
            player.Message(MessageHud.MessageType.Center, Texts.Get("ssov_awakened", stone.NameToken), 0, Runes.Icon(stone));
            Effects.Moment("awaken", player.transform.position);
            Plugin.Debug(stone.Id + "'s stone awakened");
        }

        // The first touch of a stone: its trial is given. No message of its own: the stone's text (E) or the
        // "this stone sleeps" message (Shift+E) already tells it, and one message at a time is enough.
        internal static void Give(Player player, Stone stone)
        {
            Changed();
            // Found while trials are off: it stays awake if they're turned on later.
            if (!Enabled) StoneData.AddAwake(player, stone.Id);
        }

        // ---- what happens ----

        static readonly List<float> killTimes = new List<float>();
        static readonly System.Reflection.MethodInfo getLeftItem = AccessTools.Method(typeof(Humanoid), "GetLeftItem");

        static bool HasShield(Player player)
        {
            ItemDrop.ItemData left = getLeftItem != null ? getLeftItem.Invoke(player, null) as ItemDrop.ItemData : null;
            return left != null && left.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Shield;
        }

        // The local player killed a creature.
        internal static void OnKill(Skills.SkillType skill, float distance)
        {
            Player player = Player.m_localPlayer;
            if (player == null || player.IsDead() || !Enabled) return;
            if ((skill == Skills.SkillType.Bows || skill == Skills.SkillType.Crossbows) && distance >= RangedDistance) Add(player, TrialType.RangedKill, 1f);
            if (player.GetHealthPercentage() < Stone.Find("Hel").P(1)) Add(player, TrialType.LowHealthKill, 1f);
            Add(player, TrialType.CleanStreak, 1f);
            if (skill == Skills.SkillType.ElementalMagic || skill == Skills.SkillType.BloodMagic) Add(player, TrialType.MagicKill, 1f);
            if (Powers.IsMelee(skill) && !HasShield(player)) Add(player, TrialType.NoShieldMeleeKill, 1f);
            Stone quick = OpenOf(player, TrialType.QuickKills);
            if (quick != null)
            {
                killTimes.Add(Time.time);
                killTimes.RemoveAll(t => Time.time - t > QuickWindow);
                // The kills within the last minute (fewer than before: older ones ran out, no message).
                SetProgress(player, quick, killTimes.Count, killTimes.Count > Progress(player, quick));
            }
        }

        internal static void OnBlock() { Add(Player.m_localPlayer, TrialType.Block, 1f); }
        internal static void OnTree() { Add(Player.m_localPlayer, TrialType.Trees, 1f); }
        internal static void OnBackstab() { Add(Player.m_localPlayer, TrialType.Backstab, 1f); }
        internal static void OnHurt() { Restart(Player.m_localPlayer, TrialType.CleanStreak); }

        internal static void OnRested(Player player)
        {
            Trial trial = byStone["Bragi"];
            if (player.GetComfortLevel() >= trial.Shown) Add(player, TrialType.Comfort, 1f);
        }

        // ---- over time ----

        static readonly int poisonHash = "Poison".GetStableHashCode();
        static readonly int freezingHash = "Freezing".GetStableHashCode();
        static readonly int burningHash = "Burning".GetStableHashCode();
        static bool running;
        static Vector3 lastRun;
        static bool poisoned;
        static Vector3 lastWalk, lastSail;
        static bool walking, sailing;
        static float slowNext;

        internal static void Tick()
        {
            Player player = Player.m_localPlayer;
            if (player == null || !Enabled || player.IsDead() || player.IsTeleporting())
            {
                poisoned = walking = sailing = running = false;
                if (player == null || (player.IsDead())) killTimes.Clear();
                return;
            }
            float dt = Time.deltaTime;
            SEMan seman = player.GetSEMan();

            // Once a second: Frigg's three foods at once; Freyja's kills older than a minute run out.
            if (Time.time >= slowNext)
            {
                slowNext = Time.time + 1f;
                if (player.GetFoods().Count >= byStone["Frigg"].Shown) Add(player, TrialType.Foods, 1f);
                Stone quick = OpenOf(player, TrialType.QuickKills);
                if (quick != null)
                {
                    killTimes.RemoveAll(t => Time.time - t > QuickWindow);
                    if (killTimes.Count < Progress(player, quick)) SetProgress(player, quick, killTimes.Count, false);
                }
            }

            // Eir: poisoned, then the poison wore off and the player lives.
            if (seman.HaveStatusEffect(poisonHash)) poisoned = true;
            else if (poisoned)
            {
                poisoned = false;
                Add(player, TrialType.Poison, 1f);
            }

            // Skadi: freezing, held out. Sigyn: burning, held out.
            if (seman.HaveStatusEffect(freezingHash)) Add(player, TrialType.Freezing, dt);
            else Restart(player, TrialType.Freezing);
            if (seman.HaveStatusEffect(burningHash)) Add(player, TrialType.Burning, dt);
            else Restart(player, TrialType.Burning);

            // Hermod: running on their own feet.
            Vector3 now = player.transform.position;
            if (player.IsRunning() && player.IsOnGround() && !player.IsAttached() && player.GetStandingOnShip() == null)
            {
                if (running)
                {
                    float step = new Vector2(now.x - lastRun.x, now.z - lastRun.z).magnitude;
                    if (step < 5f) Add(player, TrialType.Running, step);
                }
                running = true;
                lastRun = now;
            }
            else running = false;

            // Heimdall: a watch in the mountains at night (not in bed).
            if (EnvMan.IsNight() && player.GetCurrentBiome() == Heightmap.Biome.Mountain && !player.InBed()) Add(player, TrialType.Watch, dt);
            else Restart(player, TrialType.Watch);

            // Thor: walking while over-encumbered.
            Vector3 here = player.transform.position;
            // On their own feet: not riding a ship, a cart or a mount.
            if (player.IsEncumbered() && player.IsOnGround() && !player.IsAttached() && player.GetStandingOnShip() == null && player.GetControlledShip() == null)
            {
                if (walking)
                {
                    float step = new Vector2(here.x - lastWalk.x, here.z - lastWalk.z).magnitude;
                    if (step < 5f) Add(player, TrialType.Encumbered, step);
                }
                walking = true;
                lastWalk = here;
            }
            else walking = false;

            // Njord: sailing a ship the player steers.
            Ship ship = player.GetControlledShip();
            if (ship != null)
            {
                Vector3 at = ship.transform.position;
                if (sailing)
                {
                    float step = new Vector2(at.x - lastSail.x, at.z - lastSail.z).magnitude;
                    if (step < 10f) Add(player, TrialType.Sail, step);
                }
                sailing = true;
                lastSail = at;
            }
            else sailing = false;
        }

        // ---- patches ----

        // Idun: berries eaten.
        [HarmonyPatch(typeof(Player), "EatFood")]
        static class EatPatch
        {
            static void Postfix(Player __instance, ItemDrop.ItemData item, bool __result)
            {
                if (!__result || __instance != Player.m_localPlayer || item == null || item.m_dropPrefab == null) return;
                if (System.Array.IndexOf(Berries, item.m_dropPrefab.name) >= 0) Add(__instance, TrialType.Berries, 1f);
            }
        }

        // Mimir: the game's runestones read, each one once (by where it stands, kept with the character). The
        // boss stones of the spawn circle are runestones to the game too; they don't count.
        [HarmonyPatch(typeof(RuneStone), "Interact")]
        static class RuneStonePatch
        {
            static void Postfix(RuneStone __instance, Humanoid character, bool hold)
            {
                Player player = character as Player;
                if (hold || player == null || player != Player.m_localPlayer || __instance.GetComponent<BossStone>() != null) return;
                if (OpenOf(player, TrialType.Runestones) == null) return;
                Vector3 p = __instance.transform.position;
                if (StoneData.AddRuneRead(player, Mathf.RoundToInt(p.x) + ":" + Mathf.RoundToInt(p.z))) Add(player, TrialType.Runestones, 1f);
            }
        }

        [HarmonyPatch(typeof(Humanoid), "BlockAttack")]
        static class BlockPatch
        {
            static void Postfix(Humanoid __instance, bool __result)
            {
                if (__result && __instance == Player.m_localPlayer) OnBlock();
            }
        }

        [HarmonyPatch(typeof(SE_Rested), "UpdateTTL")]
        static class RestedPatch
        {
            static void Postfix(SE_Rested __instance)
            {
                Player player = __instance.m_character as Player;
                if (player != null && player == Player.m_localPlayer && Enabled) OnRested(player);
            }
        }

        // The local player lost health (Baldr's streak breaks).
        [HarmonyPatch(typeof(Character), "ApplyDamage")]
        static class HurtPatch
        {
            static void Prefix(Character __instance, out float __state)
            {
                __state = __instance == Player.m_localPlayer ? __instance.GetHealth() : 0f;
            }

            static void Postfix(Character __instance, float __state)
            {
                if (__instance == Player.m_localPlayer && __instance.GetHealth() < __state - 0.01f) OnHurt();
            }
        }

        // A tree falls (the game spawns its log): the player who felled it is told. This runs on the game
        // that owns the tree, which may be another player's.
        [HarmonyPatch(typeof(TreeBase), "RPC_Damage")]
        static class TreePatch
        {
            internal static Player hitter;
            static void Prefix(HitData hit) { hitter = hit != null ? hit.GetAttacker() as Player : null; }
            static void Postfix() { hitter = null; }
        }

        [HarmonyPatch(typeof(TreeBase), "SpawnLog")]
        static class LogPatch
        {
            static void Postfix()
            {
                if (TreePatch.hitter != null) TrialEvents.Send(TreePatch.hitter, TrialEvents.Tree, 0, 0f);
                TreePatch.hitter = null;
            }
        }

        // A sneak attack: the game marks the creature's backstab time when it lands one (on the game that owns
        // the creature); the attacker is told. A mod may take the game's sneak attacks away (Path of Valheiman
        // does), and Loki's trial could never be passed: so a blow that hurt a creature which hadn't noticed
        // anyone, by the game's own rule for one, counts too. That is looked at before the other mods.
        [HarmonyPatch(typeof(Character), "RPC_Damage")]
        static class BackstabPatch
        {
            internal struct Before
            {
                internal float Time, Health;
                internal bool Unseen;
            }

            [HarmonyPriority(int.MaxValue)] // (before Priority.First too, where that mod does it)
            static void Prefix(Character __instance, HitData hit, float ___m_backstabTime, out Before __state)
            {
                __state = new Before();
                __state.Time = ___m_backstabTime;
                if (hit == null || Time.time - ___m_backstabTime <= 300f) return;
                Player by = hit.GetAttacker() as Player;
                // (that mod takes the bonus off the weapons themselves; elsewhere a weapon without one can't sneak attack)
                if (by == null || hit.m_skill == Skills.SkillType.None || (hit.m_backstabBonus <= 1f && !PovSupport.NoSneakBonus)) return;
                __state.Unseen = PovSupport.Unseen(__instance, by);
                __state.Health = __instance.GetHealth();
            }

            static void Postfix(Character __instance, HitData hit, float ___m_backstabTime, Before __state)
            {
                if (hit == null) return;
                Player attacker = hit.GetAttacker() as Player;
                if (attacker == null) return;
                Remember(__instance, attacker, hit.m_skill);
                if (__instance.IsTamed()) return;
                if (___m_backstabTime == __state.Time && !(__state.Unseen && __instance.GetHealth() < __state.Health)) return;
                TrialEvents.Send(attacker, TrialEvents.Backstab, 0, 0f);
            }
        }

        // Burning and poison hurt with no attacker, so a creature finished by them would count for no one: the
        // player who hit it last (within a while) gets the kill, with the skill of that hit.
        struct LastHit
        {
            internal Player Player;
            internal Skills.SkillType Skill;
            internal float Time;
        }

        const float LastHitTime = 20f;
        static readonly Dictionary<int, LastHit> lastHits = new Dictionary<int, LastHit>();

        static void Remember(Character target, Player attacker, Skills.SkillType skill)
        {
            if (lastHits.Count > 256)
            {
                List<int> old = new List<int>();
                foreach (KeyValuePair<int, LastHit> pair in lastHits)
                    if (Time.time - pair.Value.Time > LastHitTime) old.Add(pair.Key);
                foreach (int key in old) lastHits.Remove(key);
            }
            lastHits[target.GetInstanceID()] = new LastHit { Player = attacker, Skill = skill, Time = Time.time };
        }

        internal static Player LastHitter(Character target, out Skills.SkillType skill)
        {
            LastHit hit;
            skill = Skills.SkillType.None;
            if (!lastHits.TryGetValue(target.GetInstanceID(), out hit)) return null;
            lastHits.Remove(target.GetInstanceID());
            if (hit.Player == null || Time.time - hit.Time > LastHitTime) return null;
            skill = hit.Skill;
            return hit.Player;
        }
    }

    // What a creature's or a tree's owner (any player's game, or the server) tells the player who killed,
    // felled or backstabbed it.
    static class TrialEvents
    {
        internal const int Kill = 0, Backstab = 1, Tree = 2;
        const string Rpc = "SSoV_Event";

        internal static void RegisterRpcs()
        {
            ZRoutedRpc.instance.Register<ZPackage>(Rpc, (sender, package) => Handle(package.ReadInt(), package.ReadInt(), package.ReadSingle()));
        }

        internal static void Send(Player to, int type, int skill, float distance)
        {
            if (to == null) return;
            if (to == Player.m_localPlayer)
            {
                Handle(type, skill, distance);
                return;
            }
            if (ZRoutedRpc.instance == null) return;
            ZPackage package = new ZPackage();
            package.Write(type);
            package.Write(skill);
            package.Write(distance);
            ZRoutedRpc.instance.InvokeRoutedRPC(to.GetOwner(), Rpc, package);
        }

        static void Handle(int type, int skill, float distance)
        {
            switch (type)
            {
                case Kill:
                    Powers.HealIfBlessed();
                    Trials.OnKill((Skills.SkillType)skill, distance);
                    break;
                case Backstab:
                    Trials.OnBackstab();
                    break;
                case Tree:
                    Trials.OnTree();
                    break;
            }
        }
    }
}
