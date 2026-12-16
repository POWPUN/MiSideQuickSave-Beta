using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MiSideQuickSave;

internal sealed class Controller
{
    enum Phase { Idle, Save, Writing, Reading, WaitControl, WaitScene, Verify }
    Phase phase;
    Task? writer;
    Task<(Snapshot Data, bool Backup)>? reader;
    Snapshot? target, rollback, origin;
    bool recovering;
    GameState? state;
    int frame, ready;
    float deadline;
    bool backup;
    internal string Message { get; private set; } = "";
    internal float Until { get; private set; }
    internal bool Busy => phase != Phase.Idle;

    internal string Detail { get; private set; } = "";
    internal bool Success { get; private set; }
    Scene requested;
    float nextAttempt;
    bool queued;
    string why = "";
    void CaptureOrWait()
    {
        if (SceneManager.GetActiveScene() != requested || !requested.isLoaded)
        {
            Finish("Save cancelled", "The chapter changed.");
            return;
        }
        if (queued)
        {
            if (Input.GetKeyDown(Plugin.SaveKey)) { Finish("Save cancelled", "Previous save kept."); return; }
            if (Input.GetKeyDown(Plugin.LoadKey)) { Finish("Save cancelled"); Request(true); return; }
            if (Time.realtimeSinceStartup >= deadline) { Finish("Save timed out", "Previous save kept."); return; }
            if (Time.realtimeSinceStartup < nextAttempt) return;
        }
        try
        {
            var snap = new GameState().Capture(Plugin.Build);
            if (queued) Notice("Saving...", 60, "Controls available again");
            writer = Task.Run(() => Plugin.Storage.Result.Save(snap, Plugin.Compress));
            phase = Phase.Writing;
        }
        catch (Pending e) when (Plugin.WaitSeconds > 0)
        {
            nextAttempt = Time.realtimeSinceStartup + .5f;
            if (!queued || why != e.Message)
            {
                why = e.Message; queued = true;
                Notice("Save queued", Plugin.WaitSeconds + 1, $"{why}  /  {Plugin.SaveKey} to cancel");
            }
        }
    }

    internal void Shutdown()
    {
        Hooks.Loading = Hooks.Applying = false;
        if (writer == null) return;
        try { if (!writer.Wait(2500)) Plugin.LogFile.LogWarning("Save still pending at shutdown"); }
        catch (Exception e) { Plugin.LogFile.LogWarning(e.GetBaseException().Message); }
    }

    void Notice(string message, float seconds = 3, string detail = "")
    {
        Message = message;
        Detail = detail;
        Success = message.Contains("Successfully");
        Until = Time.realtimeSinceStartup + seconds;
        Plugin.LogFile.LogInfo(message + " " + detail);
    }

    internal void Request(bool load)
    {
        if (Busy) return;
        try
        {
            if (!Plugin.Storage.IsCompleted) throw new Unsupported("Fingerprint pending");
            var store = Plugin.Storage.GetAwaiter().GetResult();
            frame = Time.frameCount;
            requested = SceneManager.GetActiveScene();
            why = "";
            if (load)
            {
                Notice("Loading...", 60, "Checking quick save");
                phase = Phase.Reading;
                reader = Task.Run(store.Load);
            }
            else
            {
                queued = false;
                deadline = Time.realtimeSinceStartup + Plugin.WaitSeconds;
                Notice("Saving...", 60, "Capturing this chapter");
                phase = Phase.Save;
            }
        }
        catch (Exception e) { Fail(e, load); }
    }

    internal void Tick()
    {
        if (!Busy)
        {
            if (Input.GetKeyDown(Plugin.SaveKey)) Request(false);
            else if (Input.GetKeyDown(Plugin.LoadKey)) Request(true);
            return;
        }
        try
        {
            if (Hooks.Loading || phase == Phase.Reading) Input.ResetInputAxes();
            switch (phase)
            {
                case Phase.Save:
                    if (Time.frameCount <= frame) break;
                    CaptureOrWait();
                    break;
                case Phase.Writing:
                    if (!writer!.IsCompleted) break;
                    writer.GetAwaiter().GetResult();
                    Finish("Game Saved Successfully", $"{requested.name}  /  {Plugin.LoadKey} to load");
                    break;
                case Phase.Reading:
                    if (!reader!.IsCompleted) break;
                    (target, backup) = reader.GetAwaiter().GetResult();
                    deadline = Time.realtimeSinceStartup + Plugin.WaitSeconds;
                    LoadWhenReady();
                    break;
                case Phase.WaitControl:
                    LoadWhenReady();
                    break;
                case Phase.WaitScene:
                    if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Scene did not settle");
                    if (Time.frameCount < frame || SceneManager.GetActiveScene().path != target!.Path) break;
                    frame = Time.frameCount + 10;
                    try { GameState.Ready(); }
                    catch (Unsupported) { ready = 0; break; }
                    if (++ready >= 18)
                    {
                        try { Restore(); }
                        catch (Pending) when (rollback == null) { ready = 15; state = null; }
                    }
                    break;
                case Phase.Verify:
                    if (Time.frameCount - frame < 3) break;
                    state!.Verify(target!, true);
                    Finish(recovering ? "Load Failed (returned to previous scene)" : backup ? "Game Loaded Successfully (backup)" : "Game Loaded Successfully", target!.Scene);
                    break;
            }
        }
        catch (Exception e) { Fail(e, Hooks.Loading || phase is Phase.Reading or Phase.WaitControl); }
    }

