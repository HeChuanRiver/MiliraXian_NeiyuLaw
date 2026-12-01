using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Common.UI;

internal abstract class CharacterTrialWindow : Window
{
    protected readonly CharacterPerkArt theme;
    private readonly Texture2D backdrop, emblem;
    private readonly string title;
    private readonly Pawn pawn;
    private Vector2 scroll;
    protected int Page { get; private set; }
    protected abstract int PageCount { get; }

    public override Vector2 InitialSize => new(Mathf.Min(880, Verse.UI.screenWidth - 32), Mathf.Min(600, Verse.UI.screenHeight - 32));
    protected override float Margin => 0;

    protected CharacterTrialWindow(CharacterPerkArt theme, Texture2D backdrop, Texture2D emblem,
        string title, Pawn pawn, int page = 0)
    {
        this.theme = theme;
        this.backdrop = backdrop;
        this.emblem = emblem;
        this.title = title;
        this.pawn = pawn;
        Page = page;
        forcePause = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = false;
        closeOnAccept = false;
        doCloseX = false;
        doWindowBackground = false;
        draggable = false;
    }

    protected abstract string PageLabel(int page);
    protected abstract float DrawPage(float width, bool draw);

    public override void DoWindowContents(Rect rect)
    {
        if (pawn.Destroyed || pawn.Dead) { Close(); return; }
        Vector2 fit = InitialSize;
        if (Mathf.Abs(windowRect.width - fit.x) > 1 || Mathf.Abs(windowRect.height - fit.y) > 1)
        {
            windowRect = new Rect((Verse.UI.screenWidth - fit.x) / 2, (Verse.UI.screenHeight - fit.y) / 2, fit.x, fit.y);
            return;
        }

        Color previous = GUI.color;
        GUI.color = Color.white;
        try
        {
            GUI.DrawTexture(rect, backdrop, ScaleMode.ScaleAndCrop);
            Widgets.DrawBoxSolid(rect, new Color(theme.Dark.r, theme.Dark.g, theme.Dark.b, .84f));
            theme.Frame(rect, Color.white, 24, drawCenter: false);

            Rect body = rect.ContractedBy(rect.width >= 550 ? 24 : 14);
            Rect icon = new(body.x, body.y, 44, 44);
            theme.Texture(icon.ContractedBy(4), emblem, Color.white);
            float titleX = icon.xMax + 10;
            float titleWidth = body.xMax - titleX - 42;
            float titleHeight = theme.Height(title, titleWidth, GameFont.Medium);
            theme.Label(new Rect(titleX, body.y, titleWidth, titleHeight), title, theme.Ink, GameFont.Medium);
            theme.Label(new Rect(titleX, body.y + titleHeight, titleWidth, 22), pawn.LabelShortCap, theme.Muted, GameFont.Tiny);
            if (theme.Button(new Rect(body.xMax - 32, body.y, 32, 32), "×", quiet: true)) { Close(); return; }

            float tabsY = body.y + Mathf.Max(46, titleHeight + 22) + 10;
            Widgets.DrawBoxSolid(new Rect(body.x, tabsY - 7, body.width, 1), theme.Rule);
            const float gap = 6;
            float tabWidth = (body.width - gap * (PageCount - 1)) / PageCount;
            float tabHeight = 34;
            for (int i = 0; i < PageCount; i++)
                tabHeight = Mathf.Max(tabHeight, theme.Height(PageLabel(i), tabWidth - 8) + 8);
            for (int i = 0; i < PageCount; i++)
                if (theme.Button(new Rect(body.x + i * (tabWidth + gap), tabsY, tabWidth, tabHeight), PageLabel(i), i == Page, quiet: true)
                    && Page != i)
                {
                    Page = i;
                    scroll = Vector2.zero;
                }

            float top = tabsY + tabHeight + 14;
            Rect area = new(body.x, top, body.width, body.yMax - top);
            if (area.height <= 0) return;
            float height = DrawPage(area.width, draw: false);
            bool overflow = height > area.height;
            float width = overflow ? area.width - 21 : area.width;
            if (overflow) height = DrawPage(width, draw: false);
            scroll.y = Mathf.Clamp(scroll.y, 0, Mathf.Max(0, height - area.height));
            Widgets.BeginScrollView(area, ref scroll, new Rect(0, 0, width, height), showScrollbars: overflow);
            try { DrawPage(width, draw: true); }
            finally { Widgets.EndScrollView(); }
        }
        finally { GUI.color = previous; }
    }
}
