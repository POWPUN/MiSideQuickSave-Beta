namespace MiSideQuickSave;

internal readonly record struct NoticeLayout(int Left, int Top, int Width, int Height, int Font)
{
    internal static NoticeLayout For(int width, int height)
    {
        int font = Math.Clamp((int)Math.Round(Math.Min(width / 70d, height / 42d)), 12, 32);
        int edge = Math.Min(font, Math.Min(width, height) / 12);
        int w = Math.Min(width - 2 * edge, font * 27);
        return new NoticeLayout((width - w) / 2, edge, w, Math.Min(height - 2 * edge, font * 4), font);
    }
}

