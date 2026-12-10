using System.Collections;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // Takes away an effect that has no timer of its own, the way the game takes away its own.
    class FxCleanup : MonoBehaviour
    {
        void Start() { Invoke("Remove", 8f); }

        void Remove()
        {
            ZNetView view = GetComponent<ZNetView>();
            if (view != null && view.IsValid())
            {
                if (view.IsOwner() && ZNetScene.instance != null) ZNetScene.instance.Destroy(gameObject);
            }
            else Destroy(gameObject);
        }
    }

    // Keeps an effect where something is (a power's effect goes along with the player) without being its child:
    // a networked effect under the player would go with the player's object when it's taken away (death),
    // and the game would still list it.
    class FxFollow : MonoBehaviour
    {
        internal Transform Target;
        internal Vector3 Offset;

        void LateUpdate()
        {
            if (Target == null) { enabled = false; return; }
            transform.position = Target.position + Offset;
        }
    }

    // The game's own effects and sounds, played safely: a set is "name+name" (a visual and a sound, say).
    // They're made as the game makes its own; one with anything in it that could hurt (an area of damage, a
    // projectile, a spawner) is made this game's own only, with those parts taken out before it wakes.
    static class Effects
    {
        const float Lifetime = 8f;

        // What was made (for the self-check, which takes it away again after its photos).
        // With follow, the effect moves with it (a power on the player goes along with them).
        internal static List<GameObject> Play(string set, Vector3 at, Transform follow = null)
        {
            List<GameObject> made = new List<GameObject>();
            if (string.IsNullOrEmpty(set)) return made;
            foreach (string name in set.Split('+'))
            {
                try
                {
                    GameObject go = PlayOne(name.Trim(), at, follow);
                    if (go != null) made.Add(go);
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("Effect " + name + " failed: " + e.Message); }
            }
            return made;
        }

        // Scripts that only make an effect seen or heard.
        static readonly HashSet<string> KeptScripts = new HashSet<string> { "ZSFX", "LightFlicker", "LightLod", "CamShaker" };

        // Anything in it that can hurt, burn, spawn or change the ground.
        static bool Harmful(GameObject prefab)
        {
            return prefab.GetComponentInChildren<Aoe>(true) != null || prefab.GetComponentInChildren<Projectile>(true) != null
                || prefab.GetComponentInChildren<SpawnAbility>(true) != null || prefab.GetComponentInChildren<ImpactEffect>(true) != null
                || prefab.GetComponentInChildren<Fire>(true) != null || prefab.GetComponentInChildren<EffectArea>(true) != null
                || prefab.GetComponentInChildren<TerrainOp>(true) != null;
        }

        static void Follow(GameObject go, Transform target)
        {
            if (target == null) return;
            FxFollow follow = go.AddComponent<FxFollow>();
            follow.Target = target;
            follow.Offset = go.transform.position - target.position;
        }

        internal static GameObject Find(string name)
        {
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(name) : null;
            if (prefab == null && PrefabManager.Instance != null) prefab = PrefabManager.Instance.GetPrefab(name);
            return prefab;
        }

        // "name" plays on the spot; "name@30" 30 m above it, looking down (a lightning flash is up in the sky).
        static GameObject PlayOne(string spec, Vector3 at, Transform follow)
        {
            string name = spec;
            float up = 0f;
            int sep = spec.IndexOf('@');
            if (sep > 0)
            {
                float.TryParse(spec.Substring(sep + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out up);
                name = spec.Substring(0, sep);
            }
            GameObject prefab = Find(name);
            if (prefab == null)
            {
                Plugin.Log.LogWarning("Effect not found: " + name);
                return null;
            }
            at += Vector3.up * up;
            Quaternion rotation = up > 0f ? Quaternion.LookRotation(Vector3.down) : Quaternion.identity;
            bool harmful = Harmful(prefab);
            if (!harmful)
            {
                // As the game makes its own effects (EffectList.Create): seen by the players around too, and
                // gone by itself (or, for one without its own timer, after a few seconds).
                GameObject made = Object.Instantiate(prefab, at, rotation);
                Follow(made, follow);
                // Its own timer only if it's on the effect itself and starts on its own; else ours.
                TimedDestruction timer = made.GetComponent<TimedDestruction>();
                if (timer == null || !timer.m_triggerOnAwake || timer.m_timeout <= 0f) made.AddComponent<FxCleanup>();
                return made;
            }
            // One with harmful parts: made inside an inactive holder, so nothing in it wakes before they are
            // out, and with the network switched off, so it stays this game's own.
            GameObject holder = new GameObject("SSoV_FxHolder");
            holder.SetActive(false);
            bool net = ZNetView.m_forceDisableInit;
            ZNetView.m_forceDisableInit = true;
            try
            {
                GameObject go = Object.Instantiate(prefab, at, rotation, holder.transform);
                // Only what is seen and heard stays (particles, lights and sounds aren't scripts): every
                // script but the few that play them goes, whatever it is. A few passes, as one script can
                // need another until that one is gone.
                for (int pass = 0; pass < 4; pass++)
                    foreach (MonoBehaviour script in go.GetComponentsInChildren<MonoBehaviour>(true))
                        if (script != null && !KeptScripts.Contains(script.GetType().Name)) Object.DestroyImmediate(script);
                go.transform.SetParent(null, true);
                Follow(go, follow);
                go.SetActive(true);
                Object.Destroy(go, Lifetime);
                return go;
            }
            finally
            {
                ZNetView.m_forceDisableInit = net;
                Object.Destroy(holder);
            }
        }

        // ---- what plays when ----

        // One clear set for each moment and each god: the player should see and hear what happened, without
        // a show on the screen. Picked from the candidates below by the self-check's photos and report
        // (ssov_fx shots, 2026-12-09): only sets that really showed in the pictures, and sounds heard from
        // more than a few metres. (A stone also flares its own rune when it's chosen or found: StoneFlare.)
        static readonly Dictionary<string, string> chosen = new Dictionary<string, string>
        {
            { "found", "fx_bossstone_activate_Eikthyr+sfx_achievement_unlocked" },  // a column of light, when its text is closed
            { "read", "sfx_runestone_interact" },                                     // reading a stone, opening the altar
            { "choose", "fx_bossstone_activate_Eikthyr+sfx_runestone_activate" },                      // at the altar (a god's own plays at its stone)
            { "bind", "fx_bossstone_activate_Yagluth+sfx_offering" },
            { "awaken", "fx_bossstone_activate_TheElder+sfx_levelup" },
            { "slot2", "fx_GP_Activation+sfx_runestone_activate" },
            { "helmark", "vfx_wraith_death+sfx_ghost_death" },
            { "hellift", "fx_DvergerMage_Support_hit+sfx_Potion_health_Start" },
            { "tyr", "fx_shield_start+sfx_metal_shield_blocked" },
            { "bragi", "vfx_offering+vfx_MeadStrength+fx_FeastMeadowsEat" },
            { "frigg", "vfx_offering+vfx_Place_cauldron+sfx_gui_craftitem_cauldron_end" },
            { "freyr", "vfx_firetree_regrow+sfx_staff_elder_grow" },
            { "ullr", "vfx_offering+vfx_frostarrow_hit+sfx_arrow_hit" },
            { "idun", "vfx_offering+vfx_Potion_stamina_medium+sfx_Potion_stamina_Start" },
            { "hel", "vfx_wraith_death+sfx_wraith_alerted" },
            { "eir", "fx_DvergerMage_Support_hit+sfx_dverger_heal_finish" },
            { "mimir", "fx_portal_connected+sfx_runestone_interact" },
            { "skadi", "fx_shield_start_frost+sfx_ice_hit" },
            { "heimdall", "fx_guardstone_activate" },
            { "thor", "lightningAOE+sfx_staffthunderblood_thunder" },             // a real strike from the sky (its damage taken out)
            { "baldr", "fx_bossstone_activate_DragonQueen+sfx_shieldgenerator_startup" },
            { "hermod", "vfx_offering+vfx_LightFoot+sfx_frozenking_frozentwirl_wind" },
            { "odin", "vfx_odin_despawn+fx_raven_despawn+sfx_raven_kaw" },
            { "freyja", "vfx_HealthUpgrade" },
            { "loki", "fx_DvergerMage_Fire_hit" },
            { "sigyn", "vfx_offering+vfx_poisonarrow_hit+sfx_oozebomb_explode" },
            { "vidarr", "vfx_gdking_stomp+sfx_gameltroll_stomp_attack_impact" },
            { "njord", "fx_WaterImpact_Big+vfx_watersplash_longship+sfx_ship_waterimpact" },
        };
        // After the stone's text is closed (the first touch opens it, and an effect behind it goes unseen).
        internal static void AfterReading(string key, Vector3 at, Transform stone = null)
        {
            Plugin.Instance.StartCoroutine(WhenRead(key, at, stone));
        }

        static IEnumerator WhenRead(string key, Vector3 at, Transform stone)
        {
            float until = Time.time + 120f;
            yield return null; // the text opens in this frame
            while (TextViewer.instance != null && TextViewer.instance.IsVisible() && Time.time < until) yield return null;
            yield return new WaitForSeconds(0.3f);
            if (Player.m_localPlayer == null || ZNetScene.instance == null) yield break; // left the game meanwhile
            if (stone != null) StoneFlare.At(stone);
            Moment(key, at);
        }

        // A point brought down to the ground under it (a stone's pillar has its middle up in the air).
        internal static Vector3 OnGround(Vector3 at)
        {
            float ground;
            if (ZoneSystem.instance != null && ZoneSystem.instance.GetGroundHeight(at, out ground)) at.y = ground;
            return at;
        }

        // A moment ("found", "bind"...) or a god (a stone's id) where it happens.
        internal static void Moment(string key, Vector3 at, Transform follow = null)
        {
            string set;
            if (key != null && chosen.TryGetValue(key.ToLowerInvariant(), out set)) Play(set, at, follow);
        }

        // ---- choosing them: ssov_fx plays the candidates for each moment and god, one after another ----

        // The moments and the gods, each with a few of the game's effects to choose from (a set per line).
        internal static readonly KeyValuePair<string, string[]>[] Candidates =
        {
            Pair("found", "fx_GP_Stone+sfx_achievement_unlocked", "sfx_runestone_interact", "fx_ItemSparkles+sfx_achievement_unlocked", "vfx_pick_wisp+sfx_glowworm_pickup", "vfx_Potion_eitr_minor+sfx_Potion_eitr_minor", "sfx_gui_craftitem_end"),
            Pair("choose", "fx_GP_Activation+sfx_runestone_activate", "fx_guardstone_activate", "vfx_Potion_eitr_minor+sfx_runestone_activate", "fx_shield_start+sfx_weapons_lightning_enable", "fx_DvergerMage_Support_start"),
            Pair("bind", "vfx_offering+sfx_offering", "fx_bossstone_activate_Eikthyr", "vfx_Place_cauldron+sfx_gui_craftitem_cauldron_end", "fx_guardstone_activate"),
            Pair("awaken", "vfx_skilllevelup+sfx_levelup", "vfx_HealthUpgrade", "fx_GP_Activation+sfx_runestone_activate", "fx_bossstone_activate_TheElder", "vfx_Firework_Sparkler+sfx_achievement_unlocked"),
            Pair("slot2", "fx_GP_Activation+sfx_runestone_activate", "fx_bossstone_activate_Yagluth", "vfx_HealthUpgrade+sfx_deepnorth_gate_activate", "vfx_FireWork_ThunderStone"),
            Pair("helmark", "vfx_ghost_spawn+sfx_wraith_alerted", "fx_summon_spirit_spawn", "vfx_wraith_death+sfx_ghost_death", "vfx_Smoked+sfx_ghost_alert"),
            Pair("hellift", "vfx_Potion_health_medium+sfx_Potion_health_Start", "vfx_HealthUpgrade", "sfx_dverger_heal_finish", "fx_DvergerMage_Support_hit"),
            Pair("tyr", "vfx_perfectblock+sfx_perfectblock", "vfx_blocked+sfx_metal_shield_blocked", "fx_ShieldCharge_1", "fx_GoblinShieldHit"),
            Pair("bragi", "vfx_MeadSplash+sfx_MeadBurp", "vfx_MeadStrength", "fx_FeastMeadowsEat", "sfx_MeadBurp"),
            Pair("frigg", "fx_FeastMeadowsEat", "fx_FoodSteam+sfx_gui_craftitem_cauldron_end", "vfx_Potion_health_medium+sfx_Potion_health_minor", "vfx_Place_cauldron"),
            Pair("freyr", "vfx_turnip_grow", "vfx_Place_replant+sfx_staff_elder_grow", "vfx_pinetree_regrow", "vfx_firetree_regrow+sfx_staff_elder_grow"),
            Pair("ullr", "vfx_arrowhit+sfx_arrow_hit", "vfx_frostarrow_hit", "vfx_poisonarrow_hit", "vfx_raven_feathers+sfx_arrow_hit"),
            Pair("idun", "vfx_pickable_pick+sfx_pickable_pick", "vfx_turnip_grow+sfx_pickable_pick", "fx_FeastMeadowsEat", "vfx_Potion_stamina_medium+sfx_Potion_stamina_Start"),
            Pair("hel", "vfx_ghost_spawn+sfx_ghost_alert", "vfx_wraith_death+sfx_wraith_alerted", "fx_summon_spirit_spawn+sfx_staffspiritcaller_summon", "vfx_Smoked+sfx_ghosts_idle"),
            Pair("eir", "vfx_Potion_health_medium+sfx_Potion_health_medium", "fx_DvergerMage_Support_hit+sfx_dverger_heal_finish", "vfx_HealthUpgrade+sfx_greydwarf_shaman_heal"),
            Pair("mimir", "vfx_watersplash_bathtub", "fx_portal_connected+sfx_runestone_interact", "sfx_demister_start", "vfx_Potion_eitr_minor+sfx_Potion_eitr_minor"),
            Pair("skadi", "fx_fenring_icenova", "fx_iceshard_hit+sfx_ice_hit", "vfx_Frost+sfx_Frost_Start", "fx_frostcloud+sfx_frozenking_frozentwirl_wind", "fx_shield_start_frost"),
            Pair("heimdall", "sfx_fader_bell", "fx_guardstone_activate", "sfx_deepnorth_gate_activate", "fx_portal_connected", "sfx_hugin_kaw"),
            Pair("thor", "lightningAOE+sfx_thunder", "fx_Lightning@40+fx_lightningweapon_hit+sfx_thunder", "fx_JotunWitch_LightningBolt_Explosion+sfx_thunder", "fx_JotunWitch_LightningBolt_Trigger+fx_JotunWitch_LightningBolt_Explosion", "fx_chainlightning_hit+sfx_staffthunderblood_thunder", "vfx_FireWork_ThunderStone"),
            Pair("baldr", "fx_guardstone_shield", "vfx_StaffShield+sfx_stafffrostorbs_shield_spawn", "fx_shield_start", "vfx_shieldgenerator_startup+sfx_shieldgenerator_startup"),
            Pair("hermod", "vfx_LightFoot", "vfx_MeadHasty+sfx_dodge", "fx_perfectdodge+sfx_jotunwitch_flight", "sfx_frozenking_frozentwirl_wind"),
            Pair("odin", "vfx_raven_feathers+fx_raven_despawn+sfx_raven_kaw", "vfx_odin_despawn", "fx_raven_despawn+sfx_raven_kaw", "vfx_raven_feathers+sfx_raven_flap", "sfx_hugin_kaw+vfx_odin_despawn"),
            Pair("freyja", "vfx_raven_feathers+sfx_dverger_heal_start", "vfx_HealthUpgrade", "fx_DvergerMage_Support_start", "vfx_MeadStrength+sfx_Potion_health_Start"),
            Pair("loki", "vfx_Burning_green+sfx_UndeadBurn_Start", "fx_DvergerMage_Fire_hit", "fx_perfectdodge+sfx_perfect_dodge", "vfx_UndeadBurn", "fx_fireball_staff_explosion"),
            Pair("sigyn", "vfx_Poison+sfx_Poison_Start", "vfx_poisonarrow_hit+sfx_oozebomb_explode", "vfx_MeadSplash", "fx_BonemawSerpent_poisonbreath"),
            Pair("vidarr", "fx_eikthyr_stomp", "vfx_gdking_stomp+sfx_gdking_stomp", "sfx_gameltroll_stomp_attack_impact", "sfx_lox_attack_stomp"),
            Pair("njord", "fx_WaterImpact_Big", "vfx_watersplash_longship+sfx_ship_waterimpact", "vfx_WaterImpact_VikingShip", "fx_land_water+sfx_land_water"),
        };

        static KeyValuePair<string, string[]> Pair(string key, params string[] sets)
        {
            return new KeyValuePair<string, string[]>(key, sets);
        }

        static string[] Of(string key)
        {
            foreach (KeyValuePair<string, string[]> pair in Candidates)
                if (pair.Key == key) return pair.Value;
            return null;
        }

        static Coroutine running;

        // In front of the player, on the ground.
        static Vector3 Spot(Player player)
        {
            Vector3 at = player.transform.position + player.transform.forward * 4f;
            float ground;
            if (ZoneSystem.instance != null && ZoneSystem.instance.GetGroundHeight(at, out ground)) at.y = ground;
            return at;
        }

        static IEnumerator PlayAll(string key, string[] sets)
        {
            for (int i = 0; i < sets.Length; i++)
            {
                Player player = Player.m_localPlayer;
                if (player == null) yield break;
                Tell(player, key + " " + (i + 1) + "/" + sets.Length + ":  " + sets[i]);
                Effects.Play(sets[i], Spot(player));
                yield return new WaitForSeconds(5f);
            }
            running = null;
        }

        static void Tell(Player player, string text)
        {
            player.Message(MessageHud.MessageType.TopLeft, text, 0, null);
            Plugin.Log.LogInfo("ssov_fx " + text);
        }

        // ---- the self-check: ssov_fx shots plays every set in turn in front of the player, photographs it
        // three times (0.25 s, 0.9 s, 1.8 s after it starts) into one picture, and writes what it really did
        // (particles, lights, sounds playing and how loud) to a report, so they can be judged without anyone
        // watching and listening to each one. ----

        static readonly float[] ShotTimes = { 0.25f, 0.9f, 1.8f };
        const int ShotW = 480, ShotH = 270;

        const string StoneMark = "#stone";
        static Texture2D sheet;

        // The ground where the camera's view meets it (or 8 m out).
        static Vector3 AimPoint(Camera cam)
        {
            RaycastHit hit;
            if (Physics.Raycast(cam.transform.position, cam.transform.forward, out hit, 40f, LayerMask.GetMask("terrain", "static_solid", "Default", "piece")))
                return hit.point;
            return OnGround(cam.transform.position + cam.transform.forward * 8f);
        }

        static string ShotsFolder()
        {
            return System.IO.Path.Combine(System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "StandingStonesOfValheim"), "fx");
        }

        static IEnumerator Shots(bool all)
        {
            List<KeyValuePair<string, string>> sets = new List<KeyValuePair<string, string>>();
            foreach (KeyValuePair<string, string> pair in chosen) sets.Add(new KeyValuePair<string, string>("chosen_" + pair.Key, pair.Value));
            if (all)
                foreach (KeyValuePair<string, string[]> pair in Candidates)
                    for (int i = 0; i < pair.Value.Length; i++)
                        sets.Add(new KeyValuePair<string, string>(pair.Key + "_" + (i + 1), pair.Value[i]));
            StringBuilder report = new StringBuilder();
            Player player = Player.m_localPlayer;
            Camera cam = Camera.main;
            if (player == null || cam == null)
            {
                running = null;
                yield break;
            }
            // Each run in a folder of its own, so runs don't mix.
            string folder = System.IO.Path.Combine(ShotsFolder(), System.DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            System.IO.Directory.CreateDirectory(folder);
            // Where the camera looks (with freefly the camera is free of the player, who can't hide anything).
            Vector3 at = AimPoint(cam);
            // A standing stone in view: first, its flare and its god's own effect, as when it's chosen there.
            StandingStone near = null;
            foreach (StandingStone s in MapPins.Loaded)
                if (s != null && Vector3.Distance(s.transform.position, cam.transform.position) < 80f
                    && (near == null || Vector3.Distance(s.transform.position, cam.transform.position) < Vector3.Distance(near.transform.position, cam.transform.position)))
                    near = s;
            if (near != null && chosen.ContainsKey(near.m_stoneId.ToLowerInvariant()))
                sets.Insert(0, new KeyValuePair<string, string>("stone_" + near.m_stoneId, StoneMark));
            for (int n = 0; n < sets.Count; n++)
            {
                if (Player.m_localPlayer == null) break;
                string key = sets[n].Key, set = sets[n].Value;
                Tell(Player.m_localPlayer, "shots " + (n + 1) + "/" + sets.Count + ": " + key);
                float start = Time.time;
                List<GameObject> made;
                if (set == StoneMark && near != null)
                {
                    StoneFlare.At(near.transform);
                    set = chosen[near.m_stoneId.ToLowerInvariant()];
                    made = Play(set, StandingStone.InFront(near.transform, Player.m_localPlayer));
                }
                else made = Play(set, at);
                if (sheet != null) Object.Destroy(sheet); // one left by a run that was stopped
                sheet = new Texture2D(ShotW * ShotTimes.Length, ShotH, TextureFormat.RGB24, false);
                for (int s = 0; s < ShotTimes.Length; s++)
                {
                    while (Time.time - start < ShotTimes[s]) yield return null;
                    yield return new WaitForEndOfFrame();
                    if (s == 0) report.Append(key).Append("  [").Append(set).Append("]\n").Append(Describe(made));
                    Texture2D shot = Shot(cam);
                    if (shot != null)
                    {
                        sheet.SetPixels(s * ShotW, 0, ShotW, ShotH, shot.GetPixels());
                        Object.Destroy(shot);
                    }
                }
                sheet.Apply();
                try { System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, (n + 1).ToString("000") + "_" + key + ".png"), sheet.EncodeToPNG()); }
                catch (System.Exception e) { Plugin.Log.LogWarning("ssov_fx shots: " + e.Message); }
                Object.Destroy(sheet);
                sheet = null;
                foreach (GameObject go in made) Remove(go);
                yield return new WaitForSeconds(0.4f);
            }
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "report.txt"), report.ToString()); }
            catch (System.Exception e) { Plugin.Log.LogWarning("ssov_fx shots: " + e.Message); }
            if (Player.m_localPlayer != null) Tell(Player.m_localPlayer, "shots: done, " + sets.Count + " sets");
            running = null;
        }

        // The camera's view without the HUD, small.
        static Texture2D Shot(Camera cam)
        {
            if (cam == null) return null;
            RenderTexture rt = RenderTexture.GetTemporary(ShotW, ShotH, 24);
            RenderTexture before = cam.targetTexture, active = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                Texture2D tex = new Texture2D(ShotW, ShotH, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, ShotW, ShotH), 0, 0);
                tex.Apply();
                return tex;
            }
            finally
            {
                cam.targetTexture = before;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        // What a set really does a moment after it starts.
        static string Describe(List<GameObject> made)
        {
            StringBuilder text = new StringBuilder();
            if (made.Count == 0) text.Append("  NOTHING MADE (not found?)\n");
            foreach (GameObject go in made)
            {
                if (go == null)
                {
                    text.Append("  (already gone)\n");
                    continue;
                }
                int particles = 0, playing = 0, meshes = 0, lights = 0;
                foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>())
                {
                    particles += ps.particleCount;
                    if (ps.isPlaying) playing++;
                }
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
                    if (r.enabled && !(r is ParticleSystemRenderer)) meshes++;
                float brightest = 0f;
                foreach (Light l in go.GetComponentsInChildren<Light>())
                    if (l.enabled)
                    {
                        lights++;
                        brightest = Mathf.Max(brightest, l.intensity);
                    }
                text.Append("  ").Append(go.name.Replace("(Clone)", "")).Append(": particles ").Append(particles).Append(" (").Append(playing)
                    .Append(" systems playing), meshes ").Append(meshes).Append(", lights ").Append(lights);
                if (lights > 0) text.Append(" (brightest ").Append(brightest.ToString("0.0")).Append(")");
                foreach (AudioSource a in go.GetComponentsInChildren<AudioSource>())
                    text.Append(", sound ").Append(a.clip != null ? a.clip.name : "?").Append(a.isPlaying ? " playing" : " NOT playing")
                        .Append(" vol ").Append(a.volume.ToString("0.00")).Append(" range ").Append(a.maxDistance.ToString("0"));
                text.Append('\n');
            }
            return text.ToString();
        }

        static void Remove(GameObject go)
        {
            if (go == null) return;
            ZNetView view = go.GetComponent<ZNetView>();
            if (view != null && view.IsValid())
            {
                if (view.IsOwner() && ZNetScene.instance != null) ZNetScene.instance.Destroy(go);
            }
            else Object.Destroy(go);
        }

        [HarmonyPatch(typeof(Terminal), "InitTerminal")]
        static class Command
        {
            static void Postfix()
            {
                // A tool for making the mod, not for playing: only there with DebugLog on.
                if (!Plugin.DebugLog.Value) return;
                new Terminal.ConsoleCommand("ssov_fx",
                    "[moment or god] [number] - StandingStonesOfValheim: plays the effects to choose from (for testing). Without a name: the list; 'check': which are missing",
                    args =>
                    {
                        Player player = Player.m_localPlayer;
                        if (player == null) return;
                        if (args.Length < 2)
                        {
                            StringBuilder list = new StringBuilder("ssov_fx <name> plays its candidates one by one (5 s apart); ssov_fx <name> <number> plays one again. Names:");
                            foreach (KeyValuePair<string, string[]> pair in Candidates) list.Append(' ').Append(pair.Key);
                            args.Context.AddString(list.ToString());
                            return;
                        }
                        string key = args[1].ToLowerInvariant();
                        if (key == "check")
                        {
                            Check(args.Context);
                            return;
                        }
                        if (key == "shots")
                        {
                            if (running != null) Plugin.Instance.StopCoroutine(running);
                            bool all = args.Length >= 3 && args[2].ToLowerInvariant() == "all";
                            args.Context.AddString("ssov_fx shots: stand still, facing open ground. The pictures and report.txt go to " + ShotsFolder());
                            running = Plugin.Instance.StartCoroutine(Shots(all));
                            return;
                        }
                        string[] sets = Of(key);
                        if (sets == null)
                        {
                            args.Context.AddString("No such name: " + key + ". ssov_fx alone shows the names.");
                            return;
                        }
                        if (running != null) Plugin.Instance.StopCoroutine(running);
                        running = null;
                        int number;
                        if (args.Length >= 3 && int.TryParse(args[2], out number) && number >= 1 && number <= sets.Length)
                        {
                            Tell(player, key + " " + number + "/" + sets.Length + ":  " + sets[number - 1]);
                            Effects.Play(sets[number - 1], Spot(player));
                            return;
                        }
                        running = Plugin.Instance.StartCoroutine(PlayAll(key, sets));
                    }, true);
            }

            // Which candidates the game doesn't have, and which carry a network object or harmful parts
            // (taken out when played, but good to know).
            // The chosen sets and every candidate: missing ones, and for each the scripts it carries, whether
            // it goes the harmful way, saves into the world, and takes itself away (in the log).
            static void Check(Terminal context)
            {
                int missing = 0, noted = 0;
                List<KeyValuePair<string, string>> all = new List<KeyValuePair<string, string>>();
                foreach (KeyValuePair<string, string> pair in chosen) all.Add(new KeyValuePair<string, string>("chosen_" + pair.Key, pair.Value));
                foreach (KeyValuePair<string, string[]> pair in Candidates)
                    foreach (string set in pair.Value) all.Add(new KeyValuePair<string, string>(pair.Key, set));
                foreach (KeyValuePair<string, string> pair in all)
                    foreach (string raw in pair.Value.Split('+'))
                    {
                        string name = raw.Trim();
                        int sep = name.IndexOf('@');
                        if (sep > 0) name = name.Substring(0, sep);
                        GameObject prefab = Find(name);
                        if (prefab == null)
                        {
                            missing++;
                            context.AddString("missing: " + pair.Key + " " + name);
                            Plugin.Log.LogInfo("ssov_fx missing: " + pair.Key + " " + name);
                            continue;
                        }
                        noted++;
                        HashSet<string> scripts = new HashSet<string>();
                        foreach (MonoBehaviour script in prefab.GetComponentsInChildren<MonoBehaviour>(true))
                            if (script != null) scripts.Add(script.GetType().Name);
                        ZNetView view = prefab.GetComponent<ZNetView>();
                        TimedDestruction timer = prefab.GetComponent<TimedDestruction>();
                        Plugin.Log.LogInfo("ssov_fx " + pair.Key + " " + name + ": " + (Harmful(prefab) ? "HARMFUL (stripped copy) " : "") +
                            (view != null ? "network" + (view.m_persistent ? " PERSISTENT" : "") + ", " : "") +
                            (timer != null && timer.m_triggerOnAwake && timer.m_timeout > 0f ? "own timer " + timer.m_timeout.ToString("0.#") + " s" : "our cleanup") +
                            "; scripts: " + string.Join(" ", new List<string>(scripts).ToArray()));
                    }
                context.AddString("ssov_fx check: " + missing + " missing, " + noted + " looked at (details in the log).");
            }
        }
    }
}
