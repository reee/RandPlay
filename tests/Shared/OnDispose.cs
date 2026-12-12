namespace RandPlay.Tests;

/// <summary>在 Dispose 时执行一个动作，用来写 <c>using var</c> 风格的清理代码。由各测试工程以链接方式共用。</summary>
internal sealed class OnDispose(Action action) : IDisposable
{
    private Action? _action = action;

    public void Dispose()
        => Interlocked.Exchange(ref _action, null)?.Invoke();
}
