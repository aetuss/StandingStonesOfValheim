using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace StandingStonesOfValheim
{
    // The rune altar: a cheap stone piece (Stone 20, Wood 10) that can be built once you have touched any
    // standing stone. Each stone you have found can be bound to it once, with an offering from that stone's
    // land; then you can choose any bound stone at the altar instead of travelling to it.
    static class RuneAltar
    {
        internal const string PrefabName = "SSoV_RuneAltar";
        internal const string Token = "$ssov_altar";

        static readonly string[] Bases = { "Vegvisir_Eikthyr", "Vegvisir_GDKing", "RuneStone_Meadows" };
        const float Height = 1.7f;

        // The altar is a small copy of the stone pillars' own vegvisir, its runes glowing pale blue: the
        // game's prefab cloned whole (what renders as a stone renders as the altar too), its own vegvisir
        // script taken off, made a building piece.
        internal static void Register()
        {
            GameObject go = null;
            string from = "";
            foreach (string name in Bases)
                if (PrefabManager.Instance.GetPrefab(name) != null) { go = PrefabManager.Instance.CreateClonedPrefab(PrefabName, name); from = name; break; }
            if (go == null)
            {
                Plugin.Log.LogWarning("No vegvisir or runestone to make the rune altar from; the altar is left out.");
                return;
            }
            for (int pass = 0; pass < 4; pass++)
            {
                bool removed = false;
                foreach (MonoBehaviour script in go.GetComponentsInChildren<MonoBehaviour>(true))
                    if (!(script is ZNetView)) { Object.DestroyImmediate(script); removed = true; }
                if (!removed) break;
            }
            foreach (Rigidbody body in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(body);
            ZNetView view = go.GetComponent<ZNetView>();
            if (view == null) view = go.AddComponent<ZNetView>();
            view.m_persistent = true;

            bool own = OwnModel(go);
            Bounds b = Bounds(go, go.transform);
            if (!own)
            {
                if (b.size.y > 0.01f) go.transform.localScale = Vector3.one * (Height / b.size.y);
                // The model's bottom middle on the piece's own point (the vegvisir's model may sit off its origin).
                foreach (Transform child in go.transform)
                    child.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
                b = Bounds(go, go.transform);
            }
            // (its foot goes on under the ground; the box doesn't)
            else b.SetMinMax(new Vector3(b.min.x, 0f, b.min.z), b.max);
            // The game's own layers stay as they are; a box on the piece layer lets the hammer and the
            // building system find it.
            GameObject box = new GameObject("SSoV_Hitbox");
            box.layer = LayerMask.NameToLayer("piece");
            box.transform.SetParent(go.transform, false);
            box.transform.localPosition = b.center;
            box.AddComponent<BoxCollider>().size = b.size;
            if (!own) StoneBuilder.Tint(go, new Color(0.65f, 0.8f, 1f));
            Plugin.Debug("Rune altar from " + (own ? "its own model" : from) + ": size " + Vector3.Scale(b.size, go.transform.localScale).ToString("F2") +
                ", renderers " + go.GetComponentsInChildren<Renderer>(true).Length);

            Piece piece = go.AddComponent<Piece>();
            piece.m_name = Token;
            piece.m_description = Token + "_desc";
            piece.m_icon = Runes.Icon(Rune.Ansuz, new Color(0.75f, 0.85f, 1f), "Altar");
            WearNTear wear = go.AddComponent<WearNTear>();
            // For what holds it up it counts as wood, as the game's furniture does: stone needs stone or the ground
            // under it, and the altar broke on every wooden floor.
            wear.m_materialType = WearNTear.MaterialType.Wood;
            wear.m_burnable = false; // (stone all the same: cinders and fire don't take to it)
            wear.m_health = 1500f;
            wear.m_noRoofWear = true;
            wear.m_noSupportWear = true;
            CopyEffects(piece, wear);
            go.AddComponent<RuneAltarPiece>();
            if (own) go.AddComponent<AltarBowls>();

            PieceConfig config = new PieceConfig();
            config.Name = Token;
            config.Description = Token + "_desc";
            config.PieceTable = "Hammer";
            config.Category = "Misc";
            config.Icon = piece.m_icon;
            config.Requirements = new[] { new RequirementConfig("Stone", 20, 0, true), new RequirementConfig("Wood", 10, 0, true) };
            PieceManager.Instance.AddPiece(new CustomPiece(go, false, config));
            Plugin.Debug("Registered the rune altar");
        }

        // The altar's own model in place of the vegvisir it's cloned from: the clone's meshes, lights, glow and
        // colliders go, ours goes in on the same layer. It stands on the same point, so altars already built stay
        // where they are. Its two bowls are filled by AltarBowls.
        static bool OwnModel(GameObject go)
        {
            Mesh mesh;
            Material material;
            if (!StoneModels.Altar(out mesh, out material)) return false;
            int layer = go.layer;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true)) { layer = r.gameObject.layer; break; }
            for (int i = go.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(go.transform.GetChild(i).gameObject);
            foreach (LODGroup group in go.GetComponents<LODGroup>()) Object.DestroyImmediate(group);
            foreach (Renderer r in go.GetComponents<Renderer>()) Object.DestroyImmediate(r);
            foreach (MeshFilter f in go.GetComponents<MeshFilter>()) Object.DestroyImmediate(f);
            foreach (Light l in go.GetComponents<Light>()) Object.DestroyImmediate(l);
            foreach (Collider c in go.GetComponents<Collider>()) Object.DestroyImmediate(c);
            go.transform.localScale = Vector3.one;
            GameObject model = new GameObject("SSoV_AltarModel");
            model.layer = layer;
            model.transform.SetParent(go.transform, false);
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = model.AddComponent<MeshRenderer>();
            if (material != null) renderer.sharedMaterial = material;
            return true;
        }

        // Bounds of the visible meshes in space's coordinates (switched-off parts left out).
        static Bounds Bounds(GameObject go, Transform space)
        {
            bool any = false;
            Bounds result = new Bounds();
            foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>(false))
            {
                if (filter.sharedMesh == null) continue;
                Bounds mb = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = space.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (!any) { result = new Bounds(p, Vector3.zero); any = true; }
                    else result.Encapsulate(p);
                }
            }
            return result;
        }
        // The sounds and dust of a vanilla stone piece when it is built, hit and broken.
        static void CopyEffects(Piece piece, WearNTear wear)
        {
            GameObject wall = PrefabManager.Instance.GetPrefab("stone_wall_1x1");
            if (wall == null) return;
            Piece wallPiece = wall.GetComponent<Piece>();
            WearNTear wallWear = wall.GetComponent<WearNTear>();
            if (wallPiece != null) piece.m_placeEffect = wallPiece.m_placeEffect;
            if (wallWear != null)
            {
                wear.m_destroyedEffect = wallWear.m_destroyedEffect;
                wear.m_hitEffect = wallWear.m_hitEffect;
            }
        }

        // The altar shows in the hammer once the character has touched a stone. (Once it's there, the game
        // remembers it; it can then always be built.)
        [HarmonyPatch(typeof(Player), "HaveRequirements", new[] { typeof(Piece), typeof(Player.RequirementMode) })]
        static class UnlockPatch
        {
            static void Postfix(Player __instance, Piece piece, Player.RequirementMode mode, ref bool __result)
            {
                if (__result && mode == Player.RequirementMode.IsKnown && piece != null && piece.m_name == Token && StoneData.Found(__instance).Count == 0) __result = false;
            }
        }
    }

    // Using the altar opens the list of stones you have found.
    class RuneAltarPiece : MonoBehaviour, Hoverable, Interactable
    {
        public string GetHoverName()
        {
            return Localization.instance.Localize(RuneAltar.Token);
        }

        // Asked every frame while looked at: made once a second (the key's name can change with the gamepad).
        static string hoverText;
        static float hoverUntil;

        public string GetHoverText()
        {
            if (hoverText == null || Time.time >= hoverUntil)
            {
                hoverText = Localization.instance.Localize(RuneAltar.Token + "\n[<color=yellow><b>$KEY_Use</b></color>] $ssov_altar_open");
                hoverUntil = Time.time + 1f;
            }
            return hoverText;
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold) return false;
            Player player = user as Player;
            if (player == null || player != Player.m_localPlayer) return false;
            if (!PrivateArea.CheckAccess(transform.position, 0f, true, false)) return true;
            AltarPanel.Open(player, transform.position);
            Effects.Moment("read", transform.position);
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
    }

    // The altar's window: one row per stone the character has found, with its offering and a button to
    // bind it, or to choose it once it is bound. Stones not found yet never show.
    static class AltarPanel
    {
        static GameObject panel;
        static Vector3 altarAt;
        static float openedAt;
        static string status = ""; // what the last button did (or why it couldn't), shown above Close
        static Color statusColor = Color.white;
        const float RowHeight = 42f;
        const float Width = 900f;

        internal static bool IsOpen { get { return panel != null; } }

        internal static void Open(Player player, Vector3 at)
        {
            altarAt = at;
            openedAt = Time.time;
            padRow = 0;
            status = "";
            Build(player);
        }

        static bool blocking; // input is blocked for the window (kept apart: the window can vanish on its own)

        internal static void Close()
        {
            if (panel != null) Object.Destroy(panel);
            panel = null;
            if (blocking) GUIManager.BlockInput(false);
            blocking = false;
        }

        internal static void Tick()
        {
            // The window went with its scene (logout while it was open): give the input back.
            if (panel == null)
            {
                if (blocking) Close();
                return;
            }
            Player player = Player.m_localPlayer;
            bool settled = Time.time - openedAt > 0.3f; // not the press that opened it
            // A gamepad closes it with B (back) or Start (menu), like the game's own windows; not with its use
            // button, which may be the one that presses the window's buttons.
            if (player == null || player.IsDead() || Vector3.Distance(player.transform.position, altarAt) > 6f || Input.GetKeyDown(KeyCode.Escape) ||
                (settled && (ZInput.GetButtonDown("Use") || ZInput.GetButtonDown("JoyButtonB") || ZInput.GetButtonDown("JoyMenu"))))
            {
                Close();
                return;
            }
            // Not in the first moments: the press that opened the window mustn't also press a button (Bind
            // takes the offering).
            if (settled) SelectForPad();
        }

        // On a gamepad a button must be selected to move between them (the stick or the d-pad) and press one
        // (A): if none is, the first one shown from the row last pressed on (so after a press that hides its
        // button the selection stays there, not back at the top).
        static int padRow;

        static void SelectForPad()
        {
            UnityEngine.EventSystems.EventSystem events = UnityEngine.EventSystems.EventSystem.current;
            if (events == null || !ZInput.IsGamepadActive()) return;
            GameObject selected = events.currentSelectedGameObject;
            if (selected != null && selected.activeInHierarchy && selected.transform.IsChildOf(panel.transform)) return;
            for (int n = 0; n < rows.Count; n++)
            {
                Row row = rows[(padRow + n) % rows.Count];
                if (row.Button.activeSelf) { events.SetSelectedGameObject(row.Button); return; }
                if (row.Button2.activeSelf) { events.SetSelectedGameObject(row.Button2); return; }
            }
            if (closeButton != null) events.SetSelectedGameObject(closeButton);
        }

        // One stone's row: its info text and its button, updated in place after a click (building the
        // window again would make every button flash as the new ones fade in).
        class Row
        {
            internal Stone Stone;
            internal Text Info;
            internal GameObject Button;   // Bind, Choose, or "Slot 1"
            internal Text ButtonLabel;
            internal GameObject Button2;  // "Slot 2" (once the second slot is open)
            internal Text ButtonLabel2;
        }

        static readonly List<Row> rows = new List<Row>();
        static Text statusText;
        static Text slotText;
        static GameObject closeButton;

        static void Build(Player player)
        {
            if (panel != null) return;
            GUIManager gui = GUIManager.Instance;
            if (gui == null || GUIManager.CustomGUIFront == null) return;

            List<Stone> found = new List<Stone>();
            foreach (Stone stone in Stone.All)
                if (StoneData.HasFound(player, stone.Id)) found.Add(stone);
            float top = SecondSlot.Enabled ? -152f : -130f;
            float height = -top + 85f + Mathf.Max(1, found.Count) * RowHeight;
            Vector2 middle = new Vector2(0.5f, 0.5f);
            panel = gui.CreateWoodpanel(GUIManager.CustomGUIFront.transform, middle, middle, Vector2.zero, Width, height, false);
            rows.Clear();

            Text(Localization.instance.Localize(RuneAltar.Token), 0f, -38f, Width - 60f, 30, gui.AveriaSerifBold, TextAnchor.MiddleCenter, new Color(1f, 0.82f, 0.45f));
            Text(Texts.Get("ssov_altar_help"), 0f, -82f, Width - 80f, 16, gui.AveriaSerif, TextAnchor.MiddleCenter, Color.white);
            slotText = SecondSlot.Enabled ? Text("", 0f, -108f, Width - 80f, 15, gui.AveriaSerif, TextAnchor.MiddleCenter, new Color(0.85f, 0.85f, 1f)) : null;

            if (found.Count == 0) Text(Texts.Get("ssov_altar_empty"), 0f, top, Width - 80f, 18, gui.AveriaSerif, TextAnchor.MiddleCenter, Color.white);
            for (int i = 0; i < found.Count; i++)
            {
                Row row = new Row();
                row.Stone = found[i];
                float y = top - i * RowHeight;
                Icon(row.Stone, -Width / 2f + 45f, y);
                // The name, and under it (small, softer) the stone's kind.
                Text(Localization.instance.Localize(row.Stone.NameToken), -Width / 2f + 75f + 130f, y + 8f, 260f, 18, gui.AveriaSerifBold, TextAnchor.MiddleLeft,
                    Color.Lerp(row.Stone.Glow, Color.white, 0.55f));
                string kind = Texts.Get("ssov_kind_" + row.Stone.Kind.ToString().ToLowerInvariant());
                if (kind.IndexOf(':') > 0) kind = kind.Substring(0, kind.IndexOf(':')); // "Güç taşı", not its whole note
                Text(kind, -Width / 2f + 75f + 130f, y - 11f, 260f, 13, gui.AveriaSerif, TextAnchor.MiddleLeft,
                    Color.Lerp(row.Stone.Glow, Color.white, 0.75f) * new Color(1f, 1f, 1f, 0.8f));
                row.Info = Text("", 10f, y, 300f, 15, gui.AveriaSerif, TextAnchor.MiddleLeft, Color.white);
                Row target = row;
                row.Button = Button("", Width / 2f - 80f, y, () => Clicked(target, 1));
                row.ButtonLabel = row.Button.GetComponentInChildren<Text>();
                row.Button2 = Button("", Width / 2f - 220f, y, () => Clicked(target, 2));
                row.ButtonLabel2 = row.Button2.GetComponentInChildren<Text>();
                rows.Add(row);
            }
            // The game's own messages would show behind this window, so they show here instead.
            statusText = Text("", 0f, -height + 88f, Width - 80f, 17, gui.AveriaSerifBold, TextAnchor.MiddleCenter, Color.white);
            closeButton = Button(Texts.Get("ssov_altar_close"), 0f, -height + 40f, Close);
            Refresh(player);
            GUIManager.BlockInput(true);
            blocking = true;
        }

        static void Clicked(Row row, int slot)
        {
            Player player = Player.m_localPlayer;
            if (player == null || panel == null || !Trials.IsAwake(player, row.Stone) || SecondSlot.JustChanged(row.Stone)) return;
            padRow = Mathf.Max(0, rows.IndexOf(row));
            string text;
            // The button of the slot it's in (or, of a stone chosen but not bound, the one beside Bind) lets go of it.
            bool bound = StoneData.HasBound(player, row.Stone.Id), chosen = StoneData.IsActive(player, row.Stone.Id);
            if (chosen && (bound ? StoneData.IsActive1(player, row.Stone.Id) == (slot == 1) : slot == 2))
            {
                if (SecondSlot.LetGo(player, row.Stone, out text)) Tell(text, Color.white);
            }
            else if (bound)
            {
                bool done = SecondSlot.Put(player, row.Stone, slot, out text);
                Tell(text, done ? Color.Lerp(row.Stone.Glow, Color.white, 0.55f) : new Color(1f, 0.55f, 0.45f));
                if (done) Effects.Moment("choose", player.transform.position); // indoors: the calm one, not the god's
            }
            else
            {
                Bind(player, row.Stone);
                SecondSlot.Check(player);
            }
            Refresh(player);
        }

        // Each row: a sleeping stone shows its trial; an awake one its offering (and Bind), a bound one where
        // it's chosen and its buttons (Choose; Slot 1 / Slot 2 once the second slot is open; Let go where it is).
        static void Refresh(Player player)
        {
            Stone first = StoneData.Active(player);
            bool two = SecondSlot.Counts(player);
            Stone second = two ? StoneData.Active2(player) : null;
            foreach (Row row in rows)
            {
                Stone stone = row.Stone;
                bool awake = Trials.IsAwake(player, stone);
                bool bound = StoneData.HasBound(player, stone.Id);
                bool button1 = false, button2 = false;
                string label1 = "", label2 = Texts.Get("ssov_altar_slot2"), info, letGo = Texts.Get("ssov_altar_let_go");
                if (!awake) info = Trials.Line(player, stone, true);
                else if (!bound)
                {
                    info = Texts.Get("ssov_altar_offering", OfferingText(stone));
                    button1 = true;
                    label1 = Texts.Get("ssov_altar_bind");
                    button2 = stone == first || stone == second;
                    label2 = letGo;
                }
                else if (!two)
                {
                    info = stone == first ? Texts.Get("ssov_altar_chosen") : "";
                    button1 = true;
                    label1 = stone == first ? letGo : Texts.Get("ssov_altar_choose");
                }
                else
                {
                    info = stone == first ? Texts.Get("ssov_altar_in_slot1") : stone == second ? Texts.Get("ssov_altar_in_slot2") : "";
                    button1 = true;
                    button2 = !(stone == first && second == null);
                    label1 = stone == first ? letGo : Texts.Get("ssov_altar_slot1");
                    if (stone == second) label2 = letGo;
                }
                row.Info.text = info;
                // A trial's text is long: it gets the row's whole middle when there's no button.
                RectTransform rect = row.Info.GetComponent<RectTransform>();
                rect.anchoredPosition = new Vector2(awake ? 10f : 100f, rect.anchoredPosition.y);
                rect.sizeDelta = new Vector2(awake ? 300f : 500f, rect.sizeDelta.y);
                // Slot 1 left of Slot 2; a lone Bind or Choose button stays at the right edge.
                bool slots = two && awake && bound;
                RectTransform rect1 = row.Button.GetComponent<RectTransform>(), rect2 = row.Button2.GetComponent<RectTransform>();
                rect1.anchoredPosition = new Vector2(slots ? Width / 2f - 220f : Width / 2f - 80f, rect1.anchoredPosition.y);
                rect2.anchoredPosition = new Vector2(slots ? Width / 2f - 80f : Width / 2f - 220f, rect2.anchoredPosition.y);
                row.Button.SetActive(button1);
                row.Button2.SetActive(button2);
                if (row.ButtonLabel != null) row.ButtonLabel.text = label1;
                if (row.ButtonLabel2 != null) row.ButtonLabel2.text = label2;
            }
            if (slotText != null) slotText.text = SecondSlot.StatusText(player);
            if (statusText != null)
            {
                statusText.text = status;
                statusText.color = statusColor;
            }
        }

        static Text Text(string text, float x, float y, float width, int size, Font font, TextAnchor anchor, Color color)
        {
            Vector2 top = new Vector2(0.5f, 1f);
            GameObject go = GUIManager.Instance.CreateText(text, panel.transform, top, top, new Vector2(x, y), font, size, color, true, Color.black, width, RowHeight, false);
            Text label = go.GetComponent<Text>();
            if (label != null) label.alignment = anchor;
            return label;
        }
        static void Icon(Stone stone, float x, float y)
        {
            GameObject go = new GameObject("icon", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(panel.transform, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(34f, 34f);
            go.GetComponent<Image>().sprite = Runes.Icon(stone);
        }

        static GameObject Button(string text, float x, float y, UnityEngine.Events.UnityAction onClick)
        {
            Vector2 top = new Vector2(0.5f, 1f);
            GameObject go = GUIManager.Instance.CreateButton(text, panel.transform, top, top, new Vector2(x, y), 130f, 34f);
            Button button = go.GetComponent<Button>();
            // A clicked button would stay "selected" and lit; let go of it (not on a gamepad, which moves by
            // the selection).
            button.onClick.AddListener(() => { if (UnityEngine.EventSystems.EventSystem.current != null && !ZInput.IsGamepadActive()) UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null); });
            button.onClick.AddListener(onClick);
            return go;
        }

        internal static string OfferingText(Stone stone)
        {
            List<string> parts = new List<string>();
            foreach (Offering offering in stone.Offerings)
            {
                ItemDrop item = ItemOf(offering);
                parts.Add(Texts.Amount(offering.Amount, item != null ? item.m_itemData.m_shared.m_name : offering.Item));
            }
            return string.Join(", ", parts.ToArray());
        }

        static ItemDrop ItemOf(Offering offering)
        {
            GameObject prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(offering.Item) : null;
            return prefab != null ? prefab.GetComponent<ItemDrop>() : null;
        }

        // Takes the offering from the inventory (none needed in no-cost mode) and binds the stone.
        static void Bind(Player player, Stone stone)
        {
            Inventory inventory = player.GetInventory();
            bool free = player.NoCostCheat();
            foreach (Offering offering in stone.Offerings)
            {
                if (free) continue;
                ItemDrop item = ItemOf(offering);
                // An item the game doesn't know (renamed in a game update) can't be offered: no free binding.
                if (item == null) Plugin.Log.LogWarning("The rune altar's offering " + offering.Item + " for " + stone.Id + " isn't an item in this version of the game.");
                if (item == null || inventory.CountItems(item.m_itemData.m_shared.m_name, -1, false) < offering.Amount)
                {
                    Tell(Texts.Get("ssov_altar_missing", OfferingText(stone)), new Color(1f, 0.55f, 0.45f));
                    return;
                }
            }
            if (!free)
                foreach (Offering offering in stone.Offerings)
                {
                    ItemDrop item = ItemOf(offering);
                    if (item != null) inventory.RemoveItem(item.m_itemData.m_shared.m_name, offering.Amount, -1, false);
                }
            StoneData.AddBound(player, stone.Id);
            Tell(Texts.Get("ssov_altar_bound", stone.NameToken), Color.Lerp(stone.Glow, Color.white, 0.55f));
            Effects.Moment("bind", altarAt);
        }

        static void Tell(string text, Color color)
        {
            status = text;
            statusColor = color;
        }
    }
}
