using MiliraXian.Characters.Common.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using MiliraXian.Characters.Common.PerkSystem;
using UnityEngine;
using Verse;
using static MiliraXian.Characters.Mingyuan.MingyuanEmberArt;

namespace MiliraXian.Characters.Mingyuan;

/// <summary>Presentation only: the shared perk handler remains the sole purchase/reset writer.</summary>
public sealed class Dialog_MingyuanEmberBook : Window
{
    private readonly MingyuanEmberBook book;
    private readonly List<MingyuanEmberNodeDef> nodes;
    private readonly List<CharacterPerkCategoryDef> categories;
    private readonly Dictionary<MingyuanEmberNodeDef, string> searchText;
    private readonly Dictionary<MingyuanEmberNodeDef, NodeView> views = new();
    private readonly CharacterPerkCanvas<MingyuanEmberNodeDef> canvas;
    private MingyuanEmberNodeDef selected;
    private CharacterPerkCategoryDef branch;
    private Vector2 viewportSize, detailsScroll;
    private float detailHeight = 440;
    private bool fitted, searchOpen;
    private string search = "", lastSearch = "", message;
    private int searchCursor;
    private (int tree, int seal, int insight, int ash, int tick) stateKey = (-1, -1, -1, -1, -1);
    private readonly record struct NodeView(int Rank, bool CanLearn, string State, string Reason, bool HasTrialReason,
        PerkNodeVisual Visual);

    public override Vector2 InitialSize => new(Mathf.Min(1680, UI.screenWidth - 32), Mathf.Min(1000, UI.screenHeight - 32));
    protected override float Margin => 0;

    public Dialog_MingyuanEmberBook(MingyuanEmberBook book)
    {
        this.book = book;
        nodes = MingyuanEmberBook.Config.Nodes;
        searchText = nodes.ToDictionary(n => n, n => (n.label + " " + n.description).StripTags());
        categories = nodes.Where(n => n.effect != EmberEffect.Origin).Select(n => n.category).Distinct().ToList();
        canvas = new(nodes, n => n.position,
            n => new PerkCanvasState(views[n].Rank, views[n].Rank > 0 && !MingyuanPowerBalance.Sealed),
            n => n.LabelCap + "  " + views[n].Rank + "/" + n.maxLevel + " · " + views[n].State + "\n" + n.description
                + (n.tradeoff.NullOrEmpty() ? "" : "\n" + n.tradeoff),
            (r, n, chosen, dim, pointer) => Theme.Node(r, Icon(n), views[n].Visual, chosen, dim, pointer),
            Ink, Muted, Rule, Gold, focusColor: Highlight);
        Select(nodes.FirstOrDefault(n => n.effect == EmberEffect.CombatMove) ?? nodes.FirstOrDefault());
        forcePause = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = false;
        closeOnAccept = false;
        doCloseX = false;
        doWindowBackground = false;
        draggable = false;
    }

    public override void DoWindowContents(Rect rect)
    {
        if (book.Pawn == null || book.Pawn.Dead || book.Pawn.Destroyed) { Close(); return; }
        Vector2 fit = InitialSize;
        if (Mathf.Abs(windowRect.width - fit.x) > 1 || Mathf.Abs(windowRect.height - fit.y) > 1)
        {
            windowRect = new Rect((UI.screenWidth - fit.x) * .5f, (UI.screenHeight - fit.y) * .5f, fit.x, fit.y);
            fitted = false;
            return;
        }
        Color oldColor = GUI.color; GameFont oldFont = Text.Font; TextAnchor oldAnchor = Text.Anchor; bool oldWrap = Text.WordWrap;
        try
        {
            GUI.color = Color.white;
            RefreshStates();
            GUI.DrawTexture(rect, Backdrop, ScaleMode.StretchToFill);
            Widgets.DrawBoxSolid(new Rect(0, 0, rect.width, 73), new Color(.09f, .07f, .05f, .65f));
            DrawHeader(new Rect(0, 0, rect.width, 73));
            bool compact = rect.width < 1050 || rect.height < 660;
            float side = compact ? 0 : Mathf.Clamp(rect.width * .125f, 146, 190);
            float detail = Mathf.Clamp(rect.width * .245f, 274, 356);
            Rect body = new(10, 82, rect.width - 20, rect.height - 92);
            if (!compact) DrawSidebar(new Rect(body.x, body.y, side, body.height));
            Rect canvas = new(body.x + side, body.y, body.width - side - detail - 12, body.height);
            DrawCanvas(canvas, compact);
            DrawDetails(new Rect(body.xMax - detail, body.y, detail, body.height));
            GUI.color = Rule; Widgets.DrawBox(rect.ContractedBy(2)); GUI.color = Color.white;
        }
        finally { GUI.color = oldColor; Text.Font = oldFont; Text.Anchor = oldAnchor; Text.WordWrap = oldWrap; }
    }

