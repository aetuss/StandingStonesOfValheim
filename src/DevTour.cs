#if SSOV_DEV
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace StandingStonesOfValheim
{
    // Development only (built with build.ps1 -Dev, never in a release): the mod tests itself in the game, with no
    // one at the keyboard. Asked for by a file, BepInEx/config/SSoV_autotour.txt: a character's name, a world's and
    // what to do, a line each. The game makes the character and the world if they aren't there, does the checks,
    // writes tour.txt and pictures into BepInEx/config/SSoV_tour/<time>/ and quits. The file is renamed as it's
    // read, so the next start is as usual.
    // What to do: "full" everything; "numbers" the checks without the visit to each stone; "old_make" (also built
    // into 1.1.1, SSOV_OLD) a character and world of the old version; "old_check" the same ones opened with this one.
    [HarmonyPatch(typeof(FejdStartup), "Start")]
    static class DevTour
    {
        static StreamWriter notes;
        static string dir;
        static bool begun;
        static int good, bad, other;
        static readonly List<string> errors = new List<string>();

        static string Flag { get { return Path.Combine(Paths.ConfigPath, "SSoV_autotour.txt"); } }

        static void Postfix()
        {
            if (begun || !File.Exists(Flag)) return;
            begun = true;
            string[] lines = File.ReadAllLines(Flag);
            string used = Flag + ".used";
            if (File.Exists(used)) File.Delete(used);
            File.Move(Flag, used);
            if (lines.Length < 3) { Plugin.Log.LogWarning("Tour: its file wants a character, a world and what to do, a line each"); return; }
            Plugin.Instance.StartCoroutine(Run(lines[0].Trim(), lines[1].Trim(), lines[2].Trim()));
        }

        // ---- notes ----

        static void Note(string what)
        {
            Plugin.Log.LogInfo("Tour: " + what);
            if (notes != null) { notes.WriteLine(System.DateTime.Now.ToString("HH:mm:ss") + " " + what); notes.Flush(); }
        }

        static void Check(string what, bool ok, string detail = "")
        {
            if (ok) good++;
            else bad++;
            Note((ok ? "  ok    " : "  FAIL  ") + what + (detail.Length > 0 ? ": " + detail : ""));
        }

        // A step whose error is noted and doesn't stop the rest.
        static void Safe(string what, System.Action step)
        {
            try { step(); }
            catch (System.Exception e)
            {
                bad++;
                Note("  FAIL  " + what + " threw: " + (e.InnerException ?? e));
            }
        }

        static void OnLog(string text, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error) return;
            string line = type + ": " + text + (string.IsNullOrEmpty(stack) ? "" : " @ " + stack.Split('\n')[0]);
            bool ours = (text + stack).Contains("StandingStones");
            if (errors.Count < 400) errors.Add((ours ? "[OURS] " : "") + line);
        }

        // Presses the first button on the screen that says this (another mod's window in the way, or its list).
        static bool Press(string says)
        {
            foreach (Button button in Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
            {
                if (!button.isActiveAndEnabled || !button.interactable) continue;
                foreach (TMPro.TMP_Text label in button.GetComponentsInChildren<TMPro.TMP_Text>())
                    if (label.text != null && label.text.IndexOf(says, System.StringComparison.CurrentCultureIgnoreCase) >= 0)
                    {
                        Note("  pressed: " + label.text);
                        button.onClick.Invoke();
                        return true;
                    }
            }
            return false;
        }

        static IEnumerator Wait(float seconds) { yield return new WaitForSecondsRealtime(seconds); }

        static IEnumerator Picture(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            yield return null;
            yield return null;
        }

        static void Quit()
        {
            Note("errors in the log: " + errors.Count);
            Dictionary<string, int> counted = new Dictionary<string, int>();
            foreach (string e in errors) { int n; counted.TryGetValue(e, out n); counted[e] = n + 1; }
            foreach (KeyValuePair<string, int> e in counted) Note("  x" + e.Value + " " + e.Key);
            Note("RESULT: " + good + " ok, " + other + " differ, " + bad + " FAIL");
            Note("done");
            if (notes != null) { notes.Close(); notes = null; }
            Application.Quit();
        }

        // ---- from the main menu into the world ----

        static IEnumerator Run(string character, string world, string what)
        {
            dir = Path.Combine(Path.Combine(Paths.ConfigPath, "SSoV_tour"), System.DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            Directory.CreateDirectory(dir);
            notes = new StreamWriter(Path.Combine(dir, "tour.txt"));
            Application.logMessageReceived += OnLog;
            Note("StandingStonesOfValheim " + Plugin.Version + ", " + what + ", character " + character + ", world " + world);
            foreach (KeyValuePair<string, BepInEx.PluginInfo> info in BepInEx.Bootstrap.Chainloader.PluginInfos) Note("  mod: " + info.Value.Metadata.Name + " " + info.Value.Metadata.Version);
            float giveUp = Time.realtimeSinceStartup + 1500f; // (a world made by another mod takes minutes)
            while (FejdStartup.instance == null || !Traverse.Create(FejdStartup.instance).Field("m_mainMenu").GetValue<GameObject>().activeInHierarchy)
            {
                if (Time.realtimeSinceStartup > giveUp) { Check("main menu", false, "never came"); Quit(); yield break; }
                yield return Wait(1f);
            }
            yield return Wait(3f);
            Traverse menu = Traverse.Create(FejdStartup.instance);
            menu.Method("OnStartGame").GetValue();
            yield return Wait(2f);
            if (!PlayerProfile.HaveProfile(character.ToLower()))
            {
                Note("making a new character");
                menu.Method("OnCharacterNew").GetValue();
                yield return Wait(2f);
                Traverse.Create(menu.Field("m_csNewCharacterName").GetValue()).Property("text").SetValue(character);
                menu.Method("OnNewCharacterDone", new object[] { true }).GetValue();
                yield return Wait(3f);
            }
            menu.Method("SetSelectedProfile", new object[] { character.ToLower() }).GetValue();
            yield return Wait(1f);
            menu.Method("OnCharacterStart").GetValue();
            yield return Wait(3f);
            if (menu.Method("FindWorld", new object[] { world }).GetValue() == null)
            {
                Note("making a new world");
                menu.Method("OnWorldNew").GetValue();
                yield return Wait(2f);
                Traverse.Create(menu.Field("m_newWorldName").GetValue()).Property("text").SetValue(world);
                menu.Method("OnNewWorldDone", new object[] { true }).GetValue();
                yield return Wait(3f);
            }
            object chosen = menu.Method("FindWorld", new object[] { world }).GetValue();
            if (chosen == null) { Check("world", false, "no world named " + world); Quit(); yield break; }
            menu.Field("m_world").SetValue(chosen);
            Toggle open = menu.Field("m_openServerToggle").GetValue<Toggle>();
            if (open != null) open.isOn = false;
            menu.Method("OnWorldStart").GetValue();
            Note("starting the world");
            while (Player.m_localPlayer == null || ZNetScene.instance == null)
            {
                if (Time.realtimeSinceStartup > giveUp) { Check("into the world", false, "never came in"); Quit(); yield break; }
                yield return Wait(1f);
            }
            Safely(true);
            StandsBefore();
            yield return Wait(25f); // (the stones of an existing world are looked for 10 s after it loads)
            // (a new character's first flight: nothing hurts them, and no window stays open)
            float landed = Time.realtimeSinceStartup + 180f;
            while ((Player.m_localPlayer.InIntro() || Player.m_localPlayer.InCutscene()) && Time.realtimeSinceStartup < landed) yield return Wait(1f);
            Note("in the world, flying " + Player.m_localPlayer.InIntro());
            if (what == "old_make") yield return OldMake();
#if !SSOV_OLD
            else if (what == "old_check") yield return OldCheck();
            else if (what == "death") { StoneData.AddFound(Player.m_localPlayer, "Hel"); StoneData.AddAwake(Player.m_localPlayer, "Hel"); yield return Death(); }
            else if (what.StartsWith("look ")) yield return Looks(what.Substring(5).Split(' '));
            else if (what == "english") yield return English();
            else if (what == "house") yield return House();
            else if (what.StartsWith("page ")) yield return PagePictures(what.Substring(5).Split(' '));
            else if (what == "pages")
            {
                foreach (Stone stone in Stone.All) { StoneData.AddFound(Player.m_localPlayer, stone.Id); if (stone.Kind != StoneKind.Cost) StoneData.AddAwake(Player.m_localPlayer, stone.Id); }
                yield return Pages();
            }
            else if (what.StartsWith("things ")) yield return Things(what.Substring(7).Split(' '));
            else yield return All(what == "full");
#endif
            Quit();
        }

        // Where stones already stand, by the game's own records: each must be on the game's list too.
        static void StandsBefore()
        {
#if !SSOV_OLD
            Plugin.Instance.StartCoroutine(Stands());
#endif
        }

#if !SSOV_OLD
        static IEnumerator Stands()
        {
            yield return Wait(24f);
            Dictionary<ZDOID, ZDO> zdos = Traverse.Create(ZDOMan.instance).Field("m_objectsByID").GetValue<Dictionary<ZDOID, ZDO>>();
            int stand = 0, listed = 0;
            foreach (ZDO zdo in zdos.Values)
                foreach (Stone stone in Stone.All)
                {
                    if (zdo.GetInt(ZDOVars.s_location) != stone.LocationName.GetStableHashCode()) continue;
                    stand++;
                    ZoneSystem.LocationInstance i;
                    if (ZoneSystem.instance.m_locationInstances.TryGetValue(ZoneSystem.GetZone(zdo.GetPosition()), out i) && i.m_location.m_prefabName == stone.LocationName && i.m_placed) listed++;
                }
            Check("stones that stand are on the game's list", stand == listed, listed + " of " + stand);
        }
#endif

        static void Safely(bool on)
        {
            Player player = Player.m_localPlayer;
            if (player == null) return;
            player.SetGodMode(on);
            player.SetGhostMode(true);
        }

        static bool Placed(out string counts)
        {
            Dictionary<string, int> n = new Dictionary<string, int>();
            foreach (ZoneSystem.LocationInstance i in ZoneSystem.instance.GetLocationList())
                if (i.m_location != null && i.m_location.m_prefabName != null && i.m_location.m_prefabName.StartsWith("SSoV_"))
                {
                    int c;
                    n.TryGetValue(i.m_location.m_prefabName, out c);
                    n[i.m_location.m_prefabName] = c + 1;
                }
            bool all = true;
            List<string> parts = new List<string>();
            foreach (Stone stone in Stone.All)
            {
                int c;
                n.TryGetValue(stone.LocationName, out c);
                parts.Add(stone.Id + " " + c);
                if (c == 0) all = false;
            }
            counts = string.Join(", ", parts.ToArray());
            return all;
        }

        // ---- a character and world of the old version ----

        static IEnumerator OldMake()
        {
            string counts;
            bool all = Placed(out counts);
            Check("every stone in the old version's world", all, counts);
            Player player = Player.m_localPlayer;
            foreach (string id in new[] { "Tyr", "Thor", "Hel" }) StoneData.AddFound(player, id);
            StoneData.AddBound(player, "Tyr");
            StoneData.SetActive(player, Stone.Find("Thor"));
            StoneEffects.Apply(player);
            StoneData.SetLastDaily(player, "Freyja", 3);
            StoneData.SetMarkUntil(player, ZNet.instance.GetTimeSeconds() + 900);
            Check("Thor chosen in the old version", StoneEffects.LocalHas("Thor"));
            yield return Wait(3f);
            Game.instance.SavePlayerProfile(true);
            ZNet.instance.Save(true);
            yield return Wait(8f);
            Note("saved");
        }

#if !SSOV_OLD
        static string AltarsKept()
        {
            string all = "";
            int hash = RuneAltar.PrefabName.GetStableHashCode();
            Dictionary<ZDOID, ZDO> zdos = Traverse.Create(ZDOMan.instance).Field("m_objectsByID").GetValue<Dictionary<ZDOID, ZDO>>();
            foreach (ZDO zdo in zdos.Values) if (zdo.GetPrefab() == hash) all += " " + zdo.GetPosition().ToString("F1") + (zdo.Persistent ? "" : " not kept");
            return zdos.Count + " objects, altars:" + all + "; player at " + Player.m_localPlayer.transform.position.ToString("F1");
        }

        static IEnumerator OldCheck()
        {
            Player player = Player.m_localPlayer;
            yield return Wait(20f);
            string counts;
            bool all = Placed(out counts);
            Check("the new gods' stones added to the old world", all, counts);
            Check("the world marked as done", ZoneSystem.instance.GetGlobalKey(ExistingWorlds.DoneKey));
            foreach (string id in new[] { "Tyr", "Thor", "Hel" })
            {
                Check(id + " still found", StoneData.HasFound(player, id));
                Check(id + " awake", Trials.IsAwake(player, Stone.Find(id)));
            }
            Check("Tyr still bound", StoneData.HasBound(player, "Tyr"));
            Check("Thor still chosen and working", StoneEffects.LocalHas("Thor"));
            Check("Freyja's last day kept", StoneData.LastDaily(player, "Freyja") == 3, StoneData.LastDaily(player, "Freyja").ToString());
            Check("Hel's mark kept", HelMark.IsMarked(player));
            // the altar the old version's run built
            Note("  " + AltarsKept());
            foreach (ZDO zdo in Traverse.Create(ZDOMan.instance).Field("m_objectsByID").GetValue<Dictionary<ZDOID, ZDO>>().Values)
                if (zdo.GetPrefab() == RuneAltar.PrefabName.GetStableHashCode()) { player.TeleportTo(zdo.GetPosition() + new Vector3(2f, 1f, 2f), Quaternion.identity, true); break; }
            yield return Arrived();
            yield return Wait(4f);
            RuneAltarPiece altar = null;
            foreach (RuneAltarPiece a in Object.FindObjectsByType<RuneAltarPiece>(FindObjectsSortMode.None)) if (Vector3.Distance(a.transform.position, player.transform.position) < 30f) altar = a;
            Check("the old altar still stands", altar != null, altar != null ? Vector3.Distance(altar.transform.position, player.transform.position).ToString("F1") + " m away" : "");
            if (altar != null)
            {
                Bounds b = Seen(altar.transform);
                Check("it has the new model, on the ground", altar.GetComponentsInChildren<AltarBowls>(true).Length == 1, "size " + b.size.ToString("F1") + ", foot " + (b.min.y - Effects.OnGround(altar.transform.position).y).ToString("F2"));
                WearNTear wear = altar.GetComponent<WearNTear>();
                Check("it's whole", wear != null && wear.GetHealthPercentage() > 0.99f, wear != null ? wear.GetHealthPercentage().ToString("F2") : "no wear");
                Safe("old altar", () => altar.Interact(player, false, false));
                yield return Wait(1f);
                Check("its window opens", AltarPanel.IsOpen);
                yield return Picture("old_altar_window");
                AltarPanel.Close();
                yield return Wait(1f);
                Camera cam = Utils.GetMainCamera();
                GameCamera.instance.enabled = false;
                yield return Shoot(cam, altar.transform.position, altar.transform.forward * 2.4f + Vector3.up * 2f, 0.6f, "old_altar");
                yield return Shoot(cam, altar.transform.position, altar.transform.forward * -2.4f + Vector3.up * 2f, 0.6f, "old_altar_2");
                GameCamera.instance.enabled = true;
            }
            foreach (KeyValuePair<BepInEx.Configuration.ConfigDefinition, BepInEx.Configuration.ConfigEntryBase> e in Plugin.Instance.Config) Note("  setting " + e.Key.Key + " = " + e.Value.GetSerializedValue());
            Check("a stone not found before sleeps", !Trials.IsAwake(player, Stone.Find("Odin")));
            // (the old version's run opened the map at the first stone of Tyr and of Odin, and nowhere else)
            foreach (string id in new[] { "Tyr", "Hel", "Thor", "Odin" })
            {
                List<ZoneSystem.LocationInstance> places = Commands.Instances(Stone.Find(id));
                string open = "";
                int onMap = 0, right = 0;
                foreach (ZoneSystem.LocationInstance place in places)
                {
                    bool explored = (bool)AccessTools.Method(typeof(Minimap), "IsExplored", new[] { typeof(Vector3) }).Invoke(Minimap.instance, new object[] { place.m_position });
                    bool pinned = (";" + StoneData.SeenHere(player) + ";").Contains(";" + id + ":" + Mathf.RoundToInt(place.m_position.x) + ":" + Mathf.RoundToInt(place.m_position.z) + ";");
                    if (pinned) onMap++;
                    if (pinned == (explored && id != "Odin")) right++;
                    open += (explored ? " open" : " fog") + (pinned ? "+pin" : "");
                }
                Check(id + "'s old finds on the map", right == places.Count && (id != "Tyr" || onMap > 0), open);
            }
            Check("asked once for this world", !StoneData.OldFindsWait(player));
            yield return Pages();
        }

        // ---- everything ----

        static IEnumerator All(bool visits)
        {
            string counts;
            bool all = Placed(out counts);
            Check("every stone in the new world", all, counts);
            Vector3 home = Player.m_localPlayer.transform.position;
            Midday();
            Safe("per-frame cost", Cost);
            yield return TrialsStage();
            if (visits) yield return Visits();
            Player.m_localPlayer.TeleportTo(home, Quaternion.identity, true);
            yield return Arrived();
            yield return Altar();
            Safe("numbers", Numbers);
            yield return FoodAndRest();
            yield return SecondSlotStage();
            yield return LetGoStage();
            yield return PowersStage();
            yield return Pages();
            yield return Death();
        }

        static void Midday()
        {
            Traverse.Create(EnvMan.instance).Field("m_debugTimeOfDay").SetValue(true);
            Traverse.Create(EnvMan.instance).Field("m_debugTime").SetValue(0.5f);
        }

        // What the mod does each frame, in microseconds (with every trial open, the most it ever does).
        static void Cost()
        {
            Player player = Player.m_localPlayer;
            StoneData.Reset(player);
            foreach (Stone stone in Stone.All) StoneData.AddFound(player, stone.Id);
            StoneData.SetActive(player, Stone.Find("Heimdall"));
            StoneEffects.Apply(player);
            Trials.Reset();
            const int times = 2000;
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < times; i++)
            {
                Heimdall.Tick();
                DailyPower.Tick();
                EffectKeeper.Tick();
                Trials.Tick();
                MapPins.Tick();
                AltarPanel.Tick();
                ExistingWorlds.Tick();
            }
            double each = watch.Elapsed.TotalMilliseconds * 1000.0 / times;
            Check("per-frame work under 50 microseconds", each < 50, each.ToString("F1") + " us");
            Fresh();
        }

        static void Fresh()
        {
            Player player = Player.m_localPlayer;
            StoneData.Reset(player);
            Trials.Reset();
            StoneEffects.Apply(player);
        }

        static void Only(string id)
        {
            Player player = Player.m_localPlayer;
            StoneData.SetActive(player, Stone.Find(id));
            StoneData.SetActive2(player, null);
            StoneEffects.Apply(player);
        }

        static IEnumerator Arrived()
        {
            float until = Time.realtimeSinceStartup + 90f;
            yield return Wait(2f);
            while (Player.m_localPlayer == null || Player.m_localPlayer.IsTeleporting())
            {
                if (Time.realtimeSinceStartup > until) { Check("teleport", false, "never arrived"); yield break; }
                yield return Wait(0.5f);
            }
            yield return Wait(3f);
        }

        // ---- the trials, by what really happens in the game ----

        static Character Spawn(string prefab, float ahead)
        {
            Player player = Player.m_localPlayer;
            Vector3 at = player.transform.position + player.transform.forward * ahead;
            at = Effects.OnGround(at) + Vector3.up * 0.3f;
            GameObject go = Object.Instantiate(ZNetScene.instance.GetPrefab(prefab), at, Quaternion.identity);
            return go.GetComponent<Character>();
        }

        static HitData Blow(float slash, Skills.SkillType skill, Character by, Vector3 at)
        {
            HitData hit = new HitData();
            hit.m_damage.m_slash = slash;
            hit.m_skill = skill;
            hit.m_point = at;
            hit.m_dir = Vector3.forward;
            if (by != null) hit.SetAttacker(by);
            return hit;
        }

        static float ProgressOf(string id)
        {
            return Traverse.Create(typeof(Trials)).Method("Progress", new[] { typeof(Player), typeof(Stone) }).GetValue<float>(Player.m_localPlayer, Stone.Find(id));
        }

        static ItemDrop.ItemData Item(string name)
        {
            GameObject prefab = ObjectDB.instance.GetItemPrefab(name);
            ItemDrop.ItemData item = prefab.GetComponent<ItemDrop>().m_itemData.Clone();
            item.m_dropPrefab = prefab;
            return item;
        }

        static IEnumerator TrialsStage()
        {
            Note("TRIALS");
            Player player = Player.m_localPlayer;
            Fresh();
            foreach (Stone stone in Stone.All) StoneData.AddFound(player, stone.Id);
            Trials.Changed();
            yield return Wait(1.5f);

            Character near = Spawn("Greyling", 5f);
            yield return Wait(1.5f);
            Safe("melee kill", () => near.Damage(Blow(5000f, Skills.SkillType.Swords, player, near.transform.position)));
            yield return Wait(1.5f);
            Check("a melee kill counts for Vidarr", ProgressOf("Vidarr") == 1f, ProgressOf("Vidarr").ToString());
            Check("... for Baldr", ProgressOf("Baldr") == 1f, ProgressOf("Baldr").ToString());
            Check("... for Freyja", ProgressOf("Freyja") == 1f, ProgressOf("Freyja").ToString());

            Character far = Spawn("Greyling", 40f);
            yield return Wait(1.5f);
            Safe("ranged kill", () => far.Damage(Blow(5000f, Skills.SkillType.Bows, player, far.transform.position)));
            yield return Wait(1.5f);
            Check("a kill from 40 m wakes Ullr", StoneData.IsAwake(player, "Ullr"));

            Character burnt = Spawn("Greyling", 6f);
            yield return Wait(1.5f);
            float before = ProgressOf("Odin");
            Safe("magic kill", () => burnt.Damage(Blow(5000f, Skills.SkillType.ElementalMagic, player, burnt.transform.position)));
            yield return Wait(1.5f);
            Check("a magic kill counts for Odin", ProgressOf("Odin") == before + 1f, ProgressOf("Odin").ToString());

            Character asleep = Spawn("Troll", 8f);
            yield return Wait(1f);
            BaseAI ai = asleep.GetComponent<BaseAI>();
            Note("  the troll: alerted " + (ai != null && ai.IsAlerted()) + ", last sneak attack " + Traverse.Create(asleep).Field("m_backstabTime").GetValue<float>() + ", now " + Time.time + ", health " + asleep.GetHealth());
            Safe("sneak attack", () =>
            {
                HitData stab = Blow(5f, Skills.SkillType.Knives, player, asleep.transform.position);
                stab.m_backstabBonus = PovSupport.NoSneakBonus ? 1f : 3f; // (as the weapons are there)
                asleep.Damage(stab);
            });
            yield return Wait(1f);
            Note("  after: last sneak attack " + (asleep != null ? Traverse.Create(asleep).Field("m_backstabTime").GetValue<float>() : -1f) + ", health " + (asleep != null ? asleep.GetHealth() : -1f));
            Check("a sneak attack wakes Loki", StoneData.IsAwake(player, "Loki"));
            if (asleep != null) ZNetScene.instance.Destroy(asleep.gameObject);
            if (PovSupport.NoSneakBonus)
            {
                float[] lost = new float[2];
                for (int k = 0; k < 2; k++)
                {
                    Only(k == 0 ? "" : "Loki");
                    Character calm = Spawn("Troll", 8f);
                    yield return Wait(1f);
                    float whole = calm.GetHealth();
                    Safe("Loki's blow", () => calm.Damage(Blow(20f, Skills.SkillType.Knives, player, calm.transform.position)));
                    yield return Wait(1f);
                    lost[k] = whole - calm.GetHealth();
                    ZNetScene.instance.Destroy(calm.gameObject);
                }
                Only("");
                Gives("Loki, a blow unseen", lost[0], lost[1], lost[0] * 1.5f);
            }

            GameObject beech = ZNetScene.instance.GetPrefab("Beech1");
            GameObject tree = Object.Instantiate(beech, Effects.OnGround(player.transform.position + player.transform.right * 9f), Quaternion.identity);
            yield return Wait(1f);
            Safe("tree", () =>
            {
                HitData chop = new HitData();
                chop.m_damage.m_chop = 5000f;
                chop.m_toolTier = 10;
                chop.m_point = tree.transform.position + Vector3.up;
                chop.m_dir = Vector3.forward;
                chop.SetAttacker(player);
                tree.GetComponent<TreeBase>().Damage(chop);
            });
            yield return Wait(2f);
            Check("a felled tree counts for Freyr", ProgressOf("Freyr") == 1f, ProgressOf("Freyr").ToString());

            Safe("berries", () =>
            {
                for (int i = 0; i < 5; i++)
                {
                    player.ClearFood();
                    player.EatFood(Item("Raspberry"));
                }
            });
            Check("five berries wake Idun", StoneData.IsAwake(player, "Idun"), ProgressOf("Idun").ToString());

            Safe("foods", () =>
            {
                player.ClearFood();
                foreach (string food in new[] { "Raspberry", "CookedMeat", "Honey" }) player.EatFood(Item(food));
            });
            yield return Wait(2f);
            Check("three foods wake Frigg", StoneData.IsAwake(player, "Frigg"), player.GetFoods().Count + " foods");

            int poison = "Poison".GetStableHashCode();
            Safe("poison", () => player.GetSEMan().AddStatusEffect(poison, true, 0, 0f, 0));
            yield return Wait(0.5f);
            Safe("poison ends", () => player.GetSEMan().RemoveStatusEffect(poison, true));
            yield return Wait(0.5f);
            Check("poison outlived wakes Eir", StoneData.IsAwake(player, "Eir"));

            player.ClearFood();
            Fresh();
        }

        // ---- every stone, as a player meets it ----

        static IEnumerator Visits()
        {
            Note("STONES");
            Camera cam = Utils.GetMainCamera();
            foreach (Stone stone in Stone.All)
            {
                Player player = Player.m_localPlayer;
                List<ZoneSystem.LocationInstance> places = Commands.Instances(stone);
                if (places.Count == 0) { Check(stone.Id + "'s stone", false, "none in the world"); continue; }
                Vector3 at = places[0].m_position;
                player.TeleportTo(at + new Vector3(6f, 1f, 6f), Quaternion.identity, true);
                yield return Arrived();
                StandingStone here = null;
                float until = Time.realtimeSinceStartup + 30f;
                while (here == null && Time.realtimeSinceStartup < until)
                {
                    foreach (StandingStone s in MapPins.Loaded)
                        if (s != null && s.m_stoneId == stone.Id && Utils.DistanceXZ(s.transform.position, at) < 20f) here = s;
                    yield return Wait(0.5f);
                }
                if (here == null) { Check(stone.Id + "'s stone", false, "not built at " + at.ToString("F0")); continue; }
                Midday();
                yield return Wait(2.5f); // (its things settle on the ground)
                Transform root = here.transform.parent;
                Vector3 ground = Effects.OnGround(here.transform.position);
                Vector3 stand = Effects.OnGround(here.transform.position - root.forward * 4.2f + root.right * 2f) + Vector3.up * 0.2f;
                player.transform.position = stand;
                player.transform.rotation = Quaternion.LookRotation(root.forward);
                if (GameCamera.instance != null) GameCamera.instance.enabled = false;
                yield return View(cam, ground, -root.forward * 6.5f - root.right * 1.5f + Vector3.up * 2.4f);
                yield return Picture("stone_" + stone.Id + "_1_front");
                yield return View(cam, ground, root.forward * 6f + root.right * 2f + Vector3.up * 2.4f);
                yield return Picture("stone_" + stone.Id + "_2_back");
                yield return View(cam, ground, -root.forward * 6.5f - root.right * 1.5f + Vector3.up * 2.4f);

                Safe(stone.Id + " asleep choice", () => here.Interact(player, false, true));
                Check(stone.Id + " can't be chosen asleep", !StoneData.IsActive(player, stone.Id) && StoneData.HasFound(player, stone.Id));
                yield return Wait(0.6f);
                Safe(stone.Id + " read", () => here.Interact(player, false, false));
                yield return Wait(1.2f);
                Check(stone.Id + "'s text opens", TextViewer.instance.IsVisible());
                yield return Picture("stone_" + stone.Id + "_3_text");
                TextViewer.instance.Hide();
                yield return Wait(2f);
                StoneData.AddAwake(player, stone.Id);
                Trials.Reset();
                Safe(stone.Id + " chosen", () => here.Interact(player, false, true));
                yield return Wait(0.5f);
                yield return Picture("stone_" + stone.Id + "_4_chosen");
                Check(stone.Id + " chosen and working", StoneEffects.LocalHas(stone.Id));
                yield return Wait(0.6f);
                yield return Picture("stone_" + stone.Id + "_5_chosen");
                Check(stone.Id + " on the map", StoneData.SeenHere(player).Contains(stone.Id + ":"));
                if (GameCamera.instance != null) GameCamera.instance.enabled = true;
            }
        }

        // ---- how a stone's model looks: by day, at night, in rain and snow, near and far, and on each of the game's shaders ----

        static IEnumerator Looks(string[] ids)
        {
            bool swift = ids[0] == "swift" || ids[0] == "props";
            string counts;
            Check("every stone in this world", Placed(out counts), counts);
            Note("  " + AltarsKept());
            foreach (string word in ids)
            {
                bool far = ids[0] == "far" || word.StartsWith("far:");
                string id = word.StartsWith("far:") ? word.Substring(4) : word;
                if (id == "quick" || id == "swift" || id == "far" || id == "props") continue; // (first word: by day only; or few pictures of many stones)
                if (id == "altar") { yield return AltarLook(); continue; }
                if (id.StartsWith("away:")) { yield return Away(id.Substring(5)); continue; }
                if (id.StartsWith("things:")) { yield return Things(id.Substring(7).Split(',')); continue; }
                Stone stone = Stone.Find(id);
                List<ZoneSystem.LocationInstance> places = stone != null ? Commands.Instances(stone) : null;
                if (places == null || places.Count == 0) { Check(id, false, "no such stone here"); continue; }
                Player player = Player.m_localPlayer;
                Vector3 at = places[0].m_position;
                player.TeleportTo(at + new Vector3(7f, 1f, 7f), Quaternion.identity, true);
                yield return Arrived();
                yield return Wait(swift ? 2f : 5f);
                StandingStone here = null;
                foreach (StandingStone s in MapPins.Loaded)
                    if (s != null && s.m_stoneId == id && Utils.DistanceXZ(s.transform.position, at) < 20f) here = s;
                if (here == null) { Check(id + "'s stone", false, "not built"); continue; }
                Transform root = here.transform.parent;
                MeshRenderer body = here.GetComponent<MeshRenderer>();
                Check(id + " has its own model", body != null && here.name.StartsWith("SSoV_Pillar_"));
                if (body == null) continue;
                foreach (RuneCarving rune in root.GetComponentsInChildren<RuneCarving>())
                    Note("  rune at " + root.InverseTransformPoint(rune.transform.position).ToString("F2") + ", pillar bounds " + body.bounds.size.ToString("F2"));
                Safe(id + " props", () => MeasureProps(id, root, here.transform));
                Safe(id + " what stops a player", () => Stops(id, root));
                // whether a player is stopped by it: a ball of a player's size thrown at each side
                foreach (Vector3 way in new[] { root.forward, -root.forward, root.right, -root.right })
                {
                    RaycastHit hit;
                    bool stopped = Physics.SphereCast(here.transform.position + Vector3.up * 1f - way * 4f, 0.35f, way, out hit, 4f, LayerMask.GetMask("static_solid"));
                    Check(id + " stops a player", stopped && hit.collider.transform.IsChildOf(root), stopped ? hit.distance.ToString("F2") + " m, " + hit.collider.name : "went through");
                }
                Camera cam = Utils.GetMainCamera();
                Vector3 ground = Effects.OnGround(here.transform.position);
                player.transform.position = Effects.OnGround(here.transform.position + root.right * 9f) + Vector3.up * 0.2f;
                GameCamera.instance.enabled = false;
                if (Hud.instance != null) Hud.instance.gameObject.SetActive(false);
                Vector3 f = -root.forward, r = root.right;
                if (far) { yield return FarLook(id, root, cam, ground); continue; }
                Weather("Clear", 0.5f);
                yield return Wait(swift ? 5f : 15f);
                if (ids[0] == "props")
                {
                    yield return CloseUps(id, root, here.transform, cam);
                    Weather("", 0.5f);
                    GameCamera.instance.enabled = true;
                    continue;
                }
                if (swift)
                {
                    yield return Shoot(cam, ground, f * 6.5f + Vector3.up * 1.8f, 1.7f, id + "_01_front");
                    yield return Shoot(cam, ground, f * 5f + r * 4f + Vector3.up * 1.9f, 1.7f, id + "_02_turned");
                    yield return Shoot(cam, ground, -f * 6.3f + r * 1.2f + Vector3.up * 1.9f, 1.6f, id + "_03_back");
                    yield return Shoot(cam, ground, f * 4.0f + Vector3.up * 2.3f, 0.35f, id + "_04_things_front");
                    yield return Shoot(cam, ground, -f * 4.0f + Vector3.up * 2.3f, 0.35f, id + "_05_things_back");
                    yield return Shoot(cam, ground, f * 2.6f + Vector3.up * 1.8f, 1.8f, id + "_06_close");
                    Weather("Clear", 0.99f);
                    yield return Wait(4f);
                    yield return Shoot(cam, ground, f * 6f + Vector3.up * 1.8f, 1.7f, id + "_07_night");
                    Weather("", 0.5f);
                    GameCamera.instance.enabled = true;
                    continue;
                }
                yield return Shoot(cam, ground, f * 6.5f + Vector3.up * 1.8f, 1.7f, id + "_01_day_front");
                yield return Shoot(cam, ground, f * 5f + r * 4f + Vector3.up * 1.9f, 1.7f, id + "_02_day_turned");
                yield return Shoot(cam, ground, r * 6.5f + Vector3.up * 1.9f, 1.7f, id + "_03_day_side");
                yield return Shoot(cam, ground, -f * 6.5f + Vector3.up * 1.8f, 1.7f, id + "_04_day_back");
                yield return Shoot(cam, ground, f * 2.4f + Vector3.up * 1.7f, 1.5f, id + "_05_day_close");
                yield return Shoot(cam, ground, f * 2.2f + r * 0.3f + Vector3.up * 2.2f, 3f, id + "_06_day_rune");
                yield return Shoot(cam, ground, -f * 3.2f + r * 1.2f + Vector3.up * 1.6f, 0.2f, id + "_06_things_back");
                yield return Shoot(cam, ground, f * 3.6f + r * 1.2f + Vector3.up * 1.7f, 0.2f, id + "_06_things_front");
                yield return Shoot(cam, ground, f * 25f + Vector3.up * 5f, 1.7f, id + "_07_day_25m");
                yield return Shoot(cam, ground, f * 60f + Vector3.up * 12f, 1.7f, id + "_08_day_60m");
                if (ids[0] == "quick")
                {
                    Weather("", 0.5f);
                    GameCamera.instance.enabled = true;
                    continue;
                }
                Weather("Clear", 0.99f);
                yield return Wait(6f);
                yield return Shoot(cam, ground, f * 6.5f + Vector3.up * 1.8f, 1.7f, id + "_10_night");
                Weather("Rain", 0.5f);
                yield return Wait(12f);
                yield return Shoot(cam, ground, f * 6f + r * 2f + Vector3.up * 1.8f, 1.7f, id + "_11_rain");
                Weather("Snow", 0.5f);
                yield return Wait(12f);
                yield return Shoot(cam, ground, f * 6f + r * 2f + Vector3.up * 1.8f, 1.7f, id + "_12_snow");
                Weather("", 0.5f);
                GameCamera.instance.enabled = true;
            }
        }

        // A stone from where its part of the world isn't loaded, then walking up to it: what a mod that draws the far
        // land makes of it, and what comes into sight on the way.
        static IEnumerator Away(string id)
        {
            Player player = Player.m_localPlayer;
            List<ZoneSystem.LocationInstance> places = Commands.Instances(Stone.Find(id));
            if (places.Count == 0) { Check(id, false, "no such stone here"); yield break; }
            Vector3 at = places[0].m_position;
            Vector3 way = Vector3.forward;
            float open = float.MaxValue;
            for (int i = 0; i < 24; i++) // the side with the least land in the way
            {
                Vector3 w = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
                float most = 0f;
                for (float d = 20f; d <= 400f; d += 10f) most = Mathf.Max(most, WorldGenerator.instance.GetHeight(at.x + w.x * d, at.z + w.z * d) - at.y);
                if (most < open) { open = most; way = w; }
            }
            Camera cam = Utils.GetMainCamera();
            Weather("Clear", 0.5f);
            player.TeleportTo(at + way * 6f + Vector3.up, Quaternion.identity, true); // (been there once)
            yield return Arrived();
            yield return Wait(6f);
            foreach (float d in new[] { 400f, 250f, 160f, 120f, 90f, 60f, 30f })
            {
                Vector3 stand = at + way * d;
                stand.y = Mathf.Max(WorldGenerator.instance.GetHeight(stand.x, stand.z), 30f) + 1f;
                player.TeleportTo(stand, Quaternion.identity, true);
                yield return Arrived();
                yield return Wait(d > 200f ? 10f : 5f);
                GameCamera.instance.enabled = false;
                Hud.instance.gameObject.SetActive(false);
                bool loaded = false;
                foreach (StandingStone s in MapPins.Loaded) if (s != null && s.m_stoneId == id && Utils.DistanceXZ(s.transform.position, at) < 20f) loaded = true;
                Vector3 from = new Vector3(stand.x, Mathf.Max(stand.y, at.y) + 6f + d * 0.16f, stand.z);
                cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at + Vector3.up * 1.5f - from));
                float fov = cam.fieldOfView;
                cam.fieldOfView = Mathf.Clamp(900f / d, 6f, fov);
                yield return Wait(1f);
                Note("  " + id + " from " + d + " m: " + (loaded ? "loaded" : "not loaded"));
                yield return Picture(id + "_away_" + d.ToString("000"));
                cam.fieldOfView = fov;
                GameCamera.instance.enabled = true;
            }
            Hud.instance.gameObject.SetActive(true);
            Weather("", 0.5f);
        }

        // Pictures for the mod's page, with no one and no window in them: each stone from its places in the world, from
        // both sides and at a few hours, to pick the best from; and the altar in a furnished room.
        static IEnumerator PagePictures(string[] ids)
        {
            Player player = Player.m_localPlayer;
            Camera cam = Utils.GetMainCamera();
            Vector3 home = player.transform.position;
            bool dusk = false;
            foreach (string id in ids)
            {
                if (id == "dusk") { dusk = true; continue; } // (the stones after it in the half-dark)
                if (id == "windows") { yield return Windows(); continue; }
                if (id == "altar") { player.TeleportTo(home, Quaternion.identity, true); yield return Arrived(); yield return Room(cam); continue; }
                List<ZoneSystem.LocationInstance> places = Commands.Instances(Stone.Find(id));
                for (int n = 0; n < places.Count && (!dusk || n < 2); n++)
                {
                    Vector3 at = places[n].m_position;
                    player.TeleportTo(at + new Vector3(7f, 1f, 7f), Quaternion.identity, true);
                    yield return Arrived();
                    yield return Wait(2f);
                    StandingStone here = null;
                    foreach (StandingStone s in MapPins.Loaded) if (s != null && s.m_stoneId == id && Utils.DistanceXZ(s.transform.position, at) < 20f) here = s;
                    if (here == null) continue;
                    Transform root = here.transform.parent;
                    Vector3 ground = Effects.OnGround(here.transform.position), f = -root.forward, r = root.right;
                    GameCamera.instance.enabled = false;
                    Hud.instance.gameObject.SetActive(false);
                    MessageHud.instance.gameObject.SetActive(false);
                    float[] hours = dusk ? new[] { 0.735f, 0.77f, 0.235f } : id == "Heimdall" ? new[] { 0.99f, 0.8f } : id == "Loki" ? new[] { 0.5f, 0.35f } : new[] { 0.36f, 0.66f };
                    foreach (float hour in hours)
                    {
                        Weather("Clear", hour);
                        yield return Wait(5f);
                        foreach (int side in new[] { -1, 1 })
                        {
                            Vector3 offset = f * 5.4f + r * (id == "Heimdall" ? 0.9f : 2.7f) * side + Vector3.up * 1.7f;
                            player.transform.position = Effects.OnGround(ground + new Vector3(offset.x, 0f, offset.z) * 2.6f) + Vector3.up * 0.2f;
                            Vector3 from = ground + offset;
                            from.y = Mathf.Max(from.y, Effects.OnGround(from).y + 1.2f);
                            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(ground + Vector3.up * 1.55f - from));
                            yield return Wait(0.8f);
                            string name = id + "_" + n + "_" + Mathf.RoundToInt(hour * 100f) + (side < 0 ? "L" : "R");
                            yield return Picture(name);
                            if (id != "Thor") continue;
                            StoneData.SetActive(player, null);
                            StoneData.AddFound(player, id);
                            StoneData.AddAwake(player, id);
                            StoneFlare.At(here.transform);
                            Effects.Moment("Thor", ground + f * 1.2f);
                            for (int k = 0; k < 3; k++) { yield return Wait(k == 0 ? 0.12f : 0.16f); yield return Picture(name + "_bolt" + k); }
                            yield return Wait(4f);
                        }
                    }
                    MessageHud.instance.gameObject.SetActive(true);
                    Hud.instance.gameObject.SetActive(true);
                    GameCamera.instance.enabled = true;
                }
            }
            Weather("", 0.5f);
        }

        // The altar's window and the compendium page, in English and at twice the screen's size.
        static IEnumerator Windows()
        {
            Player player = Player.m_localPlayer;
            yield return Room(Utils.GetMainCamera());
            Localization.instance.SetupLanguage("English");
            yield return Wait(1f);
            MessageHud.instance.gameObject.SetActive(false);
            foreach (Stone stone in Stone.All) StoneData.AddFound(player, stone.Id);
            foreach (string id in new[] { "Tyr", "Bragi", "Frigg", "Freyr", "Ullr", "Hel", "Eir", "Mimir", "Skadi", "Heimdall", "Thor" }) StoneData.AddAwake(player, id);
            foreach (string id in new[] { "Tyr", "Frigg", "Freyr", "Ullr", "Hel", "Mimir" }) StoneData.AddBound(player, id);
            StoneData.OpenSlot2(player);
            StoneData.SetActive(player, Stone.Find("Tyr"));
            StoneData.SetActive2(player, Stone.Find("Hel"));
            StoneEffects.Apply(player);
            Trials.Reset();
            AltarPanel.Open(player, player.transform.position);
            yield return Wait(1.5f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "win_altar.png"), 2);
            yield return Wait(2f);
            AltarPanel.Close();
            InventoryGui.instance.Show(null);
            yield return Wait(1.5f);
            Safe("compendium", () => InventoryGui.instance.OnOpenTexts());
            yield return Wait(1.5f);
            TextsDialog dialog = InventoryGui.instance.m_textsDialog;
            foreach (TextsDialog.TextInfo t in Traverse.Create(dialog).Field("m_texts").GetValue<List<TextsDialog.TextInfo>>())
                if (t.m_topic == Texts.Get("ssov_page_title")) { TextsDialog.TextInfo page = t; Safe("page", () => Traverse.Create(dialog).Method("OnSelectText", new[] { typeof(TextsDialog.TextInfo) }).GetValue(page)); break; }
            yield return Wait(2f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "win_page.png"), 2);
            yield return Wait(2f);
            InventoryGui.instance.Hide();
            MessageHud.instance.gameObject.SetActive(true);
        }

        static GameObject Put(string prefab, Vector3 at, Quaternion turn)
        {
            GameObject from = ZNetScene.instance.GetPrefab(prefab);
            if (from == null) { Note("  no " + prefab); return null; }
            return Object.Instantiate(from, at, turn);
        }

        static IEnumerator Room(Camera cam)
        {
            Player player = Player.m_localPlayer;
            // up over the trees' feet: only the room is seen
            Vector3 mid = player.transform.position + player.transform.right * 24f;
            Vector3 f = Vector3.forward, r = Vector3.right;
            float top = float.MinValue;
            for (int x = -5; x <= 5; x++) for (int z = -5; z <= 5; z++) top = Mathf.Max(top, Effects.OnGround(mid + r * x + f * z).y);
            Vector3 o = new Vector3(mid.x, top + 1.3f, mid.z); // (over the grass)
            Quaternion q = Quaternion.identity;
            foreach (Collider c in Physics.OverlapSphere(o + Vector3.up * 2f, 9f, LayerMask.GetMask("static_solid", "Default_small", "Default")))
            {
                ZNetView view = c.GetComponentInParent<ZNetView>();
                if (view != null && view.IsValid() && (view.GetComponent<TreeBase>() != null || view.GetComponent<Destructible>() != null || view.GetComponent<Pickable>() != null)) { view.ClaimOwnership(); ZNetScene.instance.Destroy(view.gameObject); }
            }
            for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++) Put("wood_floor", o + r * 2f * x + f * 2f * z, q);
            for (int x = -2; x <= 2; x++) for (int y = 0; y < 2; y++) Put("woodwall", o + r * 2f * x + f * 5f + Vector3.up * (1f + 2f * y), q);
            for (int z = -2; z <= 2; z++) for (int y = 0; y < 2; y++) foreach (int s in new[] { -1, 1 }) Put("woodwall", o + r * 5f * s + f * 2f * z + Vector3.up * (1f + 2f * y), Quaternion.Euler(0f, 90f, 0f));
            foreach (int s in new[] { -1, 1 }) for (int y = 0; y < 2; y++) Put("wood_pole2", o + r * 4.9f * s + f * 4.9f + Vector3.up * (1f + 2f * y), q);
            for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++) Put("wood_floor", o + r * 2f * x + f * 2f * z + Vector3.up * 4.1f, q); // the ceiling: no sky, no rain
            foreach (int s in new[] { -1, 1 })
            {
                // (two in the picture beside the altar, two behind the one who looks: its front is lit)
                foreach (Vector3 place in new[] { r * 2.2f * s + f * 2.7f, r * 1.7f * s - f * 0.6f })
                {
                    GameObject torch = Put("piece_groundtorch", o + place, q);
                    if (torch != null) torch.GetComponent<ZNetView>().GetZDO().Set(ZDOVars.s_fuel, 10f);
                }
                Put("piece_banner0" + (s < 0 ? "1" : "2"), o + r * 1.9f * s + f * 4.85f + Vector3.up * 3.6f, Quaternion.Euler(0f, 180f, 0f));
            }
            Put("piece_chest_wood", o - r * 3.7f + f * 4.2f, Quaternion.Euler(0f, 180f, 0f));
            Put("piece_chair02", o + r * 3.6f + f * 3.4f, Quaternion.Euler(0f, 215f, 0f));
            GameObject altar = Put(RuneAltar.PrefabName, o + f * 3.2f + Vector3.up * 0.02f, Quaternion.Euler(0f, 180f, 0f));
            foreach (string id in new[] { "Tyr", "Hel", "Njord", "Ullr" }) { StoneData.AddFound(player, id); StoneData.AddAwake(player, id); StoneData.AddBound(player, id); }
            StoneData.OpenSlot2(player);
            string[][] pairs = { new[] { "Tyr", "Hel" }, new[] { "Njord", "Ullr" } };
            GameCamera.instance.enabled = false;
            Hud.instance.gameObject.SetActive(false);
            MessageHud.instance.gameObject.SetActive(false);
            Weather("Clear", 0.8f);
            for (int k = 0; k < pairs.Length; k++)
            {
                StoneData.SetActive(player, Stone.Find(pairs[k][0]));
                StoneData.SetActive2(player, Stone.Find(pairs[k][1]));
                StoneEffects.Apply(player);
                player.transform.position = o - f * 4.6f + Vector3.up * 0.2f;
                yield return Wait(11f); // (the bowls look every ten seconds)
                Vector3 a = altar.transform.position;
                Vector3[] eyes = { new Vector3(-1.5f, 1.95f, -2.3f), new Vector3(1.6f, 1.9f, -2.2f), new Vector3(0f, 2.05f, -2.4f), new Vector3(-0.95f, 1.85f, -1.75f), new Vector3(1.0f, 1.8f, -1.8f) };
                for (int i = 0; i < eyes.Length; i++)
                {
                    cam.transform.SetPositionAndRotation(a + eyes[i], Quaternion.LookRotation(a + Vector3.up * 0.72f - (a + eyes[i])));
                    yield return Wait(0.8f);
                    yield return Picture("room_" + k + "_" + i);
                }
            }
            MessageHud.instance.gameObject.SetActive(true);
            Hud.instance.gameObject.SetActive(true);
            GameCamera.instance.enabled = true;
        }

        // The altar in a house: on a wooden floor up on poles, on one on the ground, and on a stone floor. Beside them one
        // that counts as stone, as before 1.2.0: that one must break, or the test shows nothing.
        static IEnumerator House()
        {
            Player player = Player.m_localPlayer;
            Midday();
            Weather("Clear", 0.5f);
            Vector3 mid = player.transform.position + player.transform.forward * 9f, right = player.transform.right, forward = player.transform.forward;
            float top = float.MinValue;
            for (int x = -10; x <= 10; x += 2) for (int z = -3; z <= 3; z += 2) top = Mathf.Max(top, Effects.OnGround(mid + right * x + forward * z).y);
            Quaternion turn = Quaternion.LookRotation(forward);
            string[] names = { "wooden floor on poles", "wooden floor low", "stone floor", "as stone, on wood on poles" };
            GameObject[] altars = new GameObject[4];
            for (int i = 0; i < 4; i++)
            {
                Vector3 at = mid + right * (i * 6f - 9f);
                bool stone = i == 2;
                float floor = i == 1 ? top + 0.2f : i == 2 ? top + 0.2f : top + 2.6f;
                foreach (int x in new[] { -1, 1 })
                    foreach (int z in new[] { -1, 1 })
                    {
                        Vector3 corner = at + right * x + forward * z;
                        for (float y = floor - 1f; y > Effects.OnGround(corner).y - 1.5f; y -= stone ? 1f : 2f)
                            Object.Instantiate(ZNetScene.instance.GetPrefab(stone ? "stone_wall_1x1" : "wood_pole2"), new Vector3(corner.x, stone ? y + 0.5f : y, corner.z), turn);
                    }
                foreach (int x in new[] { -1, 1 })
                    foreach (int z in new[] { -1, 1 })
                    {
                        if (stone && (x < 0 || z < 0)) continue;
                        Vector3 p = stone ? at : at + right * x + forward * z;
                        Object.Instantiate(ZNetScene.instance.GetPrefab(stone ? "stone_floor_2x2" : "wood_floor"), new Vector3(p.x, floor, p.z), turn);
                    }
                yield return Wait(0.3f);
                RaycastHit hit;
                float y0 = Physics.Raycast(new Vector3(at.x, floor + 3f, at.z), Vector3.down, out hit, 6f, LayerMask.GetMask("piece", "static_solid", "Default", "terrain")) ? hit.point.y : floor;
                altars[i] = Object.Instantiate(ZNetScene.instance.GetPrefab(RuneAltar.PrefabName), new Vector3(at.x, y0, at.z), turn);
                if (i == 3) altars[i].GetComponent<WearNTear>().m_materialType = WearNTear.MaterialType.Stone;
                Note("  " + names[i] + ": altar " + (y0 - top).ToString("F2") + " m over the ground");
            }
            Camera cam = Utils.GetMainCamera();
            GameCamera.instance.enabled = false;
            Hud.instance.gameObject.SetActive(false);
            float until = Time.realtimeSinceStartup + 150f, first = Time.realtimeSinceStartup;
            while (altars[3] != null && Time.realtimeSinceStartup < until) yield return Wait(1f);
            Note("  the one counted as stone broke after " + (Time.realtimeSinceStartup - first).ToString("F0") + " s");
            Check("one that counts as stone breaks on wood", altars[3] == null);
            yield return Wait(45f);
            for (int i = 0; i < 3; i++)
            {
                WearNTear wear = altars[i] != null ? altars[i].GetComponent<WearNTear>() : null;
                Check("the altar stands on the " + names[i], wear != null && wear.GetHealthPercentage() > 0.99f, wear == null ? "gone" : "support " + Traverse.Create(wear).Field("m_support").GetValue<float>().ToString("F0") + ", health " + wear.GetHealthPercentage().ToString("F2"));
                if (wear == null) continue;
                Vector3 g = altars[i].transform.position;
                foreach (bool below in new[] { false, true })
                {
                    if (below && i != 0) continue;
                    Vector3 from = g - forward * (below ? 4f : 3.2f) + right * 0.8f + Vector3.up * (below ? -2f : 1.9f);
                    cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(g + Vector3.up * (below ? 0f : 0.6f) - from));
                    yield return Wait(0.6f);
                    yield return Picture("house_" + i + (below ? "_below" : ""));
                }
            }
            // the floor taken away: it falls, as furniture does
            foreach (WearNTear w in Object.FindObjectsByType<WearNTear>(FindObjectsSortMode.None))
                if (w != null && altars[0] != null && w.gameObject != altars[0] && w.name.StartsWith("wood_") && Utils.DistanceXZ(w.transform.position, altars[0].transform.position) < 2.5f) w.Remove();
            yield return Wait(60f);
            Check("it falls when its floor is gone", altars[0] == null);
            Weather("", 0.5f);
        }

        // Pictures with the game in English, whatever language it's played in (nothing of the choice is saved): Thor's
        // answer, the altar's window and the compendium.
        static IEnumerator English()
        {
            Note("english " + Localization.instance.SetupLanguage("English"));
            yield return Wait(2f);
            Player player = Player.m_localPlayer;
            Midday();
            Vector3 home = player.transform.position;
            Stone thor = Stone.Find("Thor");
            Vector3 at = Commands.Instances(thor)[0].m_position;
            player.TeleportTo(at + new Vector3(6f, 1f, 6f), Quaternion.identity, true);
            yield return Arrived();
            Weather("Clear", 0.68f);
            yield return Wait(8f);
            StandingStone here = null;
            foreach (StandingStone s in MapPins.Loaded) if (s != null && s.m_stoneId == "Thor" && Utils.DistanceXZ(s.transform.position, at) < 20f) here = s;
            if (here != null)
            {
                Transform root = here.transform.parent;
                Vector3 ground = Effects.OnGround(here.transform.position), f = -root.forward, side = root.right;
                player.transform.position = Effects.OnGround(ground + f * 2.6f - side * 2.2f) + Vector3.up * 0.1f;
                Camera cam = Utils.GetMainCamera();
                GameCamera.instance.enabled = false;
                Hud.instance.gameObject.SetActive(false);
                StoneData.AddFound(player, "Thor");
                StoneData.AddAwake(player, "Thor");
                Vector3 from = ground + f * 6.5f + side * 2.5f + Vector3.up * 2f;
                cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(ground + Vector3.up * 1.8f - from));
                yield return Wait(1f);
                MessageHud.instance.gameObject.SetActive(false);
                here.Interact(player, false, true);
                yield return Wait(0.25f);
                yield return Picture("en_thor_1");
                yield return Wait(0.3f);
                yield return Picture("en_thor_2");
                MessageHud.instance.gameObject.SetActive(true);
                Hud.instance.gameObject.SetActive(true);
                GameCamera.instance.enabled = true;
            }
            player.TeleportTo(home, Quaternion.identity, true);
            yield return Arrived();
            Midday();
            yield return Altar();
            yield return Pages();
            Weather("", 0.5f);
        }

        // The game's things one by one, to choose props by: whether it's there, how big, and a picture of it as it lies.
        static IEnumerator Things(string[] names)
        {
            Player player = Player.m_localPlayer;
            Weather("Clear", 0.5f);
            yield return Wait(8f);
            Camera cam = Utils.GetMainCamera();
            GameCamera.instance.enabled = false;
            Hud.instance.gameObject.SetActive(false);
            // up in the air, on a plain floor
            Vector3 at = player.transform.position + Vector3.up * 60f;
            player.transform.position += Vector3.right * 12f;
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = at + Vector3.down * 0.05f;
            floor.transform.localScale = new Vector3(14f, 0.1f, 8f);
            const int row = 6;
            for (int k = 0; k < names.Length; k += row)
            {
                List<GameObject> made = new List<GameObject>();
                string line = "";
                for (int i = k; i < Mathf.Min(k + row, names.Length); i++)
                {
                    GameObject go = Still.Copy(new[] { names[i] }, floor.transform.parent);
                    if (go == null) { Note("  " + names[i] + ": NOT THERE"); line += " -"; continue; }
                    Bounds b = Still.Bounds(go, go.transform);
                    int can = 0, parts = 0;
                    foreach (MeshFilter f in go.GetComponentsInChildren<MeshFilter>()) { parts++; if (f.sharedMesh.isReadable) can++; }
                    Transform attach = null;
                    foreach (Transform c in PrefabOf(names[i]).GetComponentsInChildren<Transform>(true)) if (c.name == "attach") attach = c;
                    Note("  " + names[i] + ": size " + b.size.ToString("F2") + ", from " + b.min.ToString("F2") + ", parts " + parts + ", readable " + can + ", lights " + PrefabOf(names[i]).GetComponentsInChildren<Light>(true).Length + ", grip " + (attach != null ? PrefabOf(names[i]).transform.InverseTransformPoint(attach.position).ToString("F2") : "-"));
                    float s = 1.3f / Mathf.Max(0.05f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
                    go.transform.localScale = Vector3.one * s;
                    go.transform.position = at + new Vector3((i - k - (row - 1) / 2f) * 1.7f, 0f, 0f) - new Vector3(b.center.x, b.min.y, b.center.z) * s;
                    made.Add(go);
                    line += " " + names[i];
                }
                cam.transform.SetPositionAndRotation(at + new Vector3(0f, 4.2f, -6.2f), Quaternion.LookRotation(new Vector3(0f, -4f, 6.2f)));
                yield return Wait(0.4f);
                yield return Picture("things_" + (k / row).ToString("00"));
                Note("things_" + (k / row).ToString("00") + ":" + line);
                foreach (GameObject go in made) Object.Destroy(go);
                yield return null;
            }
            Object.Destroy(floor);
            GameCamera.instance.enabled = true;
        }

        static GameObject PrefabOf(string name) { return Jotunn.Managers.PrefabManager.Instance.GetPrefab(name); }

        // How a stone's props really lie, by their own points: under or over the ground, or inside the pillar.
        static void MeasureProps(string id, Transform root, Transform pillar)
        {
            MeshCollider hull = pillar.GetComponent<MeshCollider>();
            Bounds stone = hull != null ? hull.sharedMesh.bounds : new Bounds();
            foreach (Transform child in root)
            {
                if (child.name.StartsWith("SSoV_") || child.name.StartsWith("Rock_") || child.name.StartsWith("rock4")) continue;
                float low = float.MaxValue, top = float.MinValue;
                int inside = 0, all = 0, buried = 0;
                bool real = true;
                foreach (MeshFilter filter in child.GetComponentsInChildren<MeshFilter>())
                {
                    Renderer r = filter.GetComponent<Renderer>();
                    if (filter.sharedMesh == null || r == null || !r.enabled) continue;
                    if (!filter.sharedMesh.isReadable) real = false;
                    Vector3[] points = Still.Points(filter.sharedMesh);
                    int step = Mathf.Max(1, points.Length / 300);
                    for (int i = 0; i < points.Length; i += step)
                    {
                        Vector3 p = filter.transform.TransformPoint(points[i]);
                        float over = p.y - Effects.OnGround(p).y;
                        low = Mathf.Min(low, over);
                        top = Mathf.Max(top, over);
                        all++;
                        if (over < -0.01f) buried++;
                        Vector3 q = pillar.InverseTransformPoint(p);
                        if (hull != null && q.y < stone.max.y && Mathf.Abs(q.x) < stone.extents.x * 0.96f && Mathf.Abs(q.z) < Mathf.Lerp(stone.extents.z, 0.23f, Mathf.Clamp01(q.y / stone.max.y)) * 0.98f) inside++;
                    }
                }
                if (all == 0) continue;
                Vector3 at = root.InverseTransformPoint(child.position);
                SettleOnGround settle = child.GetComponent<SettleOnGround>();
                float lift = settle != null ? Mathf.Max(0f, -settle.m_sink) : 0f; // (laid on another thing, or on snow)
                bool good = low < lift + 0.03f && inside == 0 && buried < all * 0.6f;
                Check(id + "'s " + child.name, good, "lowest " + low.ToString("F2") + ", top " + top.ToString("F2") + ", buried " + (100 * buried / all) + "%, in the stone " + inside + "/" + all + ", at " + at.ToString("F1") + (real ? "" : " (by its box)"));
            }
        }

        static Bounds Seen(Transform thing)
        {
            Bounds b = new Bounds(thing.position, Vector3.zero);
            bool any = false;
            foreach (Renderer r in thing.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        // Whether a player walks through each thing: a body like theirs moved at it from eight sides, against every
        // layer the game lets a player collide with. What's low enough to step over needn't stop anyone.
        static void Stops(string id, Transform root)
        {
            int body = Player.m_localPlayer.gameObject.layer, mask = 0;
            for (int i = 0; i < 32; i++) if (!Physics.GetIgnoreLayerCollision(body, i)) mask |= 1 << i;
            CapsuleCollider shape = Player.m_localPlayer.GetComponent<CapsuleCollider>();
            float radius = shape != null ? shape.radius : 0.4f;
            foreach (Transform child in root)
            {
                if (child.name.StartsWith("SSoV_")) continue;
                Bounds b = Seen(child);
                if (b.size == Vector3.zero) { Check(id + "'s " + child.name, false, "nothing drawn; " + child.GetComponentsInChildren<Renderer>(true).Length + " renderers"); continue; }
                float ground = Effects.OnGround(b.center).y, top = b.max.y - ground;
                string has = "";
                foreach (Collider c in child.GetComponentsInChildren<Collider>(true))
                    has += " " + c.GetType().Name.Replace("Collider", "") + "/" + LayerMask.LayerToName(c.gameObject.layer) + (c.isTrigger ? "/trigger" : "") + (c.enabled && c.gameObject.activeInHierarchy ? "" : "/off") + (((1 << c.gameObject.layer) & mask) == 0 ? "/passes" : "") + " " + c.bounds.size.ToString("F1");
                int stopped = 0;
                const int sides = 8;
                for (int i = 0; i < sides; i++)
                {
                    Vector3 way = Quaternion.Euler(0f, i * 360f / sides, 0f) * Vector3.forward;
                    Vector3 low = new Vector3(b.center.x, ground + radius * 0.6f + 0.12f, b.center.z) - way * 3f;
                    bool hit = false;
                    foreach (RaycastHit h in Physics.CapsuleCastAll(low, low + Vector3.up * Mathf.Max(0.1f, 1.85f - 1.2f * radius - 0.12f), radius * 0.6f, way, 3f, mask, QueryTriggerInteraction.Ignore))
                        if (h.collider.transform.IsChildOf(child)) hit = true;
                    if (hit) stopped++;
                }
                bool plant = child.name.StartsWith("Pickable_") && child.name != "Pickable_ForestCryptRemains01" || child.name.EndsWith("Bush"); // (walked through in the game too)
                Check(id + "'s " + child.name + (plant ? " is a plant" : top > 0.5f ? " stops a player" : " is low"), plant || top <= 0.5f || stopped == sides, "height " + top.ToString("F2") + ", from " + stopped + " of " + sides + " sides, size " + b.size.ToString("F1") + ", at " + root.InverseTransformPoint(b.center).ToString("F1") + ";" + (has.Length > 0 ? has : " no collider"));
            }
        }

        // Each thing by itself, as a player bending down to it would see it: from outside, and from its side low down.
        static IEnumerator CloseUps(string id, Transform root, Transform pillar, Camera cam)
        {
            int n = 0;
            string last = "";
            foreach (Transform child in root)
            {
                if (child.name.StartsWith("SSoV_") || child.name.StartsWith("Rock_") || child.name.StartsWith("rock4") || child.name == last && child.name.StartsWith("Pickable")) continue;
                last = child.name;
                Bounds b = Seen(child);
                if (b.size == Vector3.zero) continue;
                Vector3 local = root.InverseTransformPoint(b.center);
                Vector3 outward = root.TransformDirection(new Vector3(local.x * 0.4f, 0f, Mathf.Abs(local.z) > 0.3f ? local.z : local.x)).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, outward);
                float d = Mathf.Max(1.3f, b.size.magnitude * 1.15f);
                foreach (bool low in new[] { false, true })
                {
                    Vector3 from = b.center + (low ? side * d * 0.9f + outward * d * 0.35f + Vector3.up * 0.18f * d : outward * d * 0.8f + Vector3.up * d * 0.75f);
                    from.y = Mathf.Max(from.y, Effects.OnGround(from).y + 0.25f);
                    cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(b.center - from));
                    yield return Wait(0.35f);
                    yield return Picture(id + "_" + n.ToString("00") + (low ? "b_" : "a_") + child.name.Split('|')[0]);
                }
                n++;
            }
        }

        // What's switched off far away, against the same view with everything drawn: a player mustn't see a difference.
        static IEnumerator FarLook(string id, Transform root, Camera cam, Vector3 ground)
        {
            FarAway things = root.GetComponentInChildren<FarAway>();
            Check(id + "'s things are watched", things != null, things != null ? things.Count() : "");
            if (things == null) yield break;
            StoneGlow[] glows = root.GetComponentsInChildren<StoneGlow>();
            for (int night = 0; night < 2; night++)
            {
                Weather("Clear", night == 0 ? 0.5f : 0.99f);
                yield return Wait(8f);
                foreach (float d in new[] { 8f, 45f, 60f, 75f, 105f })
                {
                    Vector3 from = ground - root.forward * d + Vector3.up * (1.8f + d * 0.12f);
                    float floor = Effects.OnGround(from).y + 1.5f;
                    if (from.y < floor) from.y = floor;
                    cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(ground + Vector3.up * 1.2f - from));
                    float fov = cam.fieldOfView;
                    things.enabled = true;
                    yield return Wait(6f); // (the light's fade)
                    int lit = 0;
                    foreach (StoneGlow glow in glows) if (glow.GetComponent<Light>().enabled) lit++;
                    Note("  " + id + (night == 0 ? " by day" : " at night") + ", " + d + " m: " + things.Count() + ", " + lit + " lights on");
                    string name = id + (night == 0 ? "_day_" : "_night_") + d.ToString("000");
                    cam.fieldOfView = d > 10f ? fov * 0.35f : fov; // (nearer than any player sees it)
                    yield return Wait(0.5f);
                    yield return Picture(name + "_a_now");
                    things.enabled = false;
                    things.Look(0f);
                    foreach (StoneGlow glow in glows) { glow.enabled = false; Light l = glow.GetComponent<Light>(); l.enabled = true; l.intensity = night == 0 ? 1.15f : 1.6f; }
                    yield return Wait(0.5f);
                    yield return Picture(name + "_b_all");
                    foreach (StoneGlow glow in glows) glow.enabled = true;
                    things.enabled = true;
                    cam.fieldOfView = fov;
                }
            }
            Weather("", 0.5f);
            GameCamera.instance.enabled = true;
        }

        // The altar as a player builds it: put down through the game's own placing, then looked at and used.
        static IEnumerator AltarLook()
        {
            Player player = Player.m_localPlayer;
            Weather("Clear", 0.5f);
            yield return Wait(12f);
            // (an altar left by an earlier run stood in the same place)
            foreach (RuneAltarPiece old in Object.FindObjectsByType<RuneAltarPiece>(FindObjectsSortMode.None)) ZNetScene.instance.Destroy(old.gameObject);
            yield return Wait(1f);
            Vector3 ground = Effects.OnGround(player.transform.position + player.transform.forward * 4f);
            GameObject altar = Object.Instantiate(ZNetScene.instance.GetPrefab(RuneAltar.PrefabName), ground, Quaternion.LookRotation(player.transform.position - ground));
            yield return Wait(1.5f);
            Transform root = altar.transform;
            MeshRenderer body = altar.GetComponentInChildren<MeshRenderer>();
            Check("the altar has its own model", body != null && body.name == "SSoV_AltarModel");
            Note("  shader " + (body != null && body.sharedMaterial != null ? body.sharedMaterial.shader.name : "none") + ", bounds " + (body != null ? body.bounds.size.ToString("F2") : "?") + ", layer " + LayerMask.LayerToName(body.gameObject.layer));
            Check("it stands on its point", Mathf.Abs(altar.transform.position.y - ground.y) < 0.02f);
            RaycastHit hit;
            Check("it can be looked at", Physics.Raycast(ground + Vector3.up * 0.6f - (ground - player.transform.position).normalized * 3f, (ground - player.transform.position).normalized, out hit, 4f, LayerMask.GetMask("piece")) && hit.collider.transform.IsChildOf(root));
            Check("the game sees it as built", altar.GetComponent<Piece>() != null && altar.GetComponent<WearNTear>() != null);
            Camera cam = Utils.GetMainCamera();
            GameCamera.instance.enabled = false;
            Hud.instance.gameObject.SetActive(false);
            Vector3 f = root.forward, r = root.right;
            player.transform.position = Effects.OnGround(ground - f * 1.4f - r * 1.2f) + Vector3.up * 0.1f;
            for (int side = 0; side < 2; side++)
            {
                string s = side == 0 ? "front" : "back";
                yield return Shoot(cam, ground, f * 2.8f + Vector3.up * 1.7f, 0.6f, "altar_01_day_" + s);
                yield return Shoot(cam, ground, f * 2.2f + r * 1.7f + Vector3.up * 1.8f, 0.6f, "altar_02_day_turned_" + s);
                f = -f;
            }
            yield return Shoot(cam, ground, f * 1.4f + Vector3.up * 1.1f, 0.6f, "altar_03_close");
            yield return Shoot(cam, ground, f * 1.0f + Vector3.up * 2.1f, 1.0f, "altar_04_bowl");
            // its bowls, two gods at a time (as the front sees them: the first slot's on the left)
            AltarBowls bowls = altar.GetComponent<AltarBowls>();
            bowls.enabled = false;
            for (int i = 0; i < Stone.All.Length; i += 2)
            {
                Stone a = Stone.All[i], b = Stone.All[i + 1];
                Safe("bowls", () => bowls.Show(a, b));
                int parts = 0;
                foreach (Renderer x in altar.GetComponentsInChildren<Renderer>()) parts++;
                Check("bowls of " + a.Id + " and " + b.Id, parts > 2, parts + " parts");
                yield return Shoot(cam, ground, root.forward * 0.95f + Vector3.up * 1.95f, 1.05f, "bowls_" + (i / 2).ToString("00") + "_" + a.Id + "_" + b.Id);
            }
            bowls.Show(null, null);
            Safe("bowls' rule", () =>
            {
                Fresh();
                Stone one, two;
                AltarBowls.Of(player, out one, out two);
                Check("nothing bound: both bowls empty", one == null && two == null);
                StoneData.AddBound(player, "Tyr");
                AltarBowls.Of(player, out one, out two);
                Check("one bound, none chosen: it's in the first", one != null && one.Id == "Tyr" && two == null);
                StoneData.AddBound(player, "Thor");
                StoneData.SetActive(player, Stone.Find("Tyr"));
                StoneData.OpenSlot2(player);
                StoneData.SetActive2(player, Stone.Find("Thor"));
                AltarBowls.Of(player, out one, out two);
                Check("two chosen: one in each", one != null && one.Id == "Tyr" && two != null && two.Id == "Thor");
                StoneData.SetActive(player, Stone.Find("Odin"));
                AltarBowls.Of(player, out one, out two);
                Check("one chosen at its stone, not bound: the bound one's things stay", one != null && one.Id == "Tyr" && two != null && two.Id == "Thor");
            });
            bowls.enabled = true;
            yield return Wait(1.2f);
            yield return Shoot(cam, ground, root.forward * 2f + root.right * 1.1f + Vector3.up * 1.9f, 0.8f, "altar_04_filled");
            Weather("Clear", 0.99f);
            yield return Wait(6f);
            yield return Shoot(cam, ground, f * 2.2f + r * 1.2f + Vector3.up * 1.8f, 0.6f, "altar_05_night");
            Weather("Rain", 0.5f);
            yield return Wait(12f);
            yield return Shoot(cam, ground, f * 2.2f + r * 1.7f + Vector3.up * 1.8f, 0.6f, "altar_06_rain");
            foreach (Stone stone in Stone.All) StoneData.AddFound(player, stone.Id);
            Hud.instance.gameObject.SetActive(true);
            player.transform.position = Effects.OnGround(ground + f * 1.6f) + Vector3.up * 0.1f;
            yield return Wait(0.5f);
            Safe("altar used", () => altar.GetComponentInChildren<RuneAltarPiece>().Interact(player, false, false));
            yield return Wait(0.8f);
            Check("its window opens", AltarPanel.IsOpen);
            AltarPanel.Close();
            // its icon and its ghost in the hammer
            GameCamera.instance.enabled = true;
            Weather("", 0.5f);
            ZNetScene.instance.Destroy(altar);
            yield return Wait(3f);
        }

        static void Weather(string name, float time)
        {
            EnvMan.instance.m_debugEnv = name;
            Traverse.Create(EnvMan.instance).Field("m_debugTimeOfDay").SetValue(true);
            Traverse.Create(EnvMan.instance).Field("m_debugTime").SetValue(time);
        }

        static IEnumerator Shoot(Camera cam, Vector3 ground, Vector3 offset, float lookAt, string name)
        {
            Vector3 from = ground + offset;
            float floor = Effects.OnGround(from).y + 0.5f;
            if (from.y < floor) from.y = floor;
            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(ground + Vector3.up * lookAt - from));
            yield return Wait(0.6f);
            yield return Picture(name);
        }

        static IEnumerator View(Camera cam, Vector3 ground, Vector3 offset)
        {
            Vector3 from = ground + offset;
            Vector3 floor = Effects.OnGround(from);
            if (from.y < floor.y + 1f) from.y = floor.y + 1f;
            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(ground + Vector3.up * 1.6f - from));
            yield return Wait(0.4f);
        }

        // ---- the altar, with its real buttons ----

        static GameObject Panel { get { return Traverse.Create(typeof(AltarPanel)).Field("panel").GetValue<GameObject>(); } }

        static IEnumerator Altar()
        {
            Note("ALTAR");
            Player player = Player.m_localPlayer;
            foreach (Stone stone in Stone.All)
            {
                StoneData.AddFound(player, stone.Id);
                StoneData.AddAwake(player, stone.Id);
            }
            Trials.Reset();
            Inventory bag = player.GetInventory();
            bag.RemoveAll();
            foreach (Stone stone in Stone.All)
                foreach (Offering offering in stone.Offerings)
                {
                    GameObject prefab = ObjectDB.instance.GetItemPrefab(offering.Item);
                    if (prefab == null || !bag.AddItem(prefab, offering.Amount)) Check("offering " + offering.Item, false, "not an item, or no room");
                }
            GameObject altar = Object.Instantiate(ZNetScene.instance.GetPrefab(RuneAltar.PrefabName), Effects.OnGround(player.transform.position + player.transform.forward * 2.5f), Quaternion.identity);
            yield return Wait(1f);
            yield return Picture("altar_0_piece");
            Safe("altar", () => altar.GetComponent<RuneAltarPiece>().Interact(player, false, false));
            yield return Wait(0.8f);
            Check("the altar's window opens", AltarPanel.IsOpen);
            if (!AltarPanel.IsOpen) yield break;
            yield return Picture("altar_1_unbound");
            string bind = Texts.Get("ssov_altar_bind");
            Safe("binding", () =>
            {
                foreach (Button button in Panel.GetComponentsInChildren<Button>())
                {
                    Text label = button.GetComponentInChildren<Text>();
                    if (label != null && label.text == bind) button.onClick.Invoke();
                }
            });
            yield return Wait(0.5f);
            Check("every stone bound", StoneData.Bound(player).Count == Stone.All.Length, StoneData.Bound(player).Count.ToString());
            Check("the offerings taken", bag.NrOfItems() == 0, bag.NrOfItems() + " left");
            yield return Picture("altar_2_bound");
            Check("the second slot waits for the boss", !StoneData.Slot2Open(player));
            ZoneSystem.instance.SetGlobalKey("defeated_bonemass");
            yield return Wait(4f);
            Check("the second slot opens after the boss", StoneData.Slot2Open(player));
            AltarPanel.Close();
            yield return Wait(0.3f);
            Safe("altar again", () => altar.GetComponent<RuneAltarPiece>().Interact(player, false, false));
            yield return Wait(0.8f);
            yield return Picture("altar_3_two_slots");
            string said;
            SecondSlot.Put(player, Stone.Find("Tyr"), 1, out said);
            SecondSlot.Put(player, Stone.Find("Hel"), 2, out said);
            Traverse.Create(typeof(AltarPanel)).Method("Refresh", new object[] { player }).GetValue();
            yield return Wait(1.3f);
            yield return Picture("altar_4_let_go");
            for (int left = 2; left > 0; left--)
            {
                List<Button> letGo = new List<Button>();
                foreach (Button button in Panel.GetComponentsInChildren<Button>())
                {
                    Text label = button.GetComponentInChildren<Text>();
                    if (label != null && label.text == Texts.Get("ssov_altar_let_go")) letGo.Add(button);
                }
                Check("the altar offers to let go of the chosen stones", letGo.Count == left, letGo.Count.ToString());
                if (letGo.Count == 0) break;
                letGo[0].onClick.Invoke();
                letGo[0].onClick.Invoke(); // (a double click mustn't choose it again)
                yield return Wait(1.3f);
                if (left == 2) Check("Hel moves up to the first slot", StoneData.Active(player) != null && StoneData.Active(player).Id == "Hel" && StoneData.Active2(player) == null);
            }
            Stone bowl1, bowl2;
            AltarBowls.Of(player, out bowl1, out bowl2);
            Check("the bowls are empty then", bowl1 == null && bowl2 == null);
            Check("let go of at the altar", StoneData.Active(player) == null && StoneData.Active2(player) == null && !StoneEffects.LocalHas("Tyr") && !StoneEffects.LocalHas("Hel"));
            // a stone chosen but not bound: Bind and Let go side by side
            string bound;
            if (!player.m_customData.TryGetValue("SSoV_Bound", out bound)) bound = "";
            player.m_customData["SSoV_Bound"] = "Hel";
            SecondSlot.Put(player, Stone.Find("Frigg"), 1, out said);
            Traverse.Create(typeof(AltarPanel)).Method("Refresh", new object[] { player }).GetValue();
            yield return Wait(1.3f);
            yield return Picture("altar_5_unbound_chosen");
            foreach (Button button in Panel.GetComponentsInChildren<Button>())
            {
                Text label = button.GetComponentInChildren<Text>();
                if (label != null && label.text == Texts.Get("ssov_altar_let_go")) button.onClick.Invoke();
            }
            Check("an unbound stone let go of at the altar", StoneData.Active(player) == null && !StoneData.HasBound(player, "Frigg"));
            player.m_customData["SSoV_Bound"] = bound;
            AltarPanel.Close();
            Check("the window closes", !AltarPanel.IsOpen);
            ZNetScene.instance.Destroy(altar);
        }

        // ---- what each stone gives, without it and with it ----

        // OK: as the text says. "differs": it works, but by another amount (another mod counting too). FAIL: nothing, or the wrong way.
        static void Gives(string what, float without, float with, float expected)
        {
            string detail = without.ToString("0.###") + " -> " + with.ToString("0.###") + " (expected " + expected.ToString("0.###") + ")";
            if (Mathf.Abs(with - expected) <= Mathf.Max(0.02f * Mathf.Abs(expected), 0.001f)) { good++; Note("  ok    " + what + ": " + detail); }
            else if (Mathf.Abs(with - without) > 0.001f && Mathf.Sign(with - without) == Mathf.Sign(expected - without)) { other++; Note("  differs " + what + ": " + detail); }
            else { bad++; Note("  FAIL  " + what + ": " + detail); }
        }

        delegate float Measure();

        static void Compare(string id, string what, Measure measure, System.Func<float, float> expected)
        {
            Safe(id + " " + what, () =>
            {
                Only("");
                float without = measure();
                Only(id);
                Gives(id + ", " + what, without, measure(), expected(without));
            });
        }

        static float RaiseOf(Skills.SkillType type)
        {
            Player player = Player.m_localPlayer;
            Skills skills = player.GetSkills();
            object skill = Traverse.Create(skills).Method("GetSkill", new[] { typeof(Skills.SkillType) }).GetValue(type);
            Traverse t = Traverse.Create(skill);
            t.Field("m_level").SetValue(30f);
            t.Field("m_accumulator").SetValue(0f);
            player.RaiseSkill(type, 1f);
            return t.Field("m_accumulator").GetValue<float>() + (t.Field("m_level").GetValue<float>() - 30f) * 1000f;
        }

        // With Path of Valheiman the skills' growth is its tree's experience.
        static System.Reflection.PropertyInfo treeXp;
        static float TreeXp()
        {
            if (treeXp == null) treeXp = AccessTools.Property(AccessTools.TypeByName("Valheiman.Api.Progression"), "Xp");
            return (float)treeXp.GetValue(null, null);
        }

        static float TreeGain(Skills.SkillType type)
        {
            float before = TreeXp();
            Player.m_localPlayer.RaiseSkill(type, 1f);
            return TreeXp() - before;
        }

        static float CraftGain(Skills.SkillType type)
        {
            System.Reflection.PropertyInfo total = AccessTools.Property(AccessTools.TypeByName("Valheiman.Api.Crafting"), "TotalXp");
            double before = (double)total.GetValue(null, null);
            for (int i = 0; i < 20; i++) Player.m_localPlayer.RaiseSkill(type, 1f);
            return (float)((double)total.GetValue(null, null) - before);
        }

        static float Attack(Skills.SkillType type)
        {
            HitData hit = Blow(100f, type, Player.m_localPlayer, Vector3.zero);
            Player.m_localPlayer.GetSEMan().ModifyAttack(type, ref hit);
            return hit.GetTotalDamage();
        }

        static float Sneak()
        {
            HitData hit = Blow(100f, Skills.SkillType.Knives, Player.m_localPlayer, Vector3.zero);
            hit.m_backstabBonus = 3f;
            Player.m_localPlayer.GetSEMan().ModifyAttack(Skills.SkillType.Knives, ref hit);
            return hit.m_backstabBonus;
        }

        static float Food(int which)
        {
            object[] args = { 0f, 0f, 0f };
            AccessTools.Method(typeof(Player), "GetTotalFoodValue").Invoke(Player.m_localPlayer, args);
            return (float)args[which];
        }

        static float Run()
        {
            Player player = Player.m_localPlayer;
            Traverse running = Traverse.Create(player).Field("m_running");
            bool before = running.GetValue<bool>();
            running.SetValue(true);
            float speed = 100f;
            player.GetSEMan().ApplyStatusEffectSpeedMods(ref speed, Vector3.forward);
            running.SetValue(before);
            return speed;
        }

        static void Numbers()
        {
            Note("NUMBERS");
            Player player = Player.m_localPlayer;
            SEMan seman = player.GetSEMan();
            Measure health = () => { float v = 1f; seman.ModifyHealthRegen(ref v); return v; };
            Measure stamina = () => { float v = 1f; seman.ModifyStaminaRegen(ref v); return v; };
            Measure swim = () => { float v = 100f; seman.ModifySwimStaminaUsage(100f, ref v, true); return v; };
            Compare("Tyr", "swords' skill gain", () => RaiseOf(Skills.SkillType.Swords), v => v * 1.25f);
            Compare("Tyr", "blocking's skill gain", () => RaiseOf(Skills.SkillType.Blocking), v => v * 1.25f);
            Compare("Freyr", "woodcutting's skill gain", () => RaiseOf(Skills.SkillType.WoodCutting), v => v * 1.25f);
            Compare("Freyr", "farming's skill gain", () => RaiseOf(Skills.SkillType.Farming), v => v * 1.25f);
            Compare("Ullr", "bows' skill gain", () => RaiseOf(Skills.SkillType.Bows), v => v * 1.25f);
            Compare("Odin", "elemental magic's skill gain", () => RaiseOf(Skills.SkillType.ElementalMagic), v => v * 1.25f);
            if (PovSupport.NoSneakBonus)
            {
                Compare("Tyr", "tree experience from swords", () => TreeGain(Skills.SkillType.Swords), v => v * 1.25f);
                Compare("Ullr", "tree experience from bows", () => TreeGain(Skills.SkillType.Bows), v => v * 1.25f);
                Compare("Odin", "tree experience from elemental magic", () => TreeGain(Skills.SkillType.ElementalMagic), v => v * 1.25f);
                Compare("Freyr", "profession experience from woodcutting", () => CraftGain(Skills.SkillType.WoodCutting), v => v * 1.25f);
                Compare("Freyr", "profession experience from farming", () => CraftGain(Skills.SkillType.Farming), v => v * 1.25f);
            }
            Compare("Thor", "carry weight", player.GetMaxCarryWeight, v => v + 100f);
            Compare("Eir", "health regen", health, v => v + 0.5f);
            Compare("Idun", "stamina regen", stamina, v => v + 0.25f);
            Compare("Njord", "swimming's stamina", swim, v => v - 50f);
            Compare("Vidarr", "melee damage", () => Attack(Skills.SkillType.Swords), v => v * 1.2f);
            Compare("Loki", "sneak attack", Sneak, v => v * 1.5f);
            Compare("Loki", "max health", () => Food(0), v => v * 0.8f);
            Compare("Frigg", "running speed", Run, v => v * 0.9f);
            player.SetHealth(player.GetMaxHealth() * 0.2f);
            Compare("Hel", "damage near death", () => Attack(Skills.SkillType.Swords), v => v * 1.4f);
            player.SetHealth(player.GetMaxHealth());
            Safe("Hel at full health", () => { Only(""); float w = Attack(Skills.SkillType.Swords); Only("Hel"); Check("Hel gives nothing at full health", Mathf.Approximately(Attack(Skills.SkillType.Swords), w)); });
            Safe("Vidarr's bow", () => { Only(""); float w = Attack(Skills.SkillType.Bows); Only("Vidarr"); Check("Vidarr leaves bows alone", Mathf.Approximately(Attack(Skills.SkillType.Bows), w)); });
            Safe("resistances", () =>
            {
                Only("");
                Note("  without: fire " + player.GetDamageModifiers(null).m_fire + ", frost " + player.GetDamageModifiers(null).m_frost);
                Only("Sigyn");
                Check("Sigyn: resistant to fire", player.GetDamageModifiers(null).m_fire == HitData.DamageModifier.Resistant, player.GetDamageModifiers(null).m_fire.ToString());
                Only("Skadi");
                Check("Skadi: resistant to frost", player.GetDamageModifiers(null).m_frost == HitData.DamageModifier.Resistant, player.GetDamageModifiers(null).m_frost.ToString());
            });
            Only("");
        }

        static IEnumerator FoodAndRest()
        {
            Note("FOOD, REST, HEIMDALL");
            Player player = Player.m_localPlayer;
            Measure eaten = () =>
            {
                player.ClearFood();
                player.EatFood(Item("CookedMeat"));
                float before = player.GetFoods()[0].m_time;
                System.Reflection.MethodInfo update = AccessTools.Method(typeof(Player), "UpdateFood");
                for (int i = 0; i < 20; i++) update.Invoke(player, new object[] { 1f, false });
                return before - player.GetFoods()[0].m_time;
            };
            Compare("Frigg", "food used in 20 s", eaten, v => v / 1.5f);
            int rested = "Rested".GetStableHashCode();
            Measure rest = () =>
            {
                player.GetSEMan().RemoveStatusEffect(rested, true);
                StatusEffect effect = player.GetSEMan().AddStatusEffect(rested, true, 0, 0f, 0);
                float left = effect != null ? effect.GetRemaningTime() : 0f;
                player.GetSEMan().RemoveStatusEffect(rested, true);
                return left;
            };
            Compare("Bragi", "Rested's length", rest, v => v * 1.5f);
            player.ClearFood();

            Only("Heimdall");
            player.SetGhostMode(false);
            Character hunter = Spawn("Greydwarf", 15f);
            yield return Wait(1f);
            Safe("greydwarf angry", () => hunter.Damage(Blow(1f, Skills.SkillType.Swords, player, hunter.transform.position)));
            yield return Wait(5f);
            Check("Heimdall shows a hunter on the map", Traverse.Create(typeof(Heimdall)).Field("pins").GetValue<IDictionary>().Count > 0);
            yield return Picture("heimdall_minimap");
            if (hunter != null) ZNetScene.instance.Destroy(hunter.gameObject);
            player.SetGhostMode(true);
            yield return Wait(1f);
            Check("... and not once it's gone", Traverse.Create(typeof(Heimdall)).Field("pins").GetValue<IDictionary>().Count == 0);
            Only("");
        }

        // ---- the second slot ----

        static IEnumerator SecondSlotStage()
        {
            Note("SECOND SLOT");
            Player player = Player.m_localPlayer;
            Weather("Clear", 0.5f); // (rain makes one wet, and the wet are resistant to fire)
            yield return Wait(3f);
            player.GetSEMan().RemoveStatusEffect("Wet".GetStableHashCode(), true);
            Safe("second slot", () =>
            {
                Only("");
                float carry = player.GetMaxCarryWeight(), raise = RaiseOf(Skills.SkillType.Swords);
                string text;
                SecondSlot.Put(player, Stone.Find("Tyr"), 1, out text);
                SecondSlot.Put(player, Stone.Find("Thor"), 2, out text);
                Check("Tyr and Thor together", StoneEffects.LocalHas("Tyr") && StoneEffects.LocalHas("Thor"));
                Gives("Thor in the second slot, half", carry, player.GetMaxCarryWeight(), carry + 50f);
                Gives("Tyr in the first, in full", raise, RaiseOf(Skills.SkillType.Swords), raise * 1.25f);
                Check("two of a kind refused", !SecondSlot.Put(player, Stone.Find("Idun"), 1, out text), text);
                SecondSlot.Put(player, Stone.Find("Thor"), 1, out text);
                Check("the slots change places", StoneData.Active(player).Id == "Thor" && StoneData.Active2(player).Id == "Tyr");
                Gives("Thor in the first, in full", carry, player.GetMaxCarryWeight(), carry + 100f);
                SecondSlot.Put(player, Stone.Find("Sigyn"), 1, out text);
                StoneData.SetActive(player, Stone.Find("Tyr"));
                StoneData.SetActive2(player, Stone.Find("Sigyn"));
                StoneEffects.Apply(player);
                Check("Sigyn in the second slot: slightly resistant", player.GetDamageModifiers(null).m_fire == HitData.DamageModifier.SlightlyResistant, player.GetDamageModifiers(null).m_fire.ToString());
            });
            yield return Wait(1f);
            yield return Picture("hud_two_stones");
        }

        // ---- letting go of a stone, and where the runes point (1.2.1) ----

        static IEnumerator LetGoStage()
        {
            Note("LET GO, HINTS");
            Player player = Player.m_localPlayer;
            Only("");
            StoneData.AddFound(player, "Frigg");
            StoneData.AddAwake(player, "Frigg");
            // a stone of its own, off (so the map doesn't take it for a real one)
            GameObject go = new GameObject("SSoV_TestStone");
            go.SetActive(false);
            go.transform.position = player.transform.position;
            StandingStone stone = go.AddComponent<StandingStone>();
            stone.m_stoneId = "Frigg";
            StandingStone.HoverChanged();
            string hover = stone.GetHoverText();
            Check("a bargain's cost is told before choosing", hover.Contains(Stone.Find("Frigg").CostText()) && Stone.Find("Frigg").CostText().Length > 5, hover.Replace("\n", " / "));
            foreach (Stone s in Stone.All)
            {
                string cost = s.CostText();
                if (s.Kind == StoneKind.Cost) Note("  " + s.Id + ": " + cost.Replace("\n", " / "));
                if ((s.Kind == StoneKind.Cost) != (cost.Length > 0)) Check(s.Id + "'s cost", false, cost);
            }
            Safe("choosing", () => stone.Interact(player, false, true));
            Check("Frigg chosen", StoneData.IsActive(player, "Frigg") && StoneEffects.LocalHas("Frigg"));
            Safe("the same press twice", () => stone.Interact(player, false, true));
            Check("a second press right away doesn't let go", StoneData.IsActive(player, "Frigg"));
            StandingStone.HoverChanged();
            hover = stone.GetHoverText();
            Check("the stone offers to let go", hover.Contains(Texts.Get("ssov_let_go")), hover.Replace("\n", " / "));
            yield return Wait(1.8f);
            Safe("letting go", () => stone.Interact(player, false, true));
            Check("Frigg let go of", StoneData.Active(player) == null && !StoneEffects.LocalHas("Frigg") && StoneData.HasFound(player, "Frigg") && Trials.IsAwake(player, Stone.Find("Frigg")));
            yield return Wait(4f);
            Check("and it stays so", StoneData.Active(player) == null && !StoneEffects.LocalHas("Frigg"));
            // the second slot's stone stays when the first is let go of
            string text;
            StoneData.OpenSlot2(player);
            SecondSlot.Put(player, Stone.Find("Tyr"), 1, out text);
            SecondSlot.Put(player, Stone.Find("Frigg"), 2, out text);
            SecondSlot.LetGo(player, Stone.Find("Tyr"), out text);
            Check("the other slot's stone moves up", StoneData.Active(player) == Stone.Find("Frigg") && StoneData.Active2(player) == null && StoneEffects.LocalHas("Frigg") && !StoneEffects.LocalHas("Tyr"), text);
            SecondSlot.LetGo(player, Stone.Find("Frigg"), out text);
            Check("nothing chosen", StoneData.Active(player) == null && StoneData.Active2(player) == null && !StoneEffects.LocalHas("Frigg"));

            // where the runes point, from every stone in the world, with only that god found
            int right = 0, all = 0, other = 0;
            foreach (ZoneSystem.LocationInstance from in Commands.Instances(null))
            {
                Stone read = Stone.ByLocation(from.m_location.m_prefabName), which;
                List<string> found = new List<string> { read.Id };
                Vector3 target;
                float distance;
                all++;
                if (!Hints.Next(read, from.m_position, found, out target, out distance, out which)) continue;
                float same = float.MaxValue, near = float.MaxValue;
                foreach (ZoneSystem.LocationInstance i in Commands.Instances(null))
                {
                    Stone s = Stone.ByLocation(i.m_location.m_prefabName);
                    if (s != read && s.Land == read.Land) same = Mathf.Min(same, Commands.Distance(i, from.m_position));
                    if (s != read && Hints.Step(s) <= Hints.Step(read) + 1) near = Mathf.Min(near, Commands.Distance(i, from.m_position));
                }
                if (which.Land != read.Land) other++;
                if (which != read && Mathf.Abs(distance - (same < 2000f ? same : near)) < 0.5f && (same >= 2000f || which.Land == read.Land)) right++;
                else Note("  " + read.Id + " -> " + which.Id + " " + distance.ToString("F0") + " m, same land " + same.ToString("F0") + " m");
            }
            Check("the runes point as they should", right == all, right + " of " + all + ", " + other + " to another land");
            StoneData.SetHint(player, "");
            string knew = player.m_customData["SSoV_Found"];
            player.m_customData["SSoV_Found"] = "Frigg"; // (with every god found there's nothing to point at)
            Hints.Ask(Stone.Find("Frigg"), player.transform.position, true);
            yield return Wait(1.2f);
            yield return Picture("hint_first");
            player.m_customData["SSoV_Found"] = knew;
            Check("after that in the corner", StoneData.HasPointed(player, "Frigg"));
            Check("the hint is kept for the compendium", Hints.Last(player).Length > 0, StoneData.Hint(player) + " / " + Hints.Last(player));
            Check("ssov_info tells the direction", Traverse.Create(typeof(Commands)).Method("InfoLines", new object[] { player.transform.position }).GetValue<List<string>>()[0].Contains(" m away, "));
            Object.Destroy(go);
        }

        // ---- the powers ----

        static IEnumerator PowersStage()
        {
            Note("POWERS");
            Player player = Player.m_localPlayer;
            SEMan seman = player.GetSEMan();
            Only("Freyja");
            float plain = Attack(Skills.SkillType.Swords);
            Safe("Freyja", () => Powers.CallDaily(player));
            yield return Wait(0.6f);
            yield return Picture("power_Freyja");
            Check("Freyja's blessing on", seman.HaveStatusEffect(Powers.BlessingHash));
            Gives("Freyja, damage", plain, Attack(Skills.SkillType.Swords), plain * 1.15f);
            player.SetHealth(player.GetMaxHealth() * 0.3f);
            float hurt = player.GetHealth();
            Character prey = Spawn("Greyling", 5f);
            yield return Wait(1f);
            hurt = player.GetHealth();
            Safe("Freyja's kill", () => prey.Damage(Blow(5000f, Skills.SkillType.Swords, player, prey.transform.position)));
            yield return Wait(0.5f);
            Check("Freyja: a kill heals", player.GetHealth() > hurt + player.GetMaxHealth() * 0.08f, hurt.ToString("F1") + " -> " + player.GetHealth().ToString("F1") + " of " + player.GetMaxHealth().ToString("F0"));
            Check("Freyja spent for today", Powers.UsedToday(player, "Freyja"));

            Only("Hermod");
            float walk = Run();
            Safe("Hermod", () => Powers.CallDaily(player));
            yield return Wait(0.6f);
            yield return Picture("power_Hermod");
            Gives("Hermod, running speed", walk, Run(), walk + 10f);
            Safe("Hermod's stamina", () =>
            {
                float drain = 10f;
                seman.ModifyRunStaminaDrain(10f, ref drain, Vector3.forward, true);
                Check("Hermod: running costs nothing", drain == 0f, drain.ToString());
            });

            Only("Mimir");
            Vector3 far = player.transform.position + new Vector3(230f, 0f, 0f);
            Traverse explored = Traverse.Create(Minimap.instance).Method("IsExplored", new[] { typeof(Vector3) });
            bool known = explored.GetValue<bool>(far);
            Safe("Mimir", () => Powers.CallDaily(player));
            yield return Wait(0.6f);
            yield return Picture("power_Mimir");
            Check("Mimir opens the map 230 m away", explored.GetValue<bool>(far), "known before: " + known);

            Only("Baldr");
            player.SetHealth(player.GetMaxHealth());
            player.SetGodMode(false);
            Safe("Baldr", () => player.Damage(Blow(100000f, Skills.SkillType.None, null, player.transform.position)));
            yield return Wait(0.3f);
            yield return Picture("power_Baldr");
            Check("Baldr turns a killing blow aside", !player.IsDead() && player.GetHealth() > 0f, player.GetHealth().ToString("F1") + " of " + player.GetMaxHealth().ToString("F0"));
            Check("his ward is on", seman.HaveStatusEffect(Powers.BaldrWardHash));
            float left = player.GetHealth();
            Safe("Baldr's ward", () => player.Damage(Blow(100000f, Skills.SkillType.None, null, player.transform.position)));
            yield return Wait(0.3f);
            Check("nothing hurts under the ward", !player.IsDead() && player.GetHealth() >= left);
            player.SetGodMode(true);
            yield return Wait(4f);
            player.SetHealth(player.GetMaxHealth());
        }

        // ---- the compendium and the map ----

        static IEnumerator Pages()
        {
            Note("PAGES");
            if (Press("Seç")) yield return Wait(1.5f); // (Path of Valheiman asks a new character something)
            InventoryGui.instance.Show(null);
            yield return Wait(1.5f);
            Safe("the compendium opens", () => InventoryGui.instance.OnOpenTexts());
            yield return Wait(1.5f);
            TextsDialog dialog = InventoryGui.instance.m_textsDialog;
            string title = Texts.Get("ssov_page_title");
            TextsDialog.TextInfo page = null;
            List<TextsDialog.TextInfo> texts = Traverse.Create(dialog).Field("m_texts").GetValue<List<TextsDialog.TextInfo>>();
            foreach (TextsDialog.TextInfo t in texts) if (t.m_topic == title) page = t;
            // (ImmersiveTrader empties the game's list into a window of its own)
            bool elsewhere = false;
            if (texts.Count == 0)
                foreach (TMPro.TMP_Text label in Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None)) if (label.isActiveAndEnabled && label.text == title) elsewhere = true;
            Check("the stones' page is in the compendium", page != null || elsewhere, elsewhere ? "in another mod's window" : texts.Count + " pages");
            if (elsewhere) { Check("it opens there", Press(title)); yield return Wait(1f); yield return Picture("page_elsewhere"); }
            string topics = "";
            foreach (TextsDialog.TextInfo t in texts) topics += " | " + t.m_topic;
            Note("  pages:" + topics);
            int ours = 0;
            foreach (TextsDialog.TextInfo t in texts) if (t.m_topic == title) ours++;
            Check("it's there once", ours == 1 || elsewhere, ours.ToString());
            yield return Picture("page_list");
            // (RuneheimUI draws the game's list in a window of its own)
            BepInEx.PluginInfo rune;
            if (BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("daytreee.runeheimui", out rune))
            {
                bool listed = false;
                foreach (TMPro.TMP_Text label in Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None)) if (label.isActiveAndEnabled && label.text != null && label.text.Contains(title)) listed = true;
                Check("RuneheimUI's compendium lists the stones' page", listed);
                bool pressed = Press(title);
                // (its rows aren't the game's buttons: clicked as the mouse would)
                if (!pressed)
                    foreach (TMPro.TMP_Text label in Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None))
                    {
                        if (!label.isActiveAndEnabled || label.text == null || !label.text.Contains(title)) continue;
                        UnityEngine.EventSystems.PointerEventData click = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
                        click.button = UnityEngine.EventSystems.PointerEventData.InputButton.Left;
                        click.position = RectTransformUtility.WorldToScreenPoint(null, label.transform.position);
                        GameObject on = label.gameObject;
                        UnityEngine.EventSystems.ExecuteEvents.ExecuteHierarchy(on, click, UnityEngine.EventSystems.ExecuteEvents.pointerDownHandler);
                        UnityEngine.EventSystems.ExecuteEvents.ExecuteHierarchy(on, click, UnityEngine.EventSystems.ExecuteEvents.pointerUpHandler);
                        GameObject took = UnityEngine.EventSystems.ExecuteEvents.ExecuteHierarchy(on, click, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
                        Note("  clicked " + label.text + ", taken by " + (took != null ? took.name : "nothing"));
                    }
                yield return Wait(1.5f);
                string shown = "";
                foreach (TMPro.TMP_Text label in Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None))
                    if (label.isActiveAndEnabled && label.text != null && label.text.Contains(Stone.Find("Tyr").EffectText(false))) shown = label.text;
                Check("the page opens and reads there", shown.Length > 0, (pressed ? "by its button" : "by a click") + ", " + shown.Length + " letters");
                yield return Picture("page_runeheim");
            }
            if (page != null)
            {
                Safe("page", () => Traverse.Create(dialog).Method("OnSelectText", new[] { typeof(TextsDialog.TextInfo) }).GetValue(page));
                yield return Wait(1.5f);
                ScrollRect scroll = dialog.m_textArea != null ? dialog.m_textArea.GetComponentInParent<ScrollRect>() : null;
                for (int i = 0; i <= 4; i++)
                {
                    if (scroll != null) scroll.verticalNormalizedPosition = 1f - i / 4f;
                    yield return Wait(0.4f);
                    yield return Picture("page_" + i);
                    if (scroll == null) break;
                }
            }
            InventoryGui.instance.Hide();
            yield return Wait(1f);
            Minimap.instance.SetMapMode(Minimap.MapMode.Large);
            yield return Wait(1.5f);
            Note("  stones on the map: " + Traverse.Create(typeof(MapPins)).Field("pins").GetValue<IDictionary>().Count);
            yield return Picture("map");
            Minimap.instance.SetMapMode(Minimap.MapMode.Small);
            yield return Wait(0.5f);
        }

        // ---- dying with Hel ----

        static IEnumerator Death()
        {
            Note("HEL'S MARK");
            Player player = Player.m_localPlayer;
            Only("Hel");
            player.GetInventory().AddItem(ObjectDB.instance.GetItemPrefab("Wood"), 5);
            Vector3 grave = player.transform.position;
            player.SetGodMode(false);
            player.SetGhostMode(false); // (the game keeps a ghost at 1 health)
            Note("  before: health " + player.GetHealth() + " of " + player.GetMaxHealth() + ", ward " + player.GetSEMan().HaveStatusEffect(Powers.BaldrWardHash) + ", god " + player.InGodMode() + ", dodging " + player.IsDodgeInvincible() + ", moving to another place " + player.IsTeleporting() + ", in a scene "  + player.InCutscene() + ", in a menu " + (InventoryGui.IsVisible() || Minimap.IsOpen()));
            Safe("death", () => player.Damage(Blow(100000f, Skills.SkillType.None, null, player.transform.position)));
            yield return Wait(2f);
            Note("  after: health " + (player != null ? player.GetHealth().ToString() : "gone"));
            Check("dies with Hel's stone", player == null || player.IsDead());
            float until = Time.realtimeSinceStartup + 90f;
            float press = Time.realtimeSinceStartup + 12f; // (BuminDeathRecap waits for its button)
            while ((Player.m_localPlayer == null || Player.m_localPlayer.IsDead()) && Time.realtimeSinceStartup < until)
            {
                if (Time.realtimeSinceStartup > press) { press += 5f; if (!Press("canlan")) if (!Press("doğ")) Press("espawn"); }
                yield return Wait(1f);
            }
            yield return Wait(8f);
            player = Player.m_localPlayer;
            if (player == null) { Check("comes back", false); yield break; }
            Safely(true);
            Check("Hel's mark after death", HelMark.IsMarked(player));
            Check("Hel's stone still works", StoneEffects.LocalHas("Hel"));
            yield return Picture("hel_marked");
            float marked = Food(0);
            player.TeleportTo(grave + Vector3.up, Quaternion.identity, true);
            yield return Arrived();
            TombStone mine = null;
            foreach (TombStone t in Object.FindObjectsOfType<TombStone>())
                if (Vector3.Distance(t.transform.position, player.transform.position) < 40f) mine = t;
            Check("the grave is there", mine != null);
            if (mine == null) yield break;
            Safe("grave", () => mine.Interact(player, false, false));
            yield return Wait(1.5f);
            Check("the mark lifts at the grave", !HelMark.IsMarked(player));
            Gives("the mark took max health", Food(0), marked, Food(0) * 0.75f);
            yield return Picture("hel_lifted");
        }
#endif
    }
}
#endif
