using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using BepInEx.Logging;
using UnityEngine;

namespace MiSideQuickSave;

[BepInPlugin("local.miside.quicksave", "MiSide Quick Save", "0.2.0")]
public sealed class Plugin : BasePlugin
{
    internal static ManualLogSource LogFile = null!;
    internal static KeyCode SaveKey, LoadKey;
    internal static int WaitSeconds;
    internal static bool Compress;
    internal static Task<Store> Storage = null!;
    internal static string Build = "";
    public override void Load()
    {
        LogFile = Log;
        var config = new ConfigFile(Path.Combine(Paths.ConfigPath, "MiSideQuickSave.cfg"), true);
        SaveKey = config.Bind("Keys", "Save", KeyCode.F5, "Unity KeyCode for quick save").Value;
        LoadKey = config.Bind("Keys", "Load", KeyCode.F9, "Unity KeyCode for quick load").Value;
        WaitSeconds = Math.Clamp(config.Bind("Gameplay", "QueueSeconds", 60, "Wait for free control before saving. 0 disables the queue.").Value, 0, 180);
        Compress = config.Bind("Storage", "GZip", false, "Compress future saves. Loading detects either format.").Value;
        if (!Enum.IsDefined(typeof(KeyCode), SaveKey) || !Enum.IsDefined(typeof(KeyCode), LoadKey) || SaveKey == LoadKey || SaveKey == KeyCode.None || LoadKey == KeyCode.None)
        {
            Log.LogWarning("Invalid bindings. Using F5 and F9.");
            SaveKey = KeyCode.F5; LoadKey = KeyCode.F9;
        }
        var root = Paths.GameRootPath;
        var dir = Path.Combine(Paths.BepInExRootPath, "QuickSaves");
        var unity = Application.unityVersion;
        Storage = Task.Run(() =>
        {
            Build = Store.Fingerprint(root, unity);
            return new Store(dir, Build);
        });
        AddComponent<Runner>();
    }
}

public sealed class Runner : MonoBehaviour
{
    public Runner(IntPtr ptr) : base(ptr) { }
    static readonly Controller Control = new();
    static bool initialized, disabled;
    public void Update()
    {
        if (disabled) return;
        try
        {
            if (!initialized)
            {
                Hooks.Install();
                initialized = true;
                Plugin.LogFile.LogInfo($"Ready: {Plugin.SaveKey} save / {Plugin.LoadKey} load");
            }
            Control.Tick();
#if LAB
            Lab.Tick(Control);
#endif
        }
        catch (Exception e)
        {
            disabled = true;
            Hooks.Applying = Hooks.Loading = false;
            Plugin.LogFile.LogError("Quick Save disabled: " + e);
        }
    }
    public void OnGUI() => Toast.Draw(Control);
    public void OnApplicationQuit() => Control.Shutdown();
}
