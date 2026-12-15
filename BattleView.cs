using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SilverpineRpgCombat;

internal sealed class BattleView : MonoBehaviour
{
    private static readonly Color Ink = new(.055f, .085f, .10f), Panel = new(.10f, .16f, .17f),
        Pine = new(.16f, .25f, .24f), Active = new(.24f, .38f, .32f), Gold = new(.98f, .84f, .57f),
        Paper = new(.92f, .93f, .86f), Muted = new(.68f, .76f, .73f);
    private RectTransform canvas, page;
    private readonly List<Image> images = new();
    private readonly List<TextMeshProUGUI> labels = new();
    private readonly List<Button> buttons = new();
    private int imageCount, labelCount, buttonCount, siblingIndex;
    private Sprite scenery, floor;
    private bool fieldLoaded;
    private int screenWidth, screenHeight;
    private CombatHost host;
    private CombatHost Host => host ? host : host = GetComponent<CombatHost>();
    private Battle Fight => Host.Battle;
    private Fighter actor;
    private int partyPage, enemyPage, pickerPage, residentPage;
    private Move chosen;
    private Item supply;
    private NeuralNPC resident;
    private Profession preview;
    private enum Step { Orders, Skills, Supplies, Target }
    private Step step;
    private RectTransform moving;
    private Vector2 home;
    private float since;
    private bool towardRight;
    private readonly BattleArt art = new();
    private static string HeroName => string.IsNullOrWhiteSpace(Player.Instance.playerName) ? "Player" : Player.Instance.playerName;

