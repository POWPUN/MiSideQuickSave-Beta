using System.Text.Json;

namespace MiSideQuickSave;

internal sealed class Snapshot
{
    public int Version { get; set; } = 1;
    public string Build { get; set; } = "";
    public string Scene { get; set; } = "";
    public string Path { get; set; } = "";
    public int Index { get; set; }
    public DateTime SavedUtc { get; set; } = DateTime.UtcNow;
    public string Player { get; set; } = "";
    public string Camera { get; set; } = "";
    public string Held { get; set; } = "";
    public List<string> Inventory { get; set; } = new();
    public Dictionary<string, Node> Nodes { get; set; } = new();
    public Dictionary<string, Dictionary<string, JsonElement>> Fields { get; set; } = new();
    public Dictionary<string, List<Layer>> Animations { get; set; } = new();
    public Dictionary<string, ClockState> Directors { get; set; } = new();

    public void Check(string expected)
    {
        if (Nodes == null || Fields == null || Inventory == null || Animations == null || Directors == null ||
            string.IsNullOrEmpty(Player) || string.IsNullOrEmpty(Camera) || string.IsNullOrEmpty(expected) ||
            Version != 1 || Build != expected || Index < 0 || string.IsNullOrWhiteSpace(Scene) ||
            string.IsNullOrWhiteSpace(Path) || Player == Camera || !Nodes.ContainsKey(Player) ||
            !Nodes.ContainsKey(Camera) || Nodes.Count > 16000 || Fields.Count > 32000 ||
            Inventory.Count > 512 || Inventory.Any(string.IsNullOrEmpty) || Held == null ||
            Animations.Count > 2048 || Directors.Count > 2048 || SavedUtc == default)
            throw new InvalidDataException("Invalid snapshot or incompatible game/schema");
        foreach (var (id, n) in Nodes)
        {
            if (n == null || n.Pose == null || id.Length is 0 or > 4096 || n.Pose.Length != 7 || n.Pose.Any(x => !float.IsFinite(x) || Math.Abs(x) > 1000000) ||
                Math.Abs(n.Pose.Skip(3).Sum(x => x * x) - 1) > .01 ||
                (n.Motion != null && (n.Kinematic || n.Motion.Length != 6 || n.Motion.Any(x => !float.IsFinite(x) || Math.Abs(x) > 100000))))
                throw new InvalidDataException("Invalid transform: " + id);
        }
        foreach (var pair in Fields)
        {
            if (pair.Key.Length is 0 or > 4352 || pair.Value == null || pair.Value.Count is 0 or > 128)
                throw new InvalidDataException("Invalid component");
            foreach (var (name, value) in pair.Value)
            {
                if (name.Length is 0 or > 128 || !(value.ValueKind is JsonValueKind.True or JsonValueKind.False ||
                    value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out float f) && float.IsFinite(f) && Math.Abs(f) < 1e10f))
                    throw new InvalidDataException("Invalid field");
            }
        }
        foreach (var a in Animations.Values)
            if (a == null || a.Count > 64 || a.Any(l => l == null || l.Index is < 0 or >= 64 || !float.IsFinite(l.Progress) || !float.IsFinite(l.Weight) || l.Weight is < 0 or > 1 || l.Hash == 0) || a.Select(l => l.Index).Distinct().Count() != a.Count)
                throw new InvalidDataException("Invalid animation");
        foreach (var d in Directors.Values)
            if (d == null || d.Playing || string.IsNullOrEmpty(d.Asset) || !double.IsFinite(d.Time) || d.Time < 0) throw new InvalidDataException("Invalid clock");
    }
}
internal record Node(float[] Pose, bool Active, float[]? Motion, bool Kinematic);
internal record Layer(int Index, int Hash, float Progress, float Weight);
internal record ClockState(string Asset, double Time, bool Playing);

