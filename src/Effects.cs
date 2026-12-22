using System.Collections;
using System.Collections.Generic;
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
    static partial class Effects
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
    }
}