    private void RefreshStates()
    {
        var key = (book.Tree.Revision, MingyuanPowerBalance.Profile.Revision, book.Insight, book.Ash, Find.TickManager.TicksGame);
        if (key == stateKey) return;
        stateKey = key;
        foreach (var node in nodes)
        {
            int rank = book.Tree.GetNodeLevel(node);
            bool can = book.Handler.CanUnlock(node, out string reason);
            bool hasTrialReason = false;
            string state;
            if (MingyuanPowerBalance.Sealed)
            { state = T("SealedState", "已封印"); reason = T("SealedCard", "解开封印后，已学节点会重新生效。"); }
            else if (rank >= node.maxLevel) { state = T("Full", "已满级"); reason = null; }
            else if (can) state = rank > 0 ? T("Upgradeable", "可升级") : T("Learnable", "可学习");
            else if (book.Handler.CanUnlock(node, out _, checkCosts: false))
            { state = T("ResourcesMissing", "资源不足"); reason = T("ResourcesMissingDetail", "焰识或灰烬不足。"); }
            else if (book.Spent(node.category) < node.branchInvestment) state = T("InvestmentMissing", "投入不足");
            else if (book.TrialUnlocked(node) && !book.TrialComplete(node))
            {
                state = T("TrialPending", "待试炼");
                var trial = Dialog_MingyuanEmberProgress.Card(book, node);
                reason = book.TrialDescription(node.trial) + "\n" + trial.Primary.Value;
                hasTrialReason = true;
            }
            else state = T("PrerequisiteMissing", "前置不足");
            PerkNodeVisual visual = MingyuanPowerBalance.Sealed ? PerkNodeVisual.Locked
                : rank >= node.maxLevel ? PerkNodeVisual.Mastered : rank > 0 ? PerkNodeVisual.Learned
                : can ? PerkNodeVisual.Available : PerkNodeVisual.Locked;
            views[node] = new NodeView(rank, can, state, reason, hasTrialReason, visual);
        }
    }

    private void DrawHeader(Rect rect)
    {
        bool compact = rect.width < 610;
        Rect closeButton = new(rect.xMax - 47, rect.y + (compact ? 12 : 19), 29, 34);
        float trialWidth = Mathf.Clamp(rect.width * .15f, 68, 104);
        Rect trialButton = new(closeButton.x - trialWidth - 10, closeButton.y, trialWidth, closeButton.height);
        float titleWidth = Mathf.Min(230, trialButton.x - rect.x - (compact ? 37 : 267));
        Heading(new Rect(rect.x + 25, rect.y + 13, titleWidth, 36), MingyuanEmberBook.Config.LabelCap);
        string insight = T("Insight", "焰识") + "  " + book.Insight;
        string ash = T("Ash", "灰烬") + "  " + book.Ash;
        if (compact)
        {
            float nameWidth = (rect.width - 54) * .36f;
            Label(new Rect(rect.x + 27, rect.y + 48, nameWidth, 21), book.Pawn.LabelShortCap, Muted, GameFont.Tiny);
            Label(new Rect(rect.x + 35 + nameWidth, rect.y + 48, rect.width - 62 - nameWidth, 21),
                insight + "  ·  " + ash, Gold, GameFont.Tiny, TextAnchor.UpperRight);
        }
        else
        {
            Label(new Rect(rect.x + 27, rect.y + 48, titleWidth, 21), book.Pawn.LabelShortCap, Muted, GameFont.Tiny);
            Label(new Rect(trialButton.x - 232, rect.y + 21, 110, 30), insight, Gold, anchor: TextAnchor.MiddleLeft);
            Label(new Rect(trialButton.x - 114, rect.y + 21, 104, 30), ash, Ink, anchor: TextAnchor.MiddleLeft);
        }
        if (Button(trialButton, T("TrialEntry", "试炼"), quiet: true))
            Find.WindowStack.Add(new Dialog_MingyuanEmberProgress(book));
        if (Button(closeButton, "×", quiet: true)) Close();
        Widgets.DrawLine(new(20, rect.yMax), new(rect.xMax - 20, rect.yMax), Rule, 1);
    }

