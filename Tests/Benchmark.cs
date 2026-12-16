using System.Diagnostics;
namespace MiSideQuickSave;

internal static class Benchmark
{
    public static void Run(string path, string build, string dir)
    {
        var store = new Store(dir, build);
        File.Copy(path, store.MainPath);
        var data = store.Load().Data;
        Console.WriteLine($"Scene={data.Scene}, nodes={data.Nodes.Count}, bytes={new FileInfo(path).Length}");
        void Measure(string label, Action run)
        {
            for (int i = 0; i < 10; i++) run();
            double[] times = new double[100];
            long start = GC.GetAllocatedBytesForCurrentThread();
            var sw = new Stopwatch();
            for (int i = 0; i < times.Length; i++)
            {
                sw.Restart(); run(); sw.Stop(); times[i] = sw.Elapsed.TotalMilliseconds;
            }
            long allocated = (GC.GetAllocatedBytesForCurrentThread() - start) / times.Length;
            Array.Sort(times);
            Console.WriteLine($"{label} n=100 median={times[49]:F3}ms p95={times[94]:F3}ms allocated={allocated}B/op");
        }
        Measure("load", () => store.Load());
        Measure("save", () => store.Save(data, false));
    }
}
