using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;
namespace MiSideQuickSave;

// Only compiled with -p:Lab=true. This driver must never operate on a live player profile.
static class Lab
{
    static readonly string Mode=Environment.GetCommandLineArgs().FirstOrDefault(a=>a.StartsWith("qs-test="))??"";
    static string scene="";
    static int next,step;
    static bool animation,dialogue;
    static void CheckNative(string stage)
    {
        string folder=Path.Combine(Application.persistentDataPath,"Save");
        using var sha=System.Security.Cryptography.SHA256.Create();
        foreach(var path in Directory.GetFiles(folder).OrderBy(x=>x))
            Log($"{stage} {Path.GetFileName(path)} {Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(path)))}");
    }
    static void Log(string s)=>Plugin.LogFile.LogInfo("LAB "+s);
    public static void Tick(Controller c)
    {
        if(!Application.persistentDataPath.Contains("/QSLAB15/") || Mode=="") return;
        Application.runInBackground=true;
        if(Time.realtimeSinceStartup>150){Log("TIMEOUT");Application.Quit();return;}
        var sc=SceneManager.GetActiveScene();
        if(scene!=sc.name){
            scene=sc.name; next=Time.frameCount+120;
            Log($"scene={scene}");
        }
        if(Time.frameCount<next || c.Busy || scene=="SceneAihasto" || scene=="SceneLoading") return;
        next=Time.frameCount+45;
        var p=Object.FindObjectOfType<PlayerMove>();
        var g=Object.FindObjectOfType<GameController>();
        Log($"{Mode} step={step} scene={scene} player={(p ? p.transform.position.ToString() : "-")} pitch={(p?p.rotY:0)} last={c.Message}");
        if(step==0 && scene=="SceneMenu"){
            step=1;
            if(Mode=="qs-test=restart") c.Request(true);
            else Object.FindObjectOfType<Menu>().ButtonContinue();
            return;
        }
        if(Mode=="qs-test=restart" && step==1 && c.Message!=""){Application.Quit();return;}
        if(!p || !g){
        if(scene.StartsWith("Scene 7")){
            var w=Object.FindObjectOfType<World>();
            Log($"world={w?.nameLocation} worldPlayer={(bool)w?.scrpm} gc={(bool)g} allgc={Object.FindObjectsOfType<GameController>(true).Length} allp={Object.FindObjectsOfType<PlayerMove>(true).Length} paused={Time.timeScale} controllers={Object.FindObjectsOfType<MinigamesController>().Length}");
        }
        return;
        }
        
        if(Mode=="qs-test=bench"){
            try{
                var start=System.Diagnostics.Stopwatch.StartNew();
                long bytes=GC.GetAllocatedBytesForCurrentThread();
                var snapshot=new GameState().Capture(Plugin.Build);
                var used=GC.GetAllocatedBytesForCurrentThread()-bytes;
                Log($"BENCH {step} ms={start.Elapsed.TotalMilliseconds:F3} bytes={used} nodes={snapshot.Nodes.Count}");
                next=Time.frameCount+3;
                if(++step>21)Application.Quit();
            }catch(Exception e){Log($"blocked {e.Message} active={p.isActiveAndEnabled} first={g.firstPersonPlay} anim={p.animationRun} cut={g.cutsceneRun} move={p.dontMove} mouse={p.stopMouseMove} dialog={(bool)g.dialogueTextNow} camera={(bool)p.cameraOtherTarget}");}
            return;
        }
        if(Mode=="qs-test=save" && !Application.isBatchMode && step==3){ScreenCapture.CaptureScreenshot("toast-desktop.png"); Log("screenshot requested");}
        if(Mode=="qs-test=queue"){
            if(step==1 && g.dialogueTextNow && g.dialogueTextNow.isActiveAndEnabled){
                Log("request during dialogue");step++;c.Request(false);
            }
            else if(step==2){Log("queue result "+c.Message); Application.Quit();}
            return;
        }
        if(Mode=="qs-test=cross"){
            if(step==1){
                if(p.animationRun && !animation && Plugin.WaitSeconds==0){animation=true;Log("animation guard");c.Request(false);return;}
                if(g.dialogueTextNow && g.dialogueTextNow.isActiveAndEnabled && !dialogue && Plugin.WaitSeconds==0)
                {dialogue=true;Log("dialogue guard");c.Request(false);return;}
                try{GameState.Ready();}catch(Unsupported){return;}
                CheckNative("before-F9"); step++;c.Request(true);return;
            }
            if(step==2){step++;next=Time.frameCount+420;return;}
            CheckNative("after-F9");
            Application.Quit();return;
        }
        if(Mode=="qs-test=save" && step==7){
            Log($"final player={p.transform.position} pitch={p.rotY}"); 
        }
        switch(step++)
        {
            case 1: case 2: c.Request(false); c.Request(true); break;
            case 3:
                if(c.Message!="Game Saved Successfully"){Application.Quit();return;}
                var pos=p.transform.position+Vector3.right*.5f;
                p.transform.position=pos;p.rb.position=pos;p.rotY=-10;break;
            case 4:case 5:case 6:c.Request(true);break;
            case 7:Application.Quit();break;
        }
    }
}