    private void DrawSidebar(Rect rect)
    {
        Widgets.DrawBoxSolid(rect, new Color(.075f, .06f, .045f, .43f));
        Widgets.DrawLine(new(rect.xMax - 4, rect.y + 12), new(rect.xMax - 4, rect.yMax - 12), Rule, .6f);
        float x = rect.x + 8, width = rect.width - 24, y = rect.y + 18;
        Label(new Rect(x + 8, y, width - 16, 25), T("Routes", "成长路线"), Muted, GameFont.Tiny); y += 39;
        if (Button(new Rect(x, y, width, 42), T("FullTree", "完整技能树"), branch == null)) ChooseBranch(null);
        y += 52;
        foreach (var category in categories)
        {
            if (Button(new Rect(x, y, width, 42), category.LabelCap, branch == category, quiet: true)) ChooseBranch(category);
            y += 49;
        }
        y += 30;
        Label(new Rect(x + 9, y, width - 18, 24), T("InvestedShort", "已投入"), Muted, GameFont.Tiny); y += 27;
        Label(new Rect(x + 9, y, width - 18, 32), Investment(), Ink, GameFont.Medium); y += 44;
        int ranks = nodes.Where(n => n.AllowsReset).Sum(n => book.Tree.GetNodeLevel(n));
        int max = nodes.Where(n => n.AllowsReset).Sum(n => n.maxLevel);
        Widgets.DrawBoxSolid(new Rect(x + 9, y, width - 18, 3), Rule);
        Widgets.DrawBoxSolid(new Rect(x + 9, y, (width - 18) * ranks / Mathf.Max(1, max), 3), Gold);
        if (Button(new Rect(x, rect.yMax - 61, width, 38), T("ResetAll", "重置技能树"), quiet: true)) ResetMenu();
    }

    private string Investment() => nodes.Where(n => n.AllowsReset).Sum(n => book.Tree.GetNodeLevel(n))
        + " / " + nodes.Where(n => n.AllowsReset).Sum(n => n.maxLevel);

    private void ChooseBranch(CharacterPerkCategoryDef category)
    {
        branch = category;
        search = lastSearch = "";
        if (category != null && selected?.category != category) Select(nodes.First(n => n.category == category));
        fitted = false;
    }

