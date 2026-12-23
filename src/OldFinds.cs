using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // Before 1.2.0 stones didn't show on the map, and a character only knew which gods' stones they had found, not
    // where. So the first time such a character comes into each world with this version, the stones of those gods that
    // stand where their map is already open go on it. Only the server knows where the stones are: it's asked, as for a
    // hint. What lies under the map's fog stays unknown.
    static class OldFinds
    {
        const string RequestRpc = "SSoV_OldFindsRequest";
        const string AnswerRpc = "SSoV_OldFindsAnswer";

        static readonly System.Reflection.MethodInfo serverPeerId = AccessTools.Method(typeof(ZRoutedRpc), "GetServerPeerID");
        static readonly System.Reflection.MethodInfo isExplored = AccessTools.Method(typeof(Minimap), "IsExplored", new[] { typeof(Vector3) });
        static readonly System.Reflection.FieldInfo hasMap = AccessTools.Field(typeof(Minimap), "m_hasGenerated");

        static Player askedFor;
        static int asked;
        static float next;

        internal static void RegisterRpcs()
        {
            ZRoutedRpc.instance.Register<ZPackage>(RequestRpc, OnRequest);
            ZRoutedRpc.instance.Register<ZPackage>(AnswerRpc, OnAnswer);
        }

        // The game has made its map and read the character's own.
        internal static bool HasMap(Minimap map) { return (bool)hasMap.GetValue(map); }

        // Every second from the map's own tick, while pins are on.
        internal static void Tick(Player player, Minimap map)
        {
            if (player != askedFor)
            {
                askedFor = player;
                asked = 0;
                next = Time.time + 5f; // (the character's map is read in a moment after they appear)
            }
            if (Time.time < next || asked >= 3 || !StoneData.OldFindsWait(player) || !HasMap(map) || ZRoutedRpc.instance == null) return;
            asked++;
            next = Time.time + 20f; // (no answer: a server busy, or without this version; three times, then next time)
            ZPackage request = new ZPackage();
            request.Write(StoneData.OldFinds(player));
            ZRoutedRpc.instance.InvokeRoutedRPC((long)serverPeerId.Invoke(ZRoutedRpc.instance, null), RequestRpc, request);
        }

        // Server: where those gods' stones stand.
        static void OnRequest(long sender, ZPackage request)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZoneSystem.instance == null) return;
            List<string> gods = new List<string>(request.ReadString().Split(','));
            List<ZoneSystem.LocationInstance> found = new List<ZoneSystem.LocationInstance>();
            foreach (ZoneSystem.LocationInstance instance in Commands.Instances(null))
                if (gods.Contains(Stone.ByLocation(instance.m_location.m_prefabName).Id)) found.Add(instance);
            ZPackage answer = new ZPackage();
            answer.Write(found.Count);
            foreach (ZoneSystem.LocationInstance instance in found)
            {
                answer.Write(Stone.ByLocation(instance.m_location.m_prefabName).Id);
                answer.Write(instance.m_position);
            }
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, AnswerRpc, answer);
        }

        static void OnAnswer(long sender, ZPackage answer)
        {
            if (sender != Commands.ServerPeer()) return;
            Player player = Player.m_localPlayer;
            Minimap map = Minimap.instance;
            if (player == null || map == null || !StoneData.OldFindsWait(player)) return;
            int count = Mathf.Clamp(answer.ReadInt(), 0, 1000), shown = 0;
            for (int i = 0; i < count; i++)
            {
                string id = answer.ReadString();
                Vector3 at = answer.ReadVector3();
                if (Stone.Find(id) == null || !(bool)isExplored.Invoke(map, new object[] { at })) continue;
                if (MapPins.See(player, id, at)) shown++;
            }
            if (count == 0 && asked < 3) return; // (the server has none on its list yet: asked again; none at all the third time)
            StoneData.OldFindsDone(player);
            Plugin.Debug("Stones found before 1.2.0: " + shown + " of " + count + " are on open map");
        }
    }
}
