using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Playables;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace MiSideQuickSave;

// A short-lived index. Nothing here crosses a frame boundary except during verification.
internal sealed class GameState
{
    readonly Scene scene = SceneManager.GetActiveScene();
    readonly GameController gc;
    readonly PlayerMove player;
    readonly Camera camera;
    readonly Bindings fields = new();
    readonly HashSet<int> tracked = new();
    readonly Dictionary<string, Transform> transforms = new();
    readonly Dictionary<string, Rigidbody> bodies = new();
    readonly Dictionary<string, Animator> animators = new();
    readonly Dictionary<string, PlayableDirector> clocks = new();
    readonly Dictionary<string, NavMeshAgent> agents = new();
    readonly Dictionary<int, string> paths = new();
    readonly Dictionary<string, int> duplicates = new();
    readonly string playerId, cameraId;
    readonly List<string> cameraRig = new();

    internal static GameController Ready()
    {
        if (!SceneManager.GetActiveScene().path.StartsWith("Assets/Scenes/Game/", StringComparison.Ordinal))
            throw new Unsupported("Enter a chapter first");
        if (SceneManager.GetActiveScene().name == "Scene 7 - Backrooms" && Time.timeSinceLevelLoad < 7f)
            throw new Pending("Chapter initializing");
        var g = Object.FindObjectOfType<GameController>();
        var w = Object.FindObjectOfType<World>();
        if (!g || !w || w.scrgc != g || !g.scrpm || !g.cameraPlayer || g.isLoadingPause)
            throw new Pending("Chapter loading");
        var p = g.scrpm;
        if (g.isPaused || Time.timeScale <= 0) throw new Pending("Game paused");
        if (g.dialogueTextNow && g.dialogueTextNow.isActiveAndEnabled) throw new Pending("Dialogue");
        if (g.cutsceneRun || p.animationRun || p.cameraOtherTarget) throw new Pending("Scripted animation");
        if (g.tetrisPlay || Object.FindObjectOfType<MinigamesController>()) throw new Pending("Minigame");
        if (g.photomode || ConsoleMain.cameraFly) throw new Pending("Camera mode");
        if (!p.isActiveAndEnabled || !g.cameraPlayer.isActiveAndEnabled || !g.firstPersonPlay || p.dontMove || p.stopMouseMove)
            throw new Pending("Controls locked");
        return g;
    }

    // Scan each sibling range once per capture. Instance IDs only key this local cache.
    readonly Dictionary<int, (int Next, Dictionary<string, int> Counts)> siblings = new();
    readonly Dictionary<int, int> ordinals = new();
    string Id(Transform tr)
    {
        int key = tr.GetInstanceID();
        if (paths.TryGetValue(key, out var known)) return known;
        var parent = tr.parent;
        string prefix = parent ? Id(parent) : Uri.EscapeDataString(tr.gameObject.scene.name);
        if (!parent && tr.gameObject.scene != scene)
            return paths[key] = prefix + "/" + Uri.EscapeDataString(tr.name) + "[0]";
        if (ordinals.TryGetValue(key, out var found)) return paths[key] = prefix + "/" + Uri.EscapeDataString(tr.name) + "[" + found + "]";
        int parentKey = parent ? parent.GetInstanceID() : 0;
        if (!siblings.TryGetValue(parentKey, out var group)) group = (0, new());
        var roots = parent ? null : scene.GetRootGameObjects();
        int last = parent ? tr.GetSiblingIndex() : roots!.Length - 1;
        for (; group.Next <= last; group.Next++)
        {
            var child = parent ? parent.GetChild(group.Next) : roots![group.Next].transform;
            string name = child.name;
            int ordinal = group.Counts.GetValueOrDefault(name);
            group.Counts[name] = ordinal + 1;
            ordinals[child.GetInstanceID()] = ordinal;
        }
        siblings[parentKey] = group;
        return paths[key] = prefix + "/" + Uri.EscapeDataString(tr.name) + "[" + ordinals[key] + "]";
    }

    string Track(Transform t)
    {
        string id = Id(t);
        if (transforms.TryGetValue(id, out var old) && old != t) throw new Unsupported("Ambiguous object " + id);
        tracked.Add(t.GetInstanceID());
        transforms[id] = t;
        return id;
    }

