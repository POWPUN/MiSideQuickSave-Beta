using UnityEngine;
namespace MiSideQuickSave;

internal static class Toast
{
    static GUIStyle? title, detail;
    static bool fallback;
    internal static void Draw(Controller c)
    {
        if (Time.realtimeSinceStartup >= c.Until || Event.current.type != EventType.Repaint) return;
        var box = NoticeLayout.For(Screen.width, Screen.height);
        var rect = new Rect(box.Left, box.Top, box.Width, box.Height);
        if (fallback) { GUI.Box(rect, c.Message + "\n" + c.Detail); return; }
        var previous = GUI.color;
        int depth = GUI.depth;
        try
        {
            GUI.depth = -1000;
            if (title == null || title.WasCollected || detail == null || detail.WasCollected)
            {
                title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = false };
                detail = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true, richText = false };
                title.normal.textColor = Color.white;
                detail.normal.textColor = new Color(.84f, .88f, .96f);
            }
            title.fontSize = box.Font + 1;
            detail.fontSize = box.Font - 1;
            GUI.color = new Color(.045f, .055f, .105f, .96f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = c.Busy ? new Color(.42f, .77f, 1) : c.Success ? new Color(.35f, .94f, .68f) : new Color(1, .66f, .34f);
            GUI.DrawTexture(new Rect(box.Left, box.Top, box.Width, Math.Max(2, box.Font / 6)), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(box.Left, box.Top + 2, box.Width, box.Font * 2), c.Message, title);
            GUI.Label(new Rect(box.Left + 5, box.Top + box.Font * 1.65f, box.Width - 10, box.Font * 2.05f), c.Detail, detail);
        }
        catch (Exception e) { fallback = true; Plugin.LogFile.LogWarning("Using basic notifications: " + e.Message); }
        finally { GUI.color = previous; GUI.depth = depth; }
    }
}
