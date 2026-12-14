using MiliraXian.Characters.Common;
using MiliraXian.Characters.Common.Biography;
using UnityEngine;

namespace MiliraXian.Characters.Neiyu;

public sealed class NeiyuBiographyText : BiographyTextRenderer
{
    private readonly StoryTextLayout layout = new("#D9E7F5");

    public override bool TryDraw(string text, Rect viewport, ref float y) =>
        layout.TryDraw(text, viewport, ref y);
}
