using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace MiSideQuickSave;

internal static class Hooks
{
    internal static bool Loading, Applying;
    static readonly Harmony Patcher = new("local.miside.quicksave");
    static bool CanSave()
    {
        if (Loading) Plugin.LogFile.LogInfo("Skipped native scene save during restore");
        return !Loading;
    }
    static bool CanAct() => !Applying;
    static bool CanClick() => !Loading;
    static bool handled;
    static FieldInfo? keys;
    static void ConsoleKeys(object __instance)
    {
        if (handled || keys?.GetValue(__instance) is not Dictionary<string, KeyCode> map || map.Count == 0) return;
        handled = true;
        if (!map.TryGetValue("TogglePause", out var k) || k != Plugin.LoadKey && k != Plugin.SaveKey) return;
        var next = new[] { KeyCode.F8, KeyCode.F7, KeyCode.F6, KeyCode.F10, KeyCode.F11 }
            .FirstOrDefault(x => !map.ContainsValue(x) && x != Plugin.SaveKey && x != Plugin.LoadKey);
        if (next == KeyCode.None) return;
        map["TogglePause"] = next;
        Plugin.LogFile.LogInfo($"Console Unlocker: TogglePause {k} -> {next} for this session only");
    }
    static void Prefix(Type t, string method, string hook)
    {
        var original = AccessTools.Method(t, method) ?? throw new MissingMethodException(t.Name, method);
        Patcher.Patch(original, prefix: new HarmonyMethod(typeof(Hooks), hook));
    }
    internal static void Install()
    {
        Prefix(typeof(Scene_Load), nameof(Scene_Load.SaveGame), nameof(CanSave));
        Prefix(typeof(Scene_Load), nameof(Scene_Load.SilentSave), nameof(CanSave));
        Prefix(typeof(Trigger_Event), nameof(Trigger_Event.TargetEnter), nameof(CanAct));
        Prefix(typeof(Trigger_Event), nameof(Trigger_Event.TargetExit), nameof(CanAct));
        Prefix(typeof(ObjectInteractive), nameof(ObjectInteractive.Click), nameof(CanClick));
        var console = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("ConsoleUnlocker", false))
            .FirstOrDefault(t => t != null && typeof(MonoBehaviour).IsAssignableFrom(t));
        if (console == null) return;
        try
        {
            keys = AccessTools.Field(console, "keybinds");
            if (keys?.FieldType != typeof(Dictionary<string, KeyCode>)) throw new MissingFieldException("ConsoleUnlocker.keybinds");
            Prefix(console, "Update", nameof(ConsoleKeys));
        }
        catch (Exception e) { Plugin.LogFile.LogWarning("Console integration unavailable. Check hotkeys: " + e); }
    }
}

