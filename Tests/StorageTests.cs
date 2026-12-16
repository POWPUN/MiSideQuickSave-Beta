using MiSideQuickSave;
using System.Text.Json;

string temp = Path.Combine(Path.GetTempPath(), "MiSideQS-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
void Expect(bool pass, string reason)
{
    if (!pass) throw new Exception(reason);
    Console.WriteLine("PASS " + reason);
}
bool Rejected(Action action)
{
    try { action(); return false; }
    catch (InvalidDataException) { return true; }
    catch (AggregateException) { return true; }
}
try
{
    if (args.Length == 2) { Benchmark.Run(args[0], args[1], temp); return; }
    var s = new Snapshot { Build = "a", Scene = "Test", Path = "Test.unity", Index = 1, Player = "P", Camera = "C" };
    s.Nodes["P"] = s.Nodes["C"] = new Node(new float[] { 0, 1, 2, 0, 0, 0, 1 }, true, null, false);
    s.Fields["P"] = new() { ["angle"] = JsonSerializer.SerializeToElement(2.5f) };
    var f = new Store(temp, "a");
    Expect(Rejected(() => f.Load()), "missing slot");
    f.Save(s, false);
    Expect(f.Load().Data.Fields["P"]["angle"].GetSingle() == 2.5f, "JSON roundtrip");
    s.Index = 2; f.Save(s, true);
    Expect(File.ReadAllBytes(f.MainPath)[0] == 31 && f.Load().Data.Index == 2, "gzip roundtrip");
    Expect(Rejected(() => new Store(temp, "b").Load()), "incompatible build");
    File.WriteAllText(f.MainPath, "{");
    Expect(f.Load() is { Backup: true, Data.Index: 1 }, "truncation and recovery");
    s.Index = 3; f.Save(s, false);
    Expect(f.Load() is { Backup: false, Data.Index: 3 }, "save after corruption");
    File.WriteAllText(f.MainPath, File.ReadAllText(f.MainPath).Replace("\"Index\":3", "\"Index\":4"));
    Expect(f.Load() is { Backup: true, Data.Index: 1 }, "checksum and preservation of healthy backup");
    File.WriteAllText(f.BackupPath, "broken");
    Expect(Rejected(() => f.Load()), "both files damaged");
    s.Version++;
    Expect(Rejected(() => f.Save(s, false)), "schema mismatch");
    s.Version--; s.Nodes["P"].Pose[2] = float.NaN;
    Expect(Rejected(() => f.Save(s, false)), "invalid coordinate");
    s.Nodes["P"].Pose[2] = 2;
    s.Nodes["P"].Pose[0] = float.MaxValue;
    Expect(Rejected(() => s.Check("a")), "extreme transform");
    s.Nodes["P"].Pose[0] = 0;
    s.Fields["P"]["angle"] = JsonSerializer.SerializeToElement("invalid");
    Expect(Rejected(() => s.Check("a")), "unexpected field type");
    s.Fields["P"]["angle"] = JsonSerializer.SerializeToElement(25);
    s.Animations["P"] = new() { new Layer(0, 1, 0, .5f), new Layer(0, 2, 0, .5f) };
    Expect(Rejected(() => s.Check("a")), "duplicate layer");
    s.Animations.Clear();
    s.Directors["D"] = new ClockState("timeline", 1, true);
    Expect(Rejected(() => s.Check("a")), "active director");
    s.Directors.Clear();
    f.Save(s, true);
    var compressed = File.ReadAllBytes(f.MainPath);
    File.WriteAllBytes(f.MainPath, compressed[..^1]);
    Expect(Rejected(() => f.Load()), "truncated gzip");
    File.WriteAllBytes(f.MainPath, new byte[] { 31, 139, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 255, 255, 255, 255 });
    Expect(Rejected(() => f.Load()), "excessive decompression size");
    f.Save(s, false);
    var clean = File.ReadAllBytes(f.MainPath);
    File.AppendAllText(f.MainPath, "{}");
    Expect(Rejected(() => f.Load()), "trailing content");
    File.WriteAllBytes(f.MainPath, clean);
    using (var file = new FileStream(f.MainPath, FileMode.Open, FileAccess.Read, FileShare.None))
        try { f.Save(s, false); throw new Exception("locked file overwritten"); } catch (IOException) { }
    Expect(File.ReadAllBytes(f.MainPath).SequenceEqual(clean) && !Directory.EnumerateFiles(temp, "*.tmp").Any(), "locked save preserved");
    // Valid checksum alone must never authorize an incomplete payload.
    void CheckEnvelope(string raw, string label)
    {
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw)));
        File.WriteAllText(f.MainPath, "{\"SHA256\":\"" + hash + "\",\"Snapshot\":" + raw + "}");
        Expect(Rejected(() => f.Load()), label);
    }
    var payload = JsonSerializer.Serialize(s);
    CheckEnvelope(payload.Replace("\"Version\":1,", ""), "required schema version");
    CheckEnvelope(payload.Replace("\"Version\":1,", "\"Version\":1,\"Version\":1,"), "duplicate schema version");
    CheckEnvelope(payload.Replace("\"Build\":\"a\"", "\"Build\":\"other\""), "foreign build with valid hash");
    CheckEnvelope(payload.Replace("\"Inventory\":[]", "\"Inventory\":null"), "null collection");
    File.WriteAllBytes(f.MainPath, clean);

    foreach (var (w, h) in new[] { (320, 200), (640, 400), (960, 540), (1280, 720), (1920, 1080), (3440, 1440), (3840, 2160) })
    {
        var b = NoticeLayout.For(w, h);
        Expect(b.Left >= 0 && b.Top >= 0 && b.Left + b.Width <= w && b.Top + b.Height <= h && b.Height >= b.Font * 3 && b.Width >= b.Font * 23, $"UI bounds {w}x{h}");
    }

    Expect(!Directory.EnumerateFiles(temp, "*.tmp").Any(), "no orphan temporary files");
}
finally { Directory.Delete(temp, true); }