    IEnumerable<T> All<T>() where T : Component
    {
        foreach (var c in Object.FindObjectsOfType<T>(true))
            if (c && c.gameObject.scene == scene) yield return c;
    }

    void Register<T>(T c, string props) where T : Component
    {
        var key = Track(c.transform) + "#" + typeof(T).Name;
        var n = duplicates.GetValueOrDefault(key);
        duplicates[key] = n + 1;
        fields.Add(key + ":" + n, c, props);
    }
    void Scan<T>(string props) where T : Component
    {
        foreach (var c in All<T>()) Register(c, props);
    }
    void Anim(Animator a)
    {
        if (a && a.isActiveAndEnabled && a.isInitialized && a.runtimeAnimatorController)
            animators[Id(a.transform)] = a;
    }

    internal GameState()
    {
        gc = Ready();
        player = gc.scrpm;
        camera = gc.cameraPlayer;
        playerId = Track(player.transform);
        cameraId = Track(camera.transform);
        for (var t = camera.transform.parent; t && t != player.transform; t = t.parent)
        {
            if (!t.IsChildOf(player.transform)) throw new Unsupported("Detached gameplay camera");
            cameraRig.Insert(0, Track(t));
        }
        Register(player, "rotX rotY canRun needRun speed speedAnim moveH moveV speedVelocity speedPlayer moveSlow canSit needSit sit timeSitStart timeSitStop zoom timeZoom zoomWas hideItem blockInteractive");
        Register(camera, "fieldOfView");
        Register(gc, "timeGameplay canChangeItemForHands showInventoryForHands crosshairHide crosshairHideOnly");
        if (player.rb) bodies[Track(player.rb.transform)] = player.rb;
        Anim(player.animPerson);
        Anim(player.animArmsFace);
        Scan<World>("indexHint indexPosHintScreen showHint");
        Scan<WorldPlayer>("ringOnPlayer scarOnPlayer");
        Scan<Events_IntMemory>("intMemory");
        Scan<Trigger_Event>("triggerActive enterTime exitTime");
        Scan<ObjectInteractive>("active timeDeactiveNow");
        Scan<Player_NeedItem>("itemExists");
        // These three levels were inspected with the full scan on build 0.93L.
        // Leave all activation guards and the generic object scans enabled.
        bool known = Plugin.Build.StartsWith("VERSION 0.93L|2021.3.35f1|96346A02014F4E1E", StringComparison.Ordinal);
        bool scoped = known && scene.name is "Scene 2 - InGame" or "Scene 6 - BasementFirst" or "Scene 7 - Backrooms";
        if (!scoped || scene.name == "Scene 7 - Backrooms")
            Scan<Location7>("mitaCapFree carrotFall countCarrot tetrisUsed");
        if (!scoped)
        {
            Scan<Location3>("sous");
            Scan<Location10_ManekenChekpoint>("indexSavePoint");
            Scan<Location11_BlackRoom_Clock>("part1 part2 part3 part4");
            Scan<Location11_PaperPart>("put");
            Scan<Location12>("questCount inBedroom");
            Scan<Location17_DoorLamp>("lampActive indexLoseEvent ready");
        }
        foreach (var door in All<ObjectDoor>())
        {
            Register(door, "lockDoor open angleNow openAngle openAngleRotate animationTimeAngle angleJoint");
            Anim(door.anim);
        }
        foreach (var npc in All<MitaPerson>())
        {
            Register(npc, "canRotate timeRotate nmaSpeed speedRotateLerp faceEmotion indexTextureFaceLayer indexTextureFaceLayerNow");
            Anim(npc.animMita);
            var a = npc.nma;
            if (a && a.isActiveAndEnabled && a.isOnNavMesh)
            {
                if (a.hasPath || a.pathPending || a.isOnOffMeshLink) throw new Pending("NPC moving");
                agents[Track(a.transform)] = a;
            }
        }
        foreach (var rb in All<Rigidbody>())
            if (!rb.isKinematic || tracked.Contains(rb.transform.GetInstanceID()))
                bodies[Track(rb.transform)] = rb;
        foreach (var d in All<PlayableDirector>())
        {
            if (!d.isActiveAndEnabled || !d.playableAsset) continue;
            if (d.state == PlayState.Playing) throw new Pending("Timeline playing");
            clocks.Add(Id(d.transform), d);
        }
        if (All<Location4TableCardGame>().Any(c => c.play) || All<Location11_GameLinesMain>().Any(c => c.play) ||
            All<Location11_BlackRoom>().Any(c => c.playPuzle) || All<Location17_PumpkinClicker>().Any(c => c.play) ||
            All<Location19_GlitchGame>().Any(c => c.play))
            throw new Pending("Puzzle or minigame");
    }

