using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>
/// 页面工厂注册表。新增协议时，在 App 启动处注册一组 (协议, 角色) → ViewModel 的映射，
/// 主窗口菜单与标签页逻辑无需改动。
/// </summary>
public static class ViewModelFactory
{
    private static readonly Dictionary<(ProtocolKind Kind, StationRole Role), Func<IProtocolSession, SessionTabViewModel>>
        Registry = new();

    public static void Register(
        ProtocolKind kind,
        StationRole role,
        Func<IProtocolSession, SessionTabViewModel> factory) =>
        Registry[(kind, role)] = factory;

    public static SessionTabViewModel Create(ProtocolVariant variant, IProtocolSession session)
    {
        if (!Registry.TryGetValue((variant.Kind, variant.Role), out var factory))
            throw new NotSupportedException($"未注册页面工厂：{variant.Title}");
        var vm = factory(session);
        vm.Variant = variant;
        return vm;
    }
}
