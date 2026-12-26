using System.Reflection;
using System.Text;

namespace ThingsSimulator.Tests.Infrastructure;

/// <summary>
/// Golden 报文样本库。每个 Golden/*.txt 文件行格式为 "样本名=HEX 报文"，# 开头为注释。
/// 样本来源为协议标准报文与真实设备抓包（已在注释中标注出处）。
/// </summary>
public static class GoldenSamples
{
    private static readonly Dictionary<string, byte[]> Cache = Load();

    private static Dictionary<string, byte[]> Load()
    {
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var dir = Path.Combine(AppContext.BaseDirectory, "Golden");
        if (!Directory.Exists(dir)) return result;

        foreach (var file in Directory.EnumerateFiles(dir, "*.txt", SearchOption.AllDirectories))
        {
            foreach (var raw in File.ReadAllLines(file, Encoding.UTF8))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                var name = line[..eq].Trim();
                var hex = line[(eq + 1)..].Split('#')[0].Trim();
                result[name] = Hex.Parse(hex);
            }
        }
        return result;
    }

    public static IReadOnlyCollection<string> Names => Cache.Keys;
    public static byte[] Get(string name) =>
        Cache.TryGetValue(name, out var bytes) ? bytes.ToArray() : throw new KeyNotFoundException($"Golden 样本不存在：{name}");
    public static IEnumerable<object[]> TheoryData() => Cache.Select(kv => new object[] { kv.Key, kv.Value });

    public static byte[] FromResource(string relativePath)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var s = asm.GetManifestResourceStream(relativePath)
            ?? throw new FileNotFoundException($"嵌入资源不存在：{relativePath}");
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }
}