    internal Snapshot Capture(string build)
    {
        var s = new Snapshot
        {
            Build = build,
            Scene = scene.name,
            Path = scene.path,
            Index = scene.buildIndex,
            Player = playerId,
            Camera = cameraId,
            Held = player.item ? Id(player.item.transform) : ""
        };
        var inventory = gc.inventoryKeysCase;
        if (inventory != null)
            for (int i = 0; i < inventory.Count; i++)
            {
                var item = inventory[i];
                if (!item) throw new Unsupported("Unresolved inventory reference");
                s.Inventory.Add(Id(item.transform));
            }
        fields.Capture(s);
        foreach (var (id, tr) in transforms)
        {
            var p = tr.position;
            var r = tr.rotation;
            float[]? motion = null;
            bool frozen = false;
            if (bodies.TryGetValue(id, out var rb))
            {
                frozen = rb.isKinematic;
                if (!frozen)
                {
                    var v = rb.velocity; var a = rb.angularVelocity;
                    motion = new[] { v.x, v.y, v.z, a.x, a.y, a.z };
                }
            }
            s.Nodes.Add(id, new Node(new[] { p.x, p.y, p.z, r.x, r.y, r.z, r.w }, tr.gameObject.activeSelf, motion, frozen));
        }
        foreach (var (id, a) in animators)
        {
            var layers = new List<Layer>();
            for (int i = 0; i < a.layerCount; i++)
            {
                if (a.IsInTransition(i)) continue;
                var info = a.GetCurrentAnimatorStateInfo(i);
                if (info.fullPathHash != 0 && a.HasState(i, info.fullPathHash))
                    layers.Add(new Layer(i, info.fullPathHash, info.normalizedTime, a.GetLayerWeight(i)));
            }
            if (layers.Count > 0) s.Animations[id] = layers;
        }
        foreach (var (id, d) in clocks) s.Directors[id] = new ClockState(d.playableAsset.name, d.time, false);
        s.Check(build);
        Plugin.LogFile.LogInfo($"Scene {s.Scene}: {s.Nodes.Count} nodes, {s.Fields.Count} components, {s.Animations.Count} animators, {s.Directors.Count} timelines, {s.Inventory.Count} inventory");
        return s;
    }
    static Vector3 Position(Node n) => new(n.Pose[0], n.Pose[1], n.Pose[2]);
    static Quaternion Rotation(Node n) => new(n.Pose[3], n.Pose[4], n.Pose[5], n.Pose[6]);

    internal void Preflight(Snapshot target, Snapshot current)
    {
        if (target.Path != scene.path || target.Index != scene.buildIndex || target.Scene != scene.name ||
           target.Player != playerId || target.Camera != cameraId || target.Held != current.Held ||
           !target.Inventory.SequenceEqual(current.Inventory)) throw new Unsupported("Scene, player or inventory mismatch");
        if (target.Nodes.Count != transforms.Count) throw new Unsupported("Object count changed: " + Uri.UnescapeDataString(string.Join(", ", target.Fields.Keys.Except(current.Fields.Keys).Concat(current.Fields.Keys.Except(target.Fields.Keys)).Take(4))));
        foreach (var (id, n) in target.Nodes)
        {
            if (!current.Nodes.TryGetValue(id, out var live) || live.Kinematic != n.Kinematic ||
               (live.Motion == null) != (n.Motion == null)) throw new Unsupported("Object or physics changed: " + id);
            if (live.Active != n.Active && (id == playerId || id == cameraId || cameraRig.Contains(id) ||
                transforms[id].GetComponent<Events_ActiveDeactiveObject>() || transforms[id].GetComponent<Time_Events>() ||
                transforms[id].GetComponent<Trigger_Event>() || transforms[id].GetComponent<MitaPerson>()))
                throw new Unsupported("Unsafe lifecycle change: " + id);
        }
        foreach (var (id, layers) in target.Animations)
            if (!animators.TryGetValue(id, out var a) || layers.Any(l => l.Index < 0 || l.Index >= a.layerCount || !a.HasState(l.Index, l.Hash)))
                throw new Unsupported("Animator mismatch: " + id);
        foreach (var (id, d) in target.Directors)
            if (!clocks.TryGetValue(id, out var clock) || clock.playableAsset.name != d.Asset || d.Playing)
                throw new Unsupported("Timeline mismatch: " + id);
        fields.Plan(target, false);
        fields.Plan(target, true);
    }

