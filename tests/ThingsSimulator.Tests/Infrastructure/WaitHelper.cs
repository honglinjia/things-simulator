using System.Diagnostics;
using Xunit;

namespace ThingsSimulator.Tests.Infrastructure;

/// <summary>异步链路测试用的条件等待器，避免固定 Sleep 造成的偶发失败。</summary>
public static class WaitHelper
{
    public static async Task<bool> UntilAsync(Func<bool> condition, TimeSpan timeout, TimeSpan? poll = null)
    {
        var interval = poll ?? TimeSpan.FromMilliseconds(10);
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            if (condition()) return true;
            await Task.Delay(interval);
        }
        return condition();
    }

    public static Task<bool> UntilAsync(Func<bool> condition, int timeoutMs = 2000) =>
        UntilAsync(condition, TimeSpan.FromMilliseconds(timeoutMs));

    public static async Task AssertUntilAsync(Func<bool> condition, string message, int timeoutMs = 2000)
    {
        if (!await UntilAsync(condition, timeoutMs))
            Assert.Fail(message);
    }
}