    void LoadWhenReady()
    {
        if (requested != SceneManager.GetActiveScene() || !requested.isLoaded)
        {
            Finish("Load cancelled", "The chapter changed.");
            return;
        }
        if (phase == Phase.WaitControl)
        {
            if (Input.GetKeyDown(Plugin.LoadKey)) { Finish("Load cancelled"); return; }
            if (Input.GetKeyDown(Plugin.SaveKey)) { Finish("Load cancelled"); Request(false); return; }
            if (Time.realtimeSinceStartup >= deadline) { Finish("Load timed out", "Try again in free movement."); return; }
            if (Time.realtimeSinceStartup < nextAttempt) return;
        }
        try
        {
            Hooks.Loading = true;
            BeginRestore();
        }
        catch (Pending e) when (Plugin.WaitSeconds > 0 && rollback == null && origin == null)
        {
            // Continue normal gameplay while waiting. Do not swallow a native checkpoint.
            Hooks.Loading = false;
            state = null;
            phase = Phase.WaitControl;
            nextAttempt = Time.realtimeSinceStartup + .75f;
            if (why != e.Message)
            {
                why = e.Message;
                Notice("Load queued", Plugin.WaitSeconds + 1, $"{why}  /  {Plugin.LoadKey} to cancel");
            }
        }
    }

    void BeginRestore()
    {
        var s = target!;
        if (SceneUtility.GetScenePathByBuildIndex(s.Index) != s.Path ||
            Path.GetFileNameWithoutExtension(s.Path) != s.Scene || !s.Path.StartsWith("Assets/Scenes/Game/", StringComparison.Ordinal))
            throw new InvalidDataException("Invalid game scene");
        var active = SceneManager.GetActiveScene();
        if (active.path == s.Path) { Restore(); return; }
        var menu = Object.FindObjectOfType<Menu>();
        if (active.name == "SceneMenu" && menu && !menu.loading)
        {
            string path = Path.Combine(Application.persistentDataPath, "Save", "Continue");
            if (!File.Exists(path) || File.ReadLines(path).FirstOrDefault() != s.Scene)
                throw new Unsupported("Open the saved chapter first. Native Continue differs.");
            menu.ButtonContinue();
        }
        else
        {

            if (!active.path.StartsWith("Assets/Scenes/Game/", StringComparison.Ordinal)) throw new Unsupported("No active game");
            var source = new GameState();
            origin = source.Capture(Plugin.Build);
            SceneManager.LoadSceneAsync(s.Index, LoadSceneMode.Single);

        }
        Notice("Loading...", 60, "Starting " + s.Scene);
        phase = Phase.WaitScene;
        ready = 0;
        frame = Time.frameCount + 10;
        deadline = Time.realtimeSinceStartup + 55;
    }

    void Restore()
    {
        state = new GameState();
        var before = state.Capture(Plugin.Build);
        state.Preflight(target!, before);
        rollback = before;
        Hooks.Applying = true;
        state.Apply(target!);
        state.Verify(target!, false);
        frame = Time.frameCount;
        phase = Phase.Verify;
    }

    void Finish(string message, string detail = "")
    {
        Hooks.Loading = Hooks.Applying = false;
        phase = Phase.Idle;
        target = rollback = origin = null;
        recovering = false;
        state = null;
        writer = null; reader = null;
        Notice(message, 4, detail);
    }
    void Fail(Exception e, bool load)
    {
        if (e is AggregateException errors && errors.Flatten().InnerExceptions.All(x => x is FileNotFoundException or DirectoryNotFoundException))
        { Finish("No quick save yet", $"Press {Plugin.SaveKey} during gameplay."); return; }
        Plugin.LogFile.LogWarning(e);
        if (rollback != null && state != null)
        {
            try
            {
                state.Apply(rollback);
                state.Verify(rollback, false);
                Plugin.LogFile.LogInfo("Rolled back live state");
            }
            catch (Exception recovery) { Plugin.LogFile.LogError("Rollback failed. Use native Continue: " + recovery); }
        }
        if (origin != null && !recovering && SceneManager.GetActiveScene().path != origin.Path)
        {
            try
            {
                recovering = true;
                Hooks.Applying = false;
                target = origin; rollback = null; state = null;
                SceneManager.LoadSceneAsync(origin.Index, LoadSceneMode.Single);
                ready = 0; frame = Time.frameCount + 10;
                deadline = Time.realtimeSinceStartup + 55;
                phase = Phase.WaitScene;
                Notice("Recovering...", 55);
                return;
            }
            catch (Exception recovery) { Plugin.LogFile.LogError(recovery); }
        }
        Finish(e is Unsupported ? "Unsupported Game State" : load ? "Load Failed" : "Save Failed",
            e is Unsupported ? e.Message.Split(':')[0] : e is AggregateException ? "No valid file or backup." : "Check BepInEx log for details.");
    }
}