    private void DrawCanvas(Rect rect, bool compact)
    {
        GUI.BeginGroup(rect);
        try
        {
            float top = compact ? 78 : 42;
            if (compact)
            {
                if (Button(new Rect(8, 0, 125, 32), branch?.LabelCap ?? T("FullTree", "完整技能树"), quiet: true))
                {
                    List<FloatMenuOption> options = new() { new(T("FullTree", "完整技能树"), () => ChooseBranch(null)) };
                    foreach (var category in categories) options.Add(new FloatMenuOption(category.LabelCap, () => ChooseBranch(category)));
                    Find.WindowStack.Add(new FloatMenu(options));
                }
                Label(new Rect(140, 5, Mathf.Max(60, rect.width - 250), 23), T("InvestedShort", "已投入") + "  " + Investment(), Muted, GameFont.Tiny);
                if (Button(new Rect(rect.width - 94, 0, 86, 32), T("ResetShort", "重置"), quiet: true)) ResetMenu();
            }
            float toolbarY = compact ? 39 : 1;
            if (searchOpen)
            {
                GUI.SetNextControlName("EmberSearch");
                Text.Font = GameFont.Small;
                search = Widgets.TextField(new Rect(12, toolbarY, Mathf.Max(50, rect.width - 86), 28), search);
                if (search != lastSearch) { lastSearch = search; searchCursor = 0; LocateSearch(); }
                if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return
                    && GUI.GetNameOfFocusedControl() == "EmberSearch")
                { searchCursor++; LocateSearch(); Event.current.Use(); }
            }
            else Label(new Rect(14, toolbarY + 3, rect.width - 90, 25), branch?.LabelCap ?? "", Muted, GameFont.Tiny);
            if (Button(new Rect(rect.width - 66, toolbarY, 54, 28), searchOpen ? "×" : T("SearchShort", "查找"), quiet: true))
            {
                searchOpen = !searchOpen;
                if (!searchOpen) search = lastSearch = "";
                GUI.FocusControl(searchOpen ? "EmberSearch" : null);
            }
            Rect viewport = new(0, top, rect.width, Mathf.Max(80, rect.height - top - 62));
            if (viewportSize != viewport.size) { viewportSize = viewport.size; fitted = false; }
            canvas.Size = viewportSize;
            if (!fitted) { Fit(); fitted = true; }
            GUI.BeginGroup(viewport);
            try
            {
                var clicked = canvas.Draw(selected, Dim, out var devClicked);
                if (devClicked != null)
                {
                    Select(devClicked);
                    if (book.Handler.TryLearnForDev(devClicked)) RefreshStates();
                    else message = "无法学习该节点。";
                }
                else if (clicked != null) Select(clicked);
            }
            finally { GUI.EndGroup(); }

            float legendY = rect.height - 54;
            string[] labels = { T("Locked", "未解锁"), T("Learnable", "可学习"), T("LearnedState", "已解锁"), T("Full", "已满级") };
            float legendWidth = Mathf.Min(80, (rect.width - 24) / 4);
            for (int i = 0; i < labels.Length; i++)
            {
                float x = 12 + i * legendWidth;
                Symbol(new Rect(x, legendY + 4, 14, 14), (PerkNodeVisual)i, i == 0 ? Muted : Gold);
                Label(new Rect(x + 22, legendY, legendWidth - 22, 22), labels[i], Muted, GameFont.Tiny, TextAnchor.MiddleLeft);
            }
            Label(new Rect(12, rect.height - 26, Mathf.Max(70, rect.width - 146), 22),
                T("MapHintShort", "拖动平移 · 滚轮缩放"), Muted, GameFont.Tiny);
            if (Button(new Rect(rect.width - 127, rect.height - 30, 29, 25), "−", quiet: true)) ZoomAt(.83f, viewportSize * .5f);
            if (Button(new Rect(rect.width - 96, rect.height - 30, 53, 25), T("FitView", "适应"), quiet: true)) Fit();
            if (Button(new Rect(rect.width - 41, rect.height - 30, 29, 25), "+", quiet: true)) ZoomAt(1.2f, viewportSize * .5f);
        }
        finally { GUI.EndGroup(); }
    }

    private void Fit() => canvas.Fit(branch == null ? nodes : nodes.Where(n => n.category == branch || n.effect == EmberEffect.Origin));
    private void ZoomAt(float factor, Vector2 point) => canvas.ZoomAt(factor, point);
    private bool Matches(MingyuanEmberNodeDef node) => search.NullOrEmpty()
        || searchText[node].Contains(search.Trim(), StringComparison.OrdinalIgnoreCase);
    private void LocateSearch()
    {
        if (search.Trim().Length == 0) return;
        var matches = nodes.Where(Matches).ToList();
        if (matches.Count == 0) { message = T("NoMatch", "没有匹配的节点。"); return; }
        Select(matches[searchCursor % matches.Count]);
        branch = null;
        canvas.Focus(selected);
    }
    private void Select(MingyuanEmberNodeDef node)
    {
        selected = node; detailsScroll = Vector2.zero; message = null;
        canvas.Select(node);
    }
    private bool Dim(MingyuanEmberNodeDef node) =>
        (branch != null && node.category != branch && node.effect != EmberEffect.Origin)
        || (!Matches(node) && !canvas.SelectedPath.Contains(node));

    private void DrawDetails(Rect rect)
    {
        Frame(rect, Color.white, 32);
        if (selected == null) return;
        NodeView state = views[selected];
        const float footerHeight = 100;
        Rect scroll = new(rect.x + 22, rect.y + 24, rect.width - 44, Mathf.Max(60, rect.height - footerHeight - 42));
        Rect content = new(0, 0, scroll.width - 16, Mathf.Max(scroll.height, detailHeight));
        Widgets.BeginScrollView(scroll, ref detailsScroll, content);
        try
        {
            float y = 0;
            TextBlock(content.width, ref y, selected.category.LabelCap, Muted, GameFont.Tiny);
            y += 10;
            float iconSize = content.width < 250 ? 48 : 58;
            Rect portrait = new(0, y, iconSize, iconSize);
            Texture(portrait.ContractedBy(iconSize * .13f), Icon(selected), Color.white);
            Theme.Ring(portrait, Rule);
            float titleWidth = content.width - iconSize - 14;
            float titleHeight = Mathf.Max(32f, Height(selected.LabelCap, titleWidth, GameFont.Medium));
            Heading(new Rect(iconSize + 14, y, titleWidth, titleHeight), selected.LabelCap);
            Label(new Rect(iconSize + 14, y + titleHeight + 3, titleWidth, 25),
                T("LevelShort", "等级") + "  " + state.Rank + " / " + selected.maxLevel, Muted);
            y += Mathf.Max(iconSize, titleHeight + 30) + 17;
            Rect statusRect = new(0, y, content.width, 26);
            Symbol(new Rect(1, y + 6, 14, 14), state.Visual, state.CanLearn ? Gold : Muted);
            Label(new Rect(23, y, content.width - 23, 26), state.State, state.CanLearn ? Gold : Ink);
            y += 34;
            string reason = message ?? (!state.HasTrialReason && (!state.CanLearn && state.Rank < selected.maxLevel
                || MingyuanPowerBalance.Sealed) ? state.Reason : null);
            if (!reason.NullOrEmpty()) TextBlock(content.width, ref y, reason, Muted, GameFont.Tiny);
            if (!state.Reason.NullOrEmpty()) TooltipHandler.TipRegion(statusRect, state.Reason);
            if (selected.trial != EmberTrial.None)
            {
                TextBlock(content.width, ref y, T("TrialEntry", "试炼"), Muted, GameFont.Tiny);
                y += Dialog_MingyuanEmberProgress.Card(book, selected)
                    .Draw(Theme, new Rect(0, y, content.width, 0), Highlight);
            }
            Divider(content.width, ref y);
            TextBlock(content.width, ref y, T("Effect", "节点效果"), Muted, GameFont.Tiny);
            if (selected.maxLevel > 1 && selected.ranks != null)
            {
                string value = ValueLabel(selected, state.Rank);
                if (state.Rank < selected.maxLevel) value += "  →  " + ValueLabel(selected, state.Rank + 1);
                TextBlock(content.width, ref y, value, Gold, GameFont.Medium);
            }
            TextBlock(content.width, ref y, selected.description, Ink);
            // Detailed rule qualifiers remain available on demand without crowding the card.
            if (!selected.tradeoff.NullOrEmpty())
                TooltipHandler.TipRegion(new Rect(0, y - 40, content.width, 40), selected.tradeoff);
            if (!selected.flavorText.NullOrEmpty())
            {
                Divider(content.width, ref y);
                TextBlock(content.width, ref y, selected.flavorText, Muted, GameFont.Tiny);
            }
            detailHeight = y + 12;
            float blank = scroll.height - y;
            if (blank > 105)
            {
                float emblemSize = Mathf.Min(132, blank - 32);
                Texture(new Rect((content.width - emblemSize) * .5f, y + (blank - emblemSize) * .5f, emblemSize, emblemSize),
                    Icon(selected), new Color(.76f, .48f, .24f, .12f));
            }
        }
        finally { Widgets.EndScrollView(); }
        Rect footer = new(rect.x + 24, rect.yMax - footerHeight, rect.width - 48, footerHeight - 22);
        Widgets.DrawLine(new(footer.x, footer.y), new(footer.xMax, footer.y), Rule, .7f);
        if (state.Rank < selected.maxLevel)
            Label(new Rect(footer.x, footer.y + 8, footer.width, 24),
                selected.InsightCost(state.Rank) + " " + T("Insight", "焰识") + "  ·  "
                + selected.AshCost(state.Rank) + " " + T("Ash", "灰烬"), Gold, GameFont.Tiny, TextAnchor.MiddleCenter);
        string action = state.Rank >= selected.maxLevel ? T("Mastered", "已掌握")
            : state.Rank == 0 ? T("LearnNode", "学习节点")
            : T("UpgradeRank", "升级至 {0} 级").Formatted(state.Rank + 1).ToString();
        Rect button = new(footer.x, footer.y + 35, footer.width, 43);
        if (Button(button, action, state.CanLearn, state.CanLearn)) ConfirmPurchase(selected);
        if (!state.CanLearn && !state.Reason.NullOrEmpty()) TooltipHandler.TipRegion(button, state.Reason);
    }
    private static void Divider(float width, ref float y)
    {
        y += 9; Widgets.DrawLine(new(0, y), new(width, y), Rule, .7f); y += 20;
    }
    private static string ValueLabel(MingyuanEmberNodeDef node, int level)
    {
        EmberRank rank = node.Rank(level);
        string amount = rank.amount.ToString("0.##");
        return node.effect switch
        {
            EmberEffect.AttackInterval => $"{rank.amount:P0} / {rank.limit:P0}",
            EmberEffect.CastGuard => $"−{rank.amount:P0}",
            EmberEffect.DecayDelay => "+" + amount + " 秒",
            EmberEffect.SpreadRadius => "+" + amount + " 格",
            EmberEffect.AttackLayers or EmberEffect.CastKindling => "+" + amount + " 层",
            _ => "+" + amount
        };
    }
    private void ResetMenu()
    {
        MingyuanEmberNodeDef node = selected;
        bool canResetSelected = node != null && node.AllowsReset && book.Tree.GetNodeLevel(node) > 0;
        bool canResetAll = nodes.Any(n => n.AllowsReset && book.Tree.GetNodeLevel(n) > 0);
        Find.WindowStack.Add(new FloatMenu(new List<FloatMenuOption>
        {
            new(T("RefundSelected", "返还选中节点"), canResetSelected ? () => ConfirmReset(node) : null),
            new(T("ResetEntireTree", "重置全部节点"), canResetAll ? () => ConfirmReset(null) : null)
        }));
    }
    private void ConfirmPurchase(MingyuanEmberNodeDef node)
    {
        int rank = book.Tree.GetNodeLevel(node);
        string text = node.LabelCap + "  " + rank + " → " + (rank + 1) + "\n\n"
            + node.InsightCost(rank) + " " + T("Insight", "焰识") + " / " + node.AshCost(rank) + " " + T("Ash", "灰烬");
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(text, () =>
        {
            if (book.Tree.GetNodeLevel(node) != rank) { message = T("Changed", "节点状态已变化，请重新确认。"); return; }
            if (!book.Handler.TryUnlock(node, out message)) return;
            message = null;
        }));
    }
    private void ConfirmReset(MingyuanEmberNodeDef node)
    {
        var plan = book.Handler.ResetPlan(node);
        if (plan.Count == 0) { message = T("NoRefund", "没有可以返还的节点。"); return; }
        var refund = book.RefundAmount(plan);
        string text = T("ResetConfirm", "返还以下节点及失去前置或投入门槛的后续节点：") + "\n\n"
            + string.Join("、", plan.Select(n => n.LabelCap.ToString())) + "\n\n"
            + refund.insight + " " + T("Insight", "焰识") + " / " + refund.ash + " " + T("Ash", "灰烬");
        int revision = book.Tree.Revision;
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(text, () =>
        {
            if (book.Tree.Revision != revision) { message = T("Changed", "节点状态已变化，请重新确认。"); return; }
            book.Handler.TryReset(node, out message);
        }));
    }
}

