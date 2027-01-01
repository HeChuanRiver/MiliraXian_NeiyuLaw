using System;
using MiliraXian.Characters.Common.UI;
using MiliraXian.Characters.Neiyu.Cultivation;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Common.Festivals;

internal sealed class Dialog_FestivalGreeting : Window
{
    private const float Padding = 26f;
    private const float TitleGap = 22f;
    private const float Footer = 56f;
    private readonly CharacterPerkArt theme = CultivationArt.Theme;
    private readonly FestivalGreetingDef greeting;
    private readonly DateTime date;
    private Action onShown;
    private Vector2 scroll;

    internal Dialog_FestivalGreeting(FestivalGreetingDef greeting, DateTime date, Action onShown)
    {
        this.greeting = greeting;
        this.date = date;
        this.onShown = onShown;
        forcePause = true;
        absorbInputAroundWindow = true;
        doWindowBackground = false;
    }

    protected override float Margin => 0f;

    public override Vector2 InitialSize
    {
        get
        {
            float width = Mathf.Min(540f, Verse.UI.screenWidth - 32f);
            float textWidth = width - Padding * 2;
            float height = Padding * 2 + theme.Height(greeting.title, textWidth, GameFont.Medium)
                + TitleGap + theme.Height(greeting.body, textWidth) + Footer + 6f;
            return new Vector2(width, Mathf.Min(Mathf.Clamp(height, 216f, 520f), Verse.UI.screenHeight - 32f));
        }
    }

    public override void DoWindowContents(Rect inRect)
    {
        if (onShown != null && date != FestivalDate.BeijingToday)
        {
            Close(doCloseSound: false);
            return;
        }

        Widgets.DrawBoxSolid(inRect, theme.Dark);
        theme.Frame(inRect, Color.white, drawCenter: false);
        Rect area = inRect.ContractedBy(Padding);
        Rect button = new(area.center.x - 64f, area.yMax - 38f, 128f, 38f);
        area.height -= Footer;

        float titleHeight = theme.Height(greeting.title, area.width, GameFont.Medium);
        theme.Label(new Rect(area.x, area.y, area.width, titleHeight), greeting.title,
            theme.Gold, GameFont.Medium, TextAnchor.MiddleCenter);
        area.yMin += titleHeight + TitleGap;
        Widgets.DrawBoxSolid(new Rect(area.x, area.y - TitleGap / 2, area.width, 1f), theme.Rule);
        Widgets.LabelScrollable(area, greeting.body, ref scroll, takeScrollbarSpaceEvenIfNoScrollbar: false);
        if (theme.Button(button, CloseButtonText)) Close();

        if (onShown != null && Event.current.type == EventType.Repaint && Find.WindowStack.CurrentWindowGetsInput)
        {
            onShown();
            onShown = null;
        }
    }
}
