using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // ssov_info: how many of each stone this world has, and what this character has found and chosen.
    // ssov_goto [stone] (cheat): teleport to the closest stone (of that god, or one not found yet).
    // ssov_placestones (cheat): add the stones the world is missing now.
    // ssov_reset / ssov_findall (cheats, for testing): forget or find every stone for this character.
    // Where the stones are is only known on the server. In single player and for the host that's this game;
    // on a dedicated server an admin's game asks the server over an RPC, and the server checks that they
    // are an admin.
    [HarmonyPatch(typeof(Terminal), "InitTerminal")]
    static class Commands
    {
        const string RequestRpc = "SSoV_Command";
        const string AnswerRpc = "SSoV_CommandAnswer";
        static readonly System.Reflection.MethodInfo serverPeerId = AccessTools.Method(typeof(ZRoutedRpc), "GetServerPeerID");

        static void Postfix()
        {
            new Terminal.ConsoleCommand("ssov_info",
                "- StandingStonesOfValheim: how many of each standing stone this world has, and which ones you have found",
                args =>
                {
                    Player player = Player.m_localPlayer;
                    if (player != null)
                    {
                        Stone active = StoneData.Active(player);
                        Stone second = SecondSlot.Working(player);
                        args.Context.AddString("Chosen: " + (active != null ? active.Id : "none") + (SecondSlot.Counts(player) ? ", second slot: " + (second != null ? second.Id : "none") : "") +
                            ". Found: " + Join(StoneData.Found(player)) + ". Awake: " + (Trials.Enabled ? Join(StoneData.Awake(player)) : "all (trials off)") +
                            ". Bound to the altar: " + Join(StoneData.Bound(player)) + ".");
                        if (SecondSlot.Enabled) args.Context.AddString(Localization.instance.Localize(SecondSlot.StatusText(player)));
                    }
                    Vector3 from = player != null ? player.transform.position : Vector3.zero;
                    if (IsServer())
                        foreach (string line in InfoLines(from)) args.Context.AddString(line);
                    else Ask(args.Context, "info", "", from);
                });

            new Terminal.ConsoleCommand("ssov_goto",
                "[stone] - StandingStonesOfValheim: teleport to the closest standing stone of that god, or without a name to the closest one you haven't found",
                args =>
                {
                    Player player = Player.m_localPlayer;
                    if (player == null) return;
                    string wanted = args.Length > 1 ? args[1] : "";
                    if (!IsServer())
                    {
                        Ask(args.Context, "goto", wanted, player.transform.position);
                        return;
                    }
                    if (!NeedsCheats(args.Context)) return;
                    Vector3 target;
                    string line;
                    bool any = GotoTarget(wanted, StoneData.Found(player), player.transform.position, out target, out line);
                    args.Context.AddString(line);
                    if (any) TeleportNear(player, target);
                }, false, optionsFetcher: () =>
                {
                    List<string> names = new List<string>();
                    foreach (Stone stone in Stone.Placed()) names.Add(stone.Id);
                    return names;
                });

            new Terminal.ConsoleCommand("ssov_placestones",
                "- StandingStonesOfValheim: add the stones this world is missing now (as on a world's first start with the mod, also in explored land); single player, the host or a server admin",
                args =>
                {
                    if (!IsServer())
                    {
                        Ask(args.Context, "placestones", "", Vector3.zero);
                        return;
                    }
                    if (!NeedsCheats(args.Context)) return;
                    args.Context.AddString("Looking for missing stones; the result follows here and in the log.");
                    Terminal context = args.Context;
                    ExistingWorlds.RunNow(text => context.AddString(text));
                }, false);

            new Terminal.ConsoleCommand("ssov_reset",
                "- StandingStonesOfValheim: this character forgets every standing stone (for testing)",
                args =>
                {
                    if (Player.m_localPlayer == null) return;
                    StoneData.Reset(Player.m_localPlayer);
                    StoneEffects.Apply(Player.m_localPlayer);
                    Trials.Reset();
                    StandingStone.HoverChanged();
                    MapPins.Changed();
                    args.Context.AddString("Forgot every standing stone (and the second slot, the trials, the daily powers and Hel's mark).");
                }, true);

            new Terminal.ConsoleCommand("ssov_findall",
                "- StandingStonesOfValheim: this character has found every standing stone; their trials are open (for testing)",
                args =>
                {
                    if (Player.m_localPlayer == null) return;
                    // As a first touch does: the trial is given (with trials off, the stone stays awake later).
                    foreach (Stone stone in Stone.All)
                        if (StoneData.AddFound(Player.m_localPlayer, stone.Id)) Trials.Give(Player.m_localPlayer, stone);
                    Trials.Changed();
                    StandingStone.HoverChanged();
                    StoneEvents.RefreshRecipes(Player.m_localPlayer); // the rune altar can be built now
                    args.Context.AddString("Found every standing stone. ssov_awakeall passes their trials too.");
                }, true);

            new Terminal.ConsoleCommand("ssov_awakeall",
                "- StandingStonesOfValheim: every stone this character has found is awake, its trial passed (for testing)",
                args =>
                {
                    if (Player.m_localPlayer == null) return;
                    foreach (string id in StoneData.Found(Player.m_localPlayer)) StoneData.AddAwake(Player.m_localPlayer, id);
                    Trials.Reset();
                    StandingStone.HoverChanged();
                    args.Context.AddString("Every found stone is awake.");
                }, true);
        }

        static string Join(List<string> ids)
        {
            return ids.Count == 0 ? "none" : string.Join(", ", ids.ToArray());
        }

        static bool IsServer()
        {
            return ZoneSystem.instance != null && ZNet.instance != null && ZNet.instance.IsServer();
        }

        // ssov_goto and ssov_placestones aren't marked as cheats: the game only allows cheats on the server,
        // so an admin's game on a dedicated server could never send them. Here (single player, the host)
        // they need devcommands; a dedicated server checks the admin list instead.
        static bool NeedsCheats(Terminal context)
        {
            if (context.IsCheatsEnabled()) return true;
            context.AddString("This command needs devcommands.");
            return false;
        }

        // ---- the answers, worked out on the server ----

        static List<string> InfoLines(Vector3 from)
        {
            List<string> lines = new List<string>();
            List<ZoneSystem.LocationInstance> stones = Instances(null);
            if (stones.Count == 0)
            {
                lines.Add("This world has no standing stones yet. With PlaceInExistingWorlds on they are added a little after the world loads; ssov_placestones (devcommands) adds them now.");
                return lines;
            }
            foreach (Stone stone in Stone.All)
            {
                List<ZoneSystem.LocationInstance> mine = Instances(stone);
                if (mine.Count == 0) continue;
                mine.Sort((a, b) => Distance(a, from).CompareTo(Distance(b, from)));
                lines.Add(stone.Id + ": " + mine.Count + " in the world, closest " + Distance(mine[0], from).ToString("0", CultureInfo.InvariantCulture) + " m away, " + Hints.DirectionName(from, mine[0].m_position));
            }
            lines.Add("Teleport to one: ssov_goto [stone] (needs devcommands)");
            return lines;
        }

        // The closest stone of the god named (any god's, of those not found, for ""); line says what happened.
        static bool GotoTarget(string name, List<string> found, Vector3 from, out Vector3 target, out string line)
        {
            target = Vector3.zero;
            Stone wanted = null;
            if (!string.IsNullOrEmpty(name))
            {
                foreach (Stone stone in Stone.All)
                    if (string.Equals(stone.Id, name, System.StringComparison.OrdinalIgnoreCase)) wanted = stone;
                if (wanted == null)
                {
                    line = "Unknown stone " + name + ".";
                    return false;
                }
            }
            bool any = false;
            ZoneSystem.LocationInstance best = new ZoneSystem.LocationInstance();
            foreach (ZoneSystem.LocationInstance instance in Instances(wanted))
            {
                Stone stone = Stone.ByLocation(instance.m_location.m_prefabName);
                if (wanted == null && found.Contains(stone.Id)) continue;
                if (!any || Distance(instance, from) < Distance(best, from)) best = instance;
                any = true;
            }
            if (!any)
            {
                line = wanted == null ? "You have found every stone this world has." : "This world has no " + wanted.Id + " stone.";
                return false;
            }
            target = best.m_position;
            line = "Teleporting " + Distance(best, from).ToString("0", CultureInfo.InvariantCulture) + " m to " + best.m_location.m_prefabName + ".";
            return true;
        }

        static void TeleportNear(Player player, Vector3 p)
        {
            player.TeleportTo(new Vector3(p.x + 6f, p.y + 1f, p.z + 6f), player.transform.rotation, true);
        }

        // ---- asking a dedicated server ----

        internal static void RegisterRpcs()
        {
            ZRoutedRpc.instance.Register<ZPackage>(RequestRpc, OnRequest);
            ZRoutedRpc.instance.Register<ZPackage>(AnswerRpc, OnAnswer);
        }

        // What this game last asked the server (only that command's answer is taken, and only from the server).
        static string pending;

        internal static long ServerPeer()
        {
            return (long)serverPeerId.Invoke(ZRoutedRpc.instance, null);
        }

        static void Ask(Terminal context, string command, string arg, Vector3 from)
        {
            if (ZNet.instance == null || ZRoutedRpc.instance == null || serverPeerId == null)
            {
                context.AddString("Where the stones are is only known on the server.");
                return;
            }
            pending = command;
            ZPackage request = new ZPackage();
            request.Write(command);
            request.Write(arg);
            request.Write(from);
            Player player = Player.m_localPlayer;
            request.Write(player != null ? string.Join(",", StoneData.Found(player).ToArray()) : "");
            ZRoutedRpc.instance.InvokeRoutedRPC(ServerPeer(), RequestRpc, request);
            context.AddString("Asking the server...");
        }

        static void OnRequest(long sender, ZPackage request)
        {
            if (!IsServer()) return;
            string command = request.ReadString();
            string arg = request.ReadString();
            Vector3 from = request.ReadVector3();
            List<string> found = new List<string>(request.ReadString().Split(','));
            if (!IsAdmin(sender))
            {
                Answer(sender, "Only a server admin can ask the server where the stones are.", false, Vector3.zero);
                return;
            }
            Plugin.Log.LogInfo("Console command ssov_" + command + " from admin " + sender);
            switch (command)
            {
                case "info":
                    Answer(sender, string.Join("\n", InfoLines(from).ToArray()), false, Vector3.zero);
                    break;
                case "goto":
                    Vector3 target;
                    string line;
                    bool any = GotoTarget(arg, found, from, out target, out line);
                    Answer(sender, line, any, target);
                    break;
                case "placestones":
                    Answer(sender, "Looking for missing stones; the result follows here and in the server's log.", false, Vector3.zero);
                    ExistingWorlds.RunNow(text => Answer(sender, text, false, Vector3.zero));
                    break;
            }
        }

        // A player on the server's admin list.
        static bool IsAdmin(long sender)
        {
            ZNetPeer peer = ZNet.instance.GetPeer(sender);
            return peer != null && peer.m_rpc != null && peer.m_rpc.GetSocket() != null && ZNet.instance.IsAdmin(peer.m_rpc.GetSocket().GetHostName());
        }

        static void Answer(long to, string text, bool teleport, Vector3 target)
        {
            if (ZRoutedRpc.instance == null) return;
            ZPackage answer = new ZPackage();
            answer.Write(text);
            answer.Write(teleport);
            answer.Write(target);
            ZRoutedRpc.instance.InvokeRoutedRPC(to, AnswerRpc, answer);
        }

        static void OnAnswer(long sender, ZPackage answer)
        {
            if (pending == null || serverPeerId == null || ZRoutedRpc.instance == null || sender != ServerPeer()) return;
            string text = answer.ReadString();
            bool teleport = answer.ReadBool();
            Vector3 target = answer.ReadVector3();
            if (Console.instance != null)
                foreach (string line in text.Split('\n')) Console.instance.AddString(line);
            if (teleport && pending == "goto" && Player.m_localPlayer != null) TeleportNear(Player.m_localPlayer, target);
            if (pending != "placestones") pending = null; // placestones answers twice: started, then the result
        }

        // All standing stone location instances, or only those of one stone (on the server).
        internal static List<ZoneSystem.LocationInstance> Instances(Stone only)
        {
            List<ZoneSystem.LocationInstance> result = new List<ZoneSystem.LocationInstance>();
            foreach (ZoneSystem.LocationInstance instance in ZoneSystem.instance.GetLocationList())
            {
                if (instance.m_location == null) continue;
                Stone stone = Stone.ByLocation(instance.m_location.m_prefabName);
                if (stone != null && (only == null || only == stone)) result.Add(instance);
            }
            return result;
        }

        internal static float Distance(ZoneSystem.LocationInstance instance, Vector3 from)
        {
            Vector3 p = instance.m_position;
            return new Vector2(p.x - from.x, p.z - from.z).magnitude;
        }
    }
}
