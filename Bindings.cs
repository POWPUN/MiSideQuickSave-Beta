using System.Reflection;
using System.Text.Json;
using UnityEngine;

namespace MiSideQuickSave;

// Only generated, writable IL2CPP field wrappers in this list can be changed.
internal sealed class Bindings
{
    static readonly Dictionary<Type, PropertyInfo[]> Cache = new();
    readonly Dictionary<string, (Component Object, PropertyInfo[] Members)> entries = new();
    internal void Add<T>(string id, T obj, string fields) where T : Component
    {
        if (!Cache.TryGetValue(typeof(T), out var members))
        {
            members = fields.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(name =>
            {
                var p = typeof(T).GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                if (p == null || !p.CanRead || !p.CanWrite ||
                   !(p.PropertyType.IsEnum || p.PropertyType == typeof(float) ||
                     p.PropertyType == typeof(int) || p.PropertyType == typeof(bool)))
                    throw new InvalidDataException($"Unexpected interop property {typeof(T)}.{name}");
                return p;
            }).ToArray();
            Cache.Add(typeof(T), members);
            Plugin.LogFile.LogInfo($"Discovered {typeof(T).Name}: {fields}");
        }
        entries.Add(id, (obj, members));
    }

    internal void Capture(Snapshot s)
    {
        foreach (var (id, e) in entries)
            s.Fields.Add(id, e.Members.ToDictionary(p => p.Name, p => JsonSerializer.SerializeToElement(p.GetValue(e.Object), p.PropertyType)));
    }
    internal List<Action> Plan(Snapshot s, bool player)
    {
        var result = new List<Action>();
        if (entries.Count != s.Fields.Count) throw new Unsupported("Component count changed");
        foreach (var (id, e) in entries)
        {
            if ((e.Object is PlayerMove || e.Object is Camera) != player) continue;
            if (!s.Fields.TryGetValue(id, out var values) || values.Count != e.Members.Length)
                throw new Unsupported("Component mismatch: " + id);
            foreach (var p in e.Members)
            {
                var element = values[p.Name];
                object v;
                if (p.PropertyType == typeof(float)) v = element.GetSingle();
                else if (p.PropertyType == typeof(int)) v = element.GetInt32();
                else if (p.PropertyType == typeof(bool)) v = element.GetBoolean();
                else v = Enum.ToObject(p.PropertyType, element.GetInt32());
                if (p.Name == "fieldOfView" && ((float)v <= 0 || (float)v >= 180)) throw new InvalidDataException("Invalid field of view");
                if (v == null || v is float x && !float.IsFinite(x) ||
                    p.PropertyType.IsEnum && !Enum.IsDefined(p.PropertyType, v)) throw new InvalidDataException(id);
                if (!Equals(v, p.GetValue(e.Object))) result.Add(() => p.SetValue(e.Object, v));
            }
        }
        return result;
    }
}
internal class Unsupported : Exception
{
    internal Unsupported(string reason) : base(reason) { }
}

internal sealed class Pending : Unsupported { internal Pending(string reason) : base(reason) { } }
