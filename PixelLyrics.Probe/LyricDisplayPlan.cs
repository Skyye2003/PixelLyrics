using PixelBar.Sdk.Protocol;

namespace PixelLyrics.Probe;

internal enum LyricPaginationMode
{
    Adaptive = 0,
    Fixed = 1,
    NativeScroll = 2
}

internal sealed record LyricDisplayPlan(string Text, TextDisplayEffect Effect)
{
    internal static LyricDisplayPlan Create(string text, TimeSpan elapsed, bool paused,
        int widthUnits = LyricViewport.WidthUnits, int pageHoldMs = LyricViewport.HoldMs,
        TimeSpan? lineDuration = null, LyricPaginationMode mode = LyricPaginationMode.Adaptive)
    {
        if (mode == LyricPaginationMode.NativeScroll && !paused)
        {
            string fitted = ScreenOutput.FitText(text ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(fitted))
            {
                var pages = LyricViewport.Pages(fitted, widthUnits);
                if (pages.Count > 1) return new(fitted, TextDisplayEffect.Scroll);
            }
        }
        TimeSpan? effectiveDuration = mode == LyricPaginationMode.Adaptive ? lineDuration : null;
        return new(LyricViewport.Frame(text ?? string.Empty, elapsed, widthUnits, pageHoldMs, effectiveDuration), TextDisplayEffect.Static);
    }
}