    internal void Release()
    {
        if (canvas) { canvas.gameObject.SetActive(false); Destroy(canvas.gameObject); }
        canvas = page = moving = null; actor = null; resident = null; preview = null;
        images.Clear(); labels.Clear(); buttons.Clear();
        fieldLoaded = false; floor = scenery = null; supply = null;
        screenWidth = screenHeight = 0;
        art.Clear();
        partyPage = enemyPage = residentPage = pickerPage = 0; step = Step.Orders;
    }
    private void Update()
    {
        if (!canvas) return;
        if (page && (screenWidth != Screen.width || screenHeight != Screen.height))
        {
            screenWidth = Screen.width; screenHeight = Screen.height;
            page.localScale = Vector3.one * Math.Max(.1f, Math.Min(screenWidth / 1100f, screenHeight / 650f));
        }
        if (moving)
        {
            float t = Mathf.Clamp01((Time.unscaledTime - since) / .38f);
            moving.anchoredPosition = home + new Vector2(towardRight ? 42 : -42, 7) * Mathf.Sin(t * Mathf.PI);
            if (t >= 1) moving = null;
        }
    }
    private void Surface()
    {
        moving = null;
        imageCount = labelCount = buttonCount = siblingIndex = 0;
        if (page) return;
        if (!canvas)
        {
            canvas = new GameObject("RPG combat", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<RectTransform>();
            var c = canvas.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 32000; c.pixelPerfect = true;
            var mask = new GameObject("Backdrop", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            mask.SetParent(canvas, false); mask.anchorMin = Vector2.zero; mask.anchorMax = Vector2.one; mask.sizeDelta = Vector2.zero;
            mask.GetComponent<Image>().color = Ink;
        }
        page = new GameObject("Battle panel", typeof(RectTransform)).GetComponent<RectTransform>();
        page.SetParent(canvas, false); page.anchorMin = page.anchorMax = page.pivot = new Vector2(.5f, .5f);
        page.sizeDelta = new Vector2(1100, 650);
        Update();
    }
    // Reuse the encounter's controls across orders and animation frames. Preserve draw
    // order when a menu changes shape, and hide only the unused tail of each list.
    private T Control<T>(List<T> pool, ref int used, string name, float x, float y, float w, float h) where T : Component
    {
        if (used == pool.Count)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(page, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            pool.Add(go.AddComponent<T>());
        }
        var control = pool[used++];
        var r = (RectTransform)control.transform;
        if (!control.gameObject.activeSelf) control.gameObject.SetActive(true);
        if (r.GetSiblingIndex() != siblingIndex) r.SetSiblingIndex(siblingIndex);
        siblingIndex++;
        if (typeof(T) != typeof(TextMeshProUGUI)) control.name = name;
        r.pivot = new Vector2(0, 1); r.localScale = Vector3.one;
        r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
        return control;
    }
    private static void HideUnused<T>(List<T> pool, int used) where T : Component
    {
        for (int i = used; i < pool.Count && pool[i].gameObject.activeSelf; i++)
        {
            if (pool[i] is Button button) button.onClick.RemoveAllListeners();
            pool[i].gameObject.SetActive(false);
        }
    }
    private void FinishDraw()
    {
        HideUnused(images, imageCount);
        HideUnused(labels, labelCount);
        HideUnused(buttons, buttonCount);
    }
    private Image Box(string name, float x, float y, float w, float h, Color color)
    {
        var im = Control(images, ref imageCount, name, x, y, w, h);
        im.sprite = null; im.type = Image.Type.Simple; im.preserveAspect = false;
        im.color = color; im.raycastTarget = false;
        return im;
    }
    private TextMeshProUGUI Label(string value, float x, float y, float w, float h, int size, Color color, bool center = false)
    {
        var t = Control(labels, ref labelCount, "Text", x, y, w, h);
        t.text = value; t.richText = false; t.color = color; t.fontSize = size;
        t.enableAutoSizing = true; t.fontSizeMin = Math.Min(13, size); t.fontSizeMax = size;
        t.alignment = center ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
        t.overflowMode = TextOverflowModes.Ellipsis; t.raycastTarget = false; return t;
    }
    private void Button(string name, float x, float y, float w, float h, Action click, bool enabled = true, bool selected = false)
    {
        var b = Control(buttons, ref buttonCount, name, x, y, w, h);
        if (!b.targetGraphic) b.targetGraphic = b.gameObject.AddComponent<Image>();
        b.targetGraphic.color = selected ? Active : Pine;
        b.interactable = enabled;
        b.onClick.RemoveAllListeners();
        b.onClick.AddListener(() => click()); Label(name, x + 5, y + 1, w - 10, h - 2, 18, enabled ? Paper : Muted, true);
    }
    private void Grid<T>(IList<T> options, Func<T, string> label, Action<T> click, float x, float y, float width, int cols, int rows,
        Func<T, bool> enabled = null)
    {
        int size = cols * rows, max = Math.Max(0, (options.Count - 1) / size);
        pickerPage = Mathf.Clamp(pickerPage, 0, max);
        for (int k = 0; k < size && pickerPage * size + k < options.Count; k++)
        {
            var opt = options[pickerPage * size + k];
            Button(label(opt), x + k % cols * width, y + k / cols * 44, width - 6, 39, () => click(opt), enabled?.Invoke(opt) ?? true);
        }
        if (max > 0)
        {
            Button("‹", x, y + rows * 44, 48, 30, () => { pickerPage--; Draw(); }, pickerPage > 0);
            Label((pickerPage + 1) + " / " + (max + 1), x + 50, y + rows * 44, 90, 30, 15, Muted, true);
            Button("›", x + 142, y + rows * 44, 48, 30, () => { pickerPage++; Draw(); }, pickerPage < max);
        }
    }
    private void Draw()
    {
        if (Host.Settings) DrawSettings();
        else if (Host.Result) Outcome();
        else if (Host.Playing) Resolution();
        else Planning(false);
    }
    private enum SettingsPage { Home, Professions, Orders, Defeat }
    private SettingsPage settingsPage;

    internal void Settings(NeuralNPC npc) => OpenPage(npc ? SettingsPage.Orders : SettingsPage.Home, npc);

    private void OpenPage(SettingsPage next, NeuralNPC npc = null)
    {
        settingsPage = next; resident = npc; preview = null; residentPage = pickerPage = 0;
        DrawSettings();
    }
    internal bool TryBack()
    {
        if (settingsPage == SettingsPage.Home) return false;
        OpenPage(SettingsPage.Home); return true;
    }
    private void DrawSettings()
    {
        Surface();
        DrawSettingsContents();
        FinishDraw();
    }
    private void DrawSettingsContents()
    {
        string title = settingsPage switch {
            SettingsPage.Professions => "Professions", SettingsPage.Orders => "Battle orders",
            SettingsPage.Defeat => "Defeat settings", _ => "RPG Combat"
        };
        Label(title, 24, 12, 650, 58, 38, Gold);
        if (settingsPage != SettingsPage.Home) Button("Back", 820, 20, 122, 38, () => TryBack());
        Button("Close", 953, 20, 122, 38, Host.Close);
        if (settingsPage == SettingsPage.Home)
        {
            Button("Professions", 30, 100, 320, 56, () => OpenPage(SettingsPage.Professions));
            Button("Defeat settings", 30, 168, 320, 56, () => OpenPage(SettingsPage.Defeat));
            if (Plugin.BindCompanion != null) Button("Battle orders", 30, 236, 320, 56, () => OpenPage(SettingsPage.Orders));
            return;
        }
        if (settingsPage == SettingsPage.Defeat)
        {
            Label("When the whole party falls", 30, 95, 600, 44, 24, Paper);
            var data = Campaign.Current;
            Button("Return to Silverpine", 30, 163, 312, 56, () => { data.ReloadOnDefeat = false; DrawSettings(); }, true, !data.ReloadOnDefeat);
            Button("Reload last save", 355, 163, 312, 56, () => { data.ReloadOnDefeat = true; DrawSettings(); }, true, data.ReloadOnDefeat);
            return;
        }
        bool orders = settingsPage == SettingsPage.Orders;
        var people = new List<NeuralNPC>();
        if (!orders) people.Add(null);
        if (NeuralNPC.neuralNPCs != null)
            people.AddRange(NeuralNPC.neuralNPCs.Values.Where(n => n && n.isActiveAndEnabled &&
                (Plugin.Recruited(n) || (!orders && !string.IsNullOrWhiteSpace(n.GetComponent<CustomNPCHandler>()?.customContentName))))
                .Distinct().OrderByDescending(Plugin.Recruited).ThenBy(n => n.GetFinalName()));
        residentPage = Mathf.Clamp(residentPage, 0, Math.Max(0, (people.Count - 1) / 9));
        if (!people.Contains(resident)) { resident = people.FirstOrDefault(); preview = null; }
        if (orders && !resident)
        {
            Label("Recruit a companion to give battle orders.", 30, 96, 800, 50, 24, Paper); return;
        }
        Box("Roster", 24, 85, 260, 538, Panel);
        for (int i = 0; i < 9 && i + residentPage * 9 < people.Count; i++)
        {
            var n = people[i + residentPage * 9];
            Button(n ? n.GetFinalName() : HeroName, 36, 100 + i * 44, 236, 38, () =>
            {
                resident = n; preview = null; pickerPage = 0; DrawSettings();
            }, true, n == resident);
        }
        if (people.Count > 9)
        {
            Button("Previous", 36, 512, 112, 35, () => { residentPage--; DrawSettings(); }, residentPage > 0);
            Button("Next", 155, 512, 116, 35, () => { residentPage++; DrawSettings(); }, (residentPage + 1) * 9 < people.Count);
        }
        var t = Campaign.Current.For(resident);
        Label((resident ? resident.GetFinalName() : HeroName) + "   /   " + t.Active + (orders ? "" : "     MP " + t.CurrentMana(t.Job.ManaAt(t.Level(t.Active))) + "/" + t.Job.ManaAt(t.Level(t.Active))), 306, 78, 764, 38, 25, Paper);
        if (orders)
        {
            var active = Campaign.Current.ActiveCompanions();
            bool full = active.Count >= Campaign.CompanionSlots;
            Label("Companion slots   " + active.Count + " / " + Campaign.CompanionSlots, 308, 110, 600, 34, 19, Muted);
            Button(t.Automatic ? "Standing order" : "Direct commands", 308, 150, 220, 46, () => { t.Automatic = !t.Automatic; DrawSettings(); });
            Button(t.BackRow ? "Back row" : "Front row", 538, 150, 180, 46, () => { t.BackRow = !t.BackRow; DrawSettings(); });
            Button(t.Reserve ? "Add to lineup" : "Move to reserve", 308, 210, 220, 46, () =>
            {
                if (!t.Reserve || Campaign.Current.ActiveCompanions().Count < Campaign.CompanionSlots) t.Reserve = !t.Reserve;
                DrawSettings();
            }, !t.Reserve || !full);
            Button(t.AutoSupplies ? "Auto supplies on" : "Auto supplies off", 538, 210, 210, 46, () => { t.AutoSupplies = !t.AutoSupplies; DrawSettings(); });
            if (t.Reserve && full)
                Label("Move an active companion to reserve to open a slot.", 308, 267, 730, 42, 19, Muted);
            return;
        }
        bool fixedJob = resident && !resident.GetComponent<CustomNPCHandler>() && Profession.ForResident(resident.npcName) != null;
        Grid(fixedJob ? new[] { t.Job } : Profession.All, j => j.Name + "  " + t.Level(j.Name),
            j => { preview = j; DrawSettings(); }, 307, 119, 191, 4, 4);
        var p = preview ?? t.Job;
        int level = t.Level(p.Name);
        string progress = level == Training.MaxLevel ? "Mastered" : t.Experience(p.Name) + " / " + Training.Threshold(level + 1) + " XP";
        Label(p.Name + "   Lv. " + level + "     " + progress, 307, 299, 764, 42, 24, Gold);
        Label(p.Growth.Preview(level) + "     ·     At Lv. 25: " + p.Growth.Preview(25), 307, 337, 768, 34, 16, Muted);
        int row = 0;
        foreach (var skill in p.Progression())
        {
            float y = 374 + row++ * 39;
            Label("Lv. " + skill.level + "    " + Techniques.Name(skill.move), 307, y, 224, 39, 18, level >= skill.level ? Paper : Muted);
            Label(SkillCost.For(skill.move).Label, 535, y, 105, 39, 16, Gold);
            Label(skill.description, 643, y, 425, 39, 17, Muted);
        }
        if (!fixedJob) Button(t.Active == p.Name ? "Active profession" : "Choose profession", 307, 578, 245, 40,
            () => { t.Active = p.Name; DrawSettings(); }, t.Active != p.Name);
    }
    private void Field()
    {
        Surface();
        var map = DungeonGenerationManager.Instance.GetCurrentPlayerWorldTile();
        string location = map.IsDungeonInstance() ? map.GetDisplayName() : map.name;
        if (string.IsNullOrWhiteSpace(location)) location = map.GetDisplayName();
        Label(location, 26, 10, 465, 45, 28, Paper); Label("Round " + Fight.Round, 849, 10, 218, 45, 24, Gold, true);
        bool dungeon = map.IsDungeonInstance();
        Box("Battlefield", 24, 63, 1052, 253, dungeon ? new Color(.10f, .13f, .17f) : new Color(.23f, .32f, .33f));
        var prefix = dungeon ? (map.generator is FrozenFortressTileGenerator ? "prefab_wall_icy_bricks" : "prefab_wall_stone") :
            (map.spriteName == "swamp" ? "prefab_tree_swamp" : "prefab_tree_pine");
        if (!fieldLoaded)
        {
            scenery = Resources.Load<GameObject>("Prefabs/" + prefix)?.GetComponentInChildren<SpriteRenderer>()?.sprite;
            var pos = Player.Instance.transform.GetVector2IntPosition();
            floor = Turfs.GetTurfGameObjects(pos)?.Where(go => go && (go.name.IndexOf("floor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                go.name.IndexOf("tile_", StringComparison.OrdinalIgnoreCase) >= 0)).Select(go => go.GetSpriteRendererExtended()?.sprite).FirstOrDefault(s => s);
            fieldLoaded = true;
        }
        if (scenery)
        {
            int stride = dungeon ? 70 : 53;
            for (int n = 0; n < (1052 - 76) / stride + 1; n++)
            {
                float height = dungeon ? 64 : 49 + ((n * 19) % 35);
                var silhouette = Box("Scenery", 24 + n * stride, 152 - height, 76, height, dungeon ? new Color(.42f, .46f, .55f) : new Color(.28f, .36f, .36f));
                silhouette.sprite = scenery; silhouette.preserveAspect = !dungeon;
            }
        }
        if (floor)
        {
            var ground = Box("Ground", 24, 145, 1052, 171, new Color(.53f, .59f, .54f)); ground.sprite = floor; ground.type = Image.Type.Tiled;
        }
        Team(Fight.Foes, true, ref enemyPage); Team(Fight.Allies, false, ref partyPage);
        Box("Command panel", 24, 328, 1052, 302, Panel);
    }
    private void Team(List<Fighter> team, bool foes, ref int groupPage)
    {
        int max = Math.Max(0, (team.Count - 1) / 4); groupPage = Mathf.Clamp(groupPage, 0, max);
        for (int k = 0; k < 4 && groupPage * 4 + k < team.Count; k++)
        {
            var f = team[groupPage * 4 + k];
            int count = Math.Min(4, team.Count - groupPage * 4);
            float x = (foes ? 254 : 790) + (k - (count - 1) * .5f) * 119 - 58 + (foes ? 0 : f.Training.BackRow ? 14 : 0);
            float y = 100 + (k % 2) * 19;
            var frame = art.Get(f.Art);
            float width = 92, height = 92;
            if (frame)
            {
                float zoom = Math.Min(108 / frame.rect.width, 96 / frame.rect.height);
                width = frame.rect.width * zoom; height = frame.rect.height * zoom;
            }
            var sprite = Box(f.Name, x + 58 - width / 2, y + 99 - height, width, height, f.Alive ? Color.white : new Color(.45f, .45f, .45f));
            sprite.sprite = frame; if (!frame) sprite.color = Color.clear;
            if (f.Flip) { sprite.rectTransform.pivot = new Vector2(.5f, 1); sprite.rectTransform.anchoredPosition += new Vector2(width / 2, 0); sprite.transform.localScale = new Vector3(-1, 1, 1); }
            if (Fight.Resolving && f == Fight.Acting)
            { moving = sprite.rectTransform; home = moving.anchoredPosition; since = Time.unscaledTime; towardRight = foes; }
            var caption = (f.Alive ? "" : "↓ ") + f.Name;
            Box("Vitals", x - 1, y + 101, 120, foes ? 82 : 79, new Color(.055f, .085f, .10f, .88f));
            Label(caption, x - 5, y + 99, 128, 25, 17, f == actor ? Gold : Paper, true);
            Label("Lv. " + f.Level + "   " + f.HP + "/" + f.MaxHP, x - 5, y + 125, 128, 22, 15, Paper, true);
            Box("Health", x + 7, y + 149, 97, 5, Ink);
            Box("Remaining health", x + 7, y + 149, 97 * f.HP / (float)f.MaxHP, 5, foes ? new Color(.84f, .47f, .38f) : new Color(.51f, .80f, .59f));
            if (!foes) Label("MP " + f.Mana + "   SP " + f.Stamina, x - 2, y + 155, 122, 23, 15, Muted, true);
            if (foes && f.Alive && f.Intent != null) Label(Battle.IntentText(f), x - 8, y + 156, 137, 31, 14, Gold, true);
        }
        if (max > 0) Button("Next group", foes ? 32 : 947, 68, 116, 24, () => { if (foes) enemyPage = (enemyPage + 1) % (max + 1); else partyPage = (partyPage + 1) % (max + 1); Draw(); });
    }
    internal void Planning(bool fresh = true)
    {
        if (fresh) { actor = Fight.Allies.FirstOrDefault(f => f.Alive && !Fight.Orders.ContainsKey(f)) ?? Fight.Allies.First(f => f.Alive); step = Step.Orders; pickerPage = 0; }
        Field();
        var live = Fight.Allies.Where(f => f.Alive).ToList();
        int index = live.IndexOf(actor);
        Button("‹", 38, 344, 43, 37, () => { actor = live[(index + live.Count - 1) % live.Count]; step = Step.Orders; pickerPage = 0; Planning(false); });
        Label(actor.Name + "  •  " + actor.Training.Active, 88, 338, 370, 47, 24, Gold);
        Button("›", 459, 344, 43, 37, () => { actor = live[(index + 1) % live.Count]; step = Step.Orders; pickerPage = 0; Planning(false); });
        Label("Mana " + actor.Mana + "/" + actor.MaxMana + "     Stamina " + actor.Stamina + "/" + actor.MaxStamina, 523, 339, 381, 45, 20, Paper);
        if (step != Step.Orders) Button("Back", 922, 344, 130, 37, () => { step = Step.Orders; pickerPage = 0; Planning(false); });
        if (step == Step.Orders)
        {
            Button("Attack", 39, 402, 149, 47, () => Pick(Move.Attack)); Button("Skills", 196, 402, 149, 47, () => { step = Step.Skills; pickerPage = 0; Planning(false); });
            Button("Guard", 354, 402, 149, 47, () => Pick(Move.Guard)); Button("Item", 512, 402, 149, 47, () => Pick(Move.UseItem), Fight.Items(actor, Move.UseItem).Any());
            Button("Help Up", 671, 402, 148, 47, () => Pick(Move.HelpUp), Fight.Targets(actor, Move.HelpUp).Any());
            Label(string.Join("     •     ", Fight.Allies.Where(f => f.Alive).Select(f => f.Name + "   " + (Fight.Orders.TryGetValue(f, out var o) ?
                Techniques.Name(o.Move) + " → " + o.Target?.Name : "Choose action"))), 40, 463, 1008, 64, 18, Paper);
            Label("Guard restores 4 MP and 10 SP.", 41, 521, 760, 32, 17, Muted);
            Button("Escape", 39, 561, 144, 44, Host.Escape);
            if (Plugin.Surrender != null) Button("Surrender", 190, 561, 150, 44, Host.YieldEncounter);
            Button("Fight", 836, 548, 212, 60, Host.Commit, live.All(Fight.Orders.ContainsKey), true);
        }
        else if (step == Step.Skills)
        {
            var moves = actor.Moves().Where(m => m is not (Move.Attack or Move.Guard or Move.UseItem or Move.HelpUp)).Distinct().ToArray();
            Grid(moves, m => Techniques.Name(m) + "\n" + SkillCost.For(m, actor).Label + (Fight.Recovery(actor, m) > 0 ? " (" + Fight.Recovery(actor, m) + "r)" : ""), Pick, 40, 405, 205, 5, 3, m => Fight.Ready(actor, m) && Fight.Targets(actor, m).Any() && (!Techniques.UsesItem(m) || Fight.Items(actor, m).Any()));
        }
        else if (step == Step.Supplies)
            Grid(Fight.Items(actor, chosen).ToList(), i => i.name, i => { supply = i; step = Step.Target; pickerPage = 0; Planning(false); }, 40, 405, 251, 4, 3);
        else Grid(Fight.Targets(actor, chosen).ToList(), f => f.Name + "  " + f.HP + "/" + f.MaxHP, Confirm, 40, 405, 251, 4, 3);
        FinishDraw();
    }
    private void Pick(Move move)
    {
        chosen = move; supply = null; pickerPage = 0;
        if (Techniques.Self(move)) { Confirm(actor); return; }
        step = Techniques.UsesItem(move) ? Step.Supplies : Step.Target; Planning(false);
    }
    private void Confirm(Fighter target)
    {
        if (!Fight.Set(new Order(actor, chosen, target, supply))) return;
        actor = Fight.Allies.FirstOrDefault(f => f.Alive && !Fight.Orders.ContainsKey(f)) ?? actor;
        step = Step.Orders; pickerPage = 0; Planning(false);
    }
    internal void Resolution()
    {
        Field(); Label(Fight.Message, 61, 372, 977, 154, 29, Paper, true);
        FinishDraw();
    }
    internal void Outcome()
    {
        Field(); Label(Fight.Message, 60, 353, 980, 100, 32, Gold, true);
        var reload = Campaign.Current.ReloadOnDefeat;
        if (Fight.Lost && reload && !Host.CanReload) Label("This run has no saved checkpoint yet.", 80, 450, 940, 42, 20, Paper, true);
        Button(Fight.Lost ? reload && Host.CanReload ? "Reload last save" : "Return to Silverpine" : "Continue", 375, 518, 350, 60, Host.Finish, true, true);
        FinishDraw();
    }
}
