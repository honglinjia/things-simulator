namespace ThingsSimulator.Core.Models;

/// <summary>
/// 工程文件：一次联调场景的完整快照。JSON 格式，可手工编辑、可进版本库。
/// 只保存页面配置与点表，不保存运行态（报文、实时值、连接状态）。
/// </summary>
public sealed class ProjectDocument
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    public string Name { get; set; } = "未命名工程";

    public DateTime SavedAt { get; set; } = DateTime.Now;

    /// <summary>上次保存到哪个文件；自动恢复后「保存」仍写回原工程。</summary>
    public string? SourcePath { get; set; }

    /// <summary>会话顺序即标签页顺序。主页不持久化。</summary>
    public List<SessionDocument> Sessions { get; set; } = new();

    /// <summary>新建工程时的初始内容。</summary>
    public static ProjectDocument CreateNew() => new() { Name = "未命名工程" };
}

/// <summary>一个标签页的存档：协议配置（含点表）+ 页内视图状态。</summary>
public sealed class SessionDocument
{
    public SessionDocument() { }

    public SessionDocument(SessionConfig config, bool trendView = false)
    {
        Config = config;
        TrendView = trendView;
    }

    public SessionConfig Config { get; set; } = null!;

    public bool TrendView { get; set; }
}
