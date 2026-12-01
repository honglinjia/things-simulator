using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Core.Services;

/// <summary>
/// JSON 源生成上下文：AOT 单文件发布下不使用反射序列化。
/// 新增协议配置类型时，除在 SessionConfig 上加 JsonDerivedType，还要在这里加一行。
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ProjectDocument))]
[JsonSerializable(typeof(SessionConfig))]
[JsonSerializable(typeof(Iec60870Config))]
[JsonSerializable(typeof(Iec102Config))]
[JsonSerializable(typeof(Iec103Config))]
[JsonSerializable(typeof(Dlt719Config))]
[JsonSerializable(typeof(Dlt667Config))]
[JsonSerializable(typeof(ModbusConfig))]
[JsonSerializable(typeof(RawSerialConfig))]
[JsonSerializable(typeof(Dlt645Config))]
internal partial class ProjectJsonContext : JsonSerializerContext;

/// <summary>工程文件的读写与自动恢复快照。异常信息面向工程师，不抛出裸 JsonException。</summary>
public static class ProjectStore
{
    /// <summary>退出时写入、启动时恢复的快照位置（与工程文件分开，不覆盖用户保存的工程）。</summary>
    public static string AutoSavePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ThingsSimulator", "last-session.json");

    public static string Serialize(ProjectDocument document) =>
        JsonSerializer.Serialize(document, ProjectJsonContext.Default.ProjectDocument);

    public static ProjectDocument Deserialize(string json)
    {
        ProjectDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(json, ProjectJsonContext.Default.ProjectDocument);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"工程文件格式错误：{ex.Message}", ex);
        }

        if (document is null)
            throw new InvalidDataException("工程文件为空，无法打开。");
        if (document.Version != ProjectDocument.CurrentVersion)
            throw new InvalidDataException(
                $"工程版本不兼容：文件版本 {document.Version}，当前支持 {ProjectDocument.CurrentVersion}。");

        document.Sessions ??= new List<SessionDocument>();
        foreach (var session in document.Sessions)
        {
            if (session?.Config is null)
                throw new InvalidDataException("工程中存在缺少配置的会话，已停止打开。");
            session.Config.Points ??= new List<PointItem>();
        }
        return document;
    }

    public static void Save(string path, ProjectDocument document)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, Serialize(document), new UTF8Encoding(false));
    }

    public static ProjectDocument Load(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"找不到工程文件：{path}", path);
        return Deserialize(File.ReadAllText(path, Encoding.UTF8));
    }

    /// <summary>自动保存失败不应阻断退出，这里吞掉异常，由调用方决定是否提示。</summary>
    public static bool TryAutoSave(ProjectDocument document)
    {
        try { Save(AutoSavePath, document); return true; }
        catch { return false; }
    }

    public static ProjectDocument? TryRestoreAutoSave()
    {
        try { return File.Exists(AutoSavePath) ? Load(AutoSavePath) : null; }
        catch { return null; }
    }
}