    void Pose(string id, Node n)
    {
        var t = transforms[id];
        var p = Position(n); var q = Rotation(n);
        if (agents.TryGetValue(id, out var a) && Vector3.Distance(p, t.position) > .001f && !a.Warp(p))
            throw new Unsupported("NPC position off NavMesh");
        if (Vector3.Distance(t.position, p) > .0001f || Quaternion.Angle(t.rotation, q) > .01f)
            t.SetPositionAndRotation(p, q);
        if (bodies.TryGetValue(id, out var b))
        {
            b.position = p; b.rotation = q;
            if (n.Motion is { } v)
            {
                b.velocity = new Vector3(v[0], v[1], v[2]);
                b.angularVelocity = new Vector3(v[3], v[4], v[5]);
            }
        }
    }

    internal void Apply(Snapshot s)
    {
        if (scene != SceneManager.GetActiveScene() || player.WasCollected || !player) throw new Unsupported("Player unavailable");
        foreach (var write in fields.Plan(s, false)) write();
        foreach (var (id, n) in s.Nodes.OrderBy(x => x.Key.Length))
        {
            if (id == playerId || id == cameraId || cameraRig.Contains(id)) continue;
            Pose(id, n);
            var go = transforms[id].gameObject;
            if (go.activeSelf != n.Active) go.SetActive(n.Active);
        }
        foreach (var (id, layers) in s.Animations)
        {
            var a = animators[id];
            foreach (var l in layers)
            {
                if (l.Index > 0) a.SetLayerWeight(l.Index, l.Weight);
                a.Play(l.Hash, l.Index, l.Progress);
            }
        }
        foreach (var (id, d) in s.Directors)
            if (Math.Abs(clocks[id].time - d.Time) > .001) clocks[id].time = d.Time;
        foreach (var write in fields.Plan(s, true)) write();
        Pose(playerId, s.Nodes[playerId]);
        foreach (var rig in cameraRig) Pose(rig, s.Nodes[rig]);
        Pose(cameraId, s.Nodes[cameraId]);
        Physics.SyncTransforms();
    }

    internal void Verify(Snapshot s, bool settled)
    {
        if (scene != SceneManager.GetActiveScene() || player.WasCollected || camera.WasCollected || !player || !camera)
            throw new Unsupported("Scene changed during restore");
        if (
           Vector3.Distance(player.transform.position, Position(s.Nodes[playerId])) > (settled ? .25f : .015f) ||
           Vector3.Distance(camera.transform.position, Position(s.Nodes[cameraId])) > (settled ? .4f : .02f) ||
           Quaternion.Angle(camera.transform.rotation, Rotation(s.Nodes[cameraId])) > (settled ? 8 : 1))
            throw new InvalidOperationException($"Readback settled={settled} p={player.transform.position} target={Position(s.Nodes[playerId])} camera={camera.transform.position} target={Position(s.Nodes[cameraId])} angle={Quaternion.Angle(camera.transform.rotation, Rotation(s.Nodes[cameraId]))}");
        if (!settled)
        {
            foreach (var (id, d) in s.Directors)
                if (Math.Abs(clocks[id].time - d.Time) > .002) throw new InvalidOperationException("Timeline readback failed: " + id);
            if (fields.Plan(s, false).Count + fields.Plan(s, true).Count != 0)
                throw new InvalidOperationException("Component readback failed");
            foreach (var (id, n) in s.Nodes)
                if (!transforms[id] || transforms[id].gameObject.activeSelf != n.Active ||
                   Vector3.Distance(transforms[id].position, Position(n)) > .05f ||
                   Quaternion.Angle(transforms[id].rotation, Rotation(n)) > 1f)
                    throw new InvalidOperationException("Transform readback failed: " + id);
        }
    }
}









