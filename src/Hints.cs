using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // Reading a stone hints at a stone this character hasn't found (see Next). Only the server knows where the
    // stones are, so the client asks it over an RPC; the answer is a direction and a rough distance, told as text
    // (no map pin): across the screen the first time a stone is read, in the corner after that; the last one is
    // also in the compendium.
    static class Hints
    {
        const string RequestRpc = "SSoV_HintRequest";
        const string AnswerRpc = "SSoV_HintAnswer";
        const float NearDistance = 700f;
        const float FarDistance = 2000f;

        static readonly string[] Directions = { "n", "ne", "e", "se", "s", "sw", "w", "nw" };
        static readonly System.Reflection.MethodInfo serverPeerId = AccessTools.Method(typeof(ZRoutedRpc), "GetServerPeerID");
        static float lastAsked = -100f;
        static string askedAt = ""; // the stone whose reading asked
        static bool askedLoud;

        internal static void RegisterRpcs()
        {
            ZRoutedRpc.instance.Register<ZPackage>(RequestRpc, OnRequest);
            ZRoutedRpc.instance.Register<ZPackage>(AnswerRpc, OnAnswer);
        }

        internal static void Ask(Stone touched, Vector3 at, bool loud)
        {
            Player player = Player.m_localPlayer;
            if (player == null || ZRoutedRpc.instance == null || (!loud && Time.time - lastAsked < 3f)) return;
            lastAsked = Time.time;
            askedAt = touched.Id;
            askedLoud = loud;
            ZPackage request = new ZPackage();
            request.Write(touched.Id);
            request.Write(at);
            request.Write(string.Join(",", StoneData.Found(player).ToArray()));
            ZRoutedRpc.instance.InvokeRoutedRPC((long)serverPeerId.Invoke(ZRoutedRpc.instance, null), RequestRpc, request);
        }

        // Server: answers with a direction index (0 north, clockwise in eighths; -1 for none left) and a
        // distance band (0 near, 1 a long way, 2 very far).
        static void OnRequest(long sender, ZPackage request)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZoneSystem.instance == null) return;
            Stone touched = Stone.Find(request.ReadString());
            Vector3 from = request.ReadVector3();
            List<string> found = new List<string>(request.ReadString().Split(','));
            Vector3 target;
            float best;
            Stone which;
            bool any = Next(touched, from, found, out target, out best, out which);
            ZPackage answer = new ZPackage();
            if (!any)
            {
                answer.Write(-1);
                answer.Write(0);
            }
            else
            {
                answer.Write(Direction(from, target));
                answer.Write(best < NearDistance ? 0 : best < FarDistance ? 1 : 2);
            }
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, AnswerRpc, answer);
            Plugin.Debug("Hint for " + sender + ": " + (any ? which.Id + " " + best.ToString("F0") + " m away" : "none left"));
        }

        // The lands in the order a player comes to them.
        static readonly string[] Lands = { "ssov_land_meadows", "ssov_land_blackforest", "ssov_land_swamp", "ssov_land_mountain", "ssov_land_plains", "ssov_land_mistlands", "ssov_land_ashlands", "ssov_land_deepnorth" };

        internal static int Step(Stone stone)
        {
            return Mathf.Max(0, System.Array.IndexOf(Lands, stone.Land)); // (the shores with the Meadows)
        }

        // Which stone to hint at: the nearest one not found in the same land, unless it's very far and another is
        // nearer. That other one is of a land the player knows already or the next one, so no one is sent from the
        // Meadows to the Ashlands; only when nothing else is left, the nearest of any land.
        internal static bool Next(Stone touched, Vector3 from, List<string> found, out Vector3 target, out float distance, out Stone which)
        {
            Vector3[] at = new Vector3[3]; // the same land, up to the next land, any land
            float[] far = { float.MaxValue, float.MaxValue, float.MaxValue };
            Stone[] stones = new Stone[3];
            foreach (ZoneSystem.LocationInstance instance in Commands.Instances(null))
            {
                Stone stone = Stone.ByLocation(instance.m_location.m_prefabName);
                if (stone == null || found.Contains(stone.Id)) continue;
                float d = Commands.Distance(instance, from);
                for (int i = 0; i < 3; i++)
                {
                    if (i == 0 && (touched == null || stone.Land != touched.Land)) continue;
                    if (i == 1 && (touched == null || Step(stone) > Step(touched) + 1)) continue;
                    if (d < far[i]) { far[i] = d; at[i] = instance.m_position; stones[i] = stone; }
                }
            }
            int best = stones[0] != null && far[0] < FarDistance ? 0 : stones[1] != null ? 1 : 2;
            target = at[best];
            distance = far[best];
            which = stones[best];
            return which != null;
        }

        // 0 north, 1 northeast... clockwise in eighths.
        internal static int Direction(Vector3 from, Vector3 to)
        {
            float angle = Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg; // 0 = north (+z), 90 = east
            return ((Mathf.RoundToInt(angle / 45f) % 8) + 8) % 8;
        }

        static readonly string[] English = { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };

        // For the console, which is in English.
        internal static string DirectionName(Vector3 from, Vector3 to) { return English[Direction(from, to)]; }

        static void OnAnswer(long sender, ZPackage answer)
        {
            if (sender != Commands.ServerPeer()) return;
            int direction = Mathf.Min(answer.ReadInt(), Directions.Length - 1);
            int band = Mathf.Clamp(answer.ReadInt(), 0, 2);
            string text = direction < 0 ? Texts.Get("ssov_hint_none")
                : Texts.Get("ssov_hint", Texts.Get("ssov_dir_" + Directions[direction]), Texts.Get("ssov_far_" + band));
            Player player = Player.m_localPlayer;
            if (player != null && askedAt.Length > 0) StoneData.SetHint(player, direction < 0 ? "" : askedAt + ":" + direction + ":" + band);
            if (player != null && askedLoud) StoneData.AddPointed(player, askedAt);
            Plugin.Instance.StartCoroutine(ShowWhenRead(text, askedLoud));
        }

        // The last hint in this world, for the compendium; "" if there's none.
        internal static string Last(Player player)
        {
            string[] parts = StoneData.Hint(player).Split(':');
            int direction, band;
            Stone stone = parts.Length == 3 ? Stone.Find(parts[0]) : null;
            if (stone == null || !int.TryParse(parts[1], out direction) || !int.TryParse(parts[2], out band)) return "";
            if (direction < 0 || direction >= Directions.Length || band < 0 || band > 2) return "";
            return Texts.Get("ssov_page_hint", stone.NameToken, Texts.Get("ssov_dir_" + Directions[direction]), Texts.Get("ssov_far_" + band));
        }

        // After the player closes the stone's text, so the message isn't hidden behind it.
        static IEnumerator ShowWhenRead(string text, bool loud)
        {
            float until = Time.time + 120f;
            while (TextViewer.instance != null && TextViewer.instance.IsVisible() && Time.time < until) yield return null;
            yield return new WaitForSeconds(0.4f);
            // Across the middle of the screen the first time (in the corner it went unseen), then in the corner: it
            // comes after every reading.
            if (Player.m_localPlayer != null) Player.m_localPlayer.Message(loud ? MessageHud.MessageType.Center : MessageHud.MessageType.TopLeft, text, 0, null);
        }
    }
}
