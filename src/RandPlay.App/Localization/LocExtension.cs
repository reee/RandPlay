using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace RandPlay.App.Localization;

/// <summary>
/// XAML 中的文案标记扩展，例如 <c>{loc:LocExtension Key=Common.OK}</c>。
/// 返回一个绑定，界面语言切换时目标属性自动更新（功能规格 FR-7.4）。
/// 订阅按目标归属的窗口作用域管理：窗口关闭时一并解除，反复打开的窗口（如设置对话框）不再累积泄漏。
/// </summary>
public sealed class LocExtension
{
    public string Key { get; set; } = "";

    /// <summary>在 XAML 加载时被调用。返回 <see cref="Avalonia.Data.BindingBase"/> 以支持动态更新。</summary>
    public object ProvideValue(IServiceProvider serviceProvider)
    {
        var source = new LocalizedBindingSource(LocalizationService.Instance, Key);
        AttachLifetimeStop(source, serviceProvider);
        return source.ToBinding();
    }

    // 目标对象决定激活时机与停止时机：窗口在关闭时停止，可视元素等挂进 TopLevel 后激活；
    // 拿不到目标或目标不是可视元素时没有确定的生命周期，立即激活（沿用旧行为）。
    private static void AttachLifetimeStop(LocalizedBindingSource source, IServiceProvider serviceProvider)
    {
        if (serviceProvider.GetService(typeof(IProvideValueTarget)) is not IProvideValueTarget valueTarget)
        {
            source.Activate();
            return;
        }

        switch (valueTarget.TargetObject)
        {
            case Window window:
                AttachToTopLevel(source, window);
                break;
            case Visual visual:
                HookVisualLifetimeActivation(visual, source);
                break;
            default:
                source.Activate();
                break;
        }
    }

    // 可视元素在 XAML 加载时可能还没挂到可视树上：挂进 TopLevel 前不激活语言订阅，
    // 免得从未挂载的元素（例如未使用的模板内容）一直订阅着语言事件。首次挂上后解析所属
    // TopLevel 并撤销附着监听；窗口关闭时停止，弹出层（如菜单）没有窗口关闭钩子，随应用存活。
    // 不监听 DetachedFromVisualTree——菜单项收起时会脱离可视树，但之后还要复用。
    private static void HookVisualLifetimeActivation(Visual visual, LocalizedBindingSource source)
    {
        if (TopLevel.GetTopLevel(visual) is { } topLevel)
        {
            AttachToTopLevel(source, topLevel);
            return;
        }

        void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            if (TopLevel.GetTopLevel(visual) is not { } attachedTopLevel)
            {
                return;
            }

            visual.AttachedToVisualTree -= OnAttached;
            AttachToTopLevel(source, attachedTopLevel);
        }

        visual.AttachedToVisualTree += OnAttached;
    }

    private static void AttachToTopLevel(LocalizedBindingSource source, TopLevel topLevel)
    {
        source.Activate();
        if (topLevel is Window window)
        {
            window.Closed += (_, _) => source.Stop();
        }
    }

    /// <summary>
    /// 作用域化的文案订阅源：观察者先被记下并立即拿到当前文案，但不马上挂到语言事件上；
    /// 只有 <see cref="Activate"/> 之后才经由 <see cref="LocalizationService.Observe"/> 建立语言订阅，
    /// 并跟踪返回的 <see cref="IDisposable"/>。从未激活的源不会给语言事件增加处理器（AUD-05）。
    /// <see cref="Stop"/> 一次性解除全部订阅并清空观察者，之后的新订阅拿到初始值后立刻结束。
    /// </summary>
    internal sealed class LocalizedBindingSource(LocalizationService service, string key) : IObservable<string>
    {
        private readonly List<Entry> _entries = [];
        private bool _activated;
        private bool _stopped;

        public IDisposable Subscribe(IObserver<string> observer)
        {
            ArgumentNullException.ThrowIfNull(observer);

            var entry = new Entry(observer);
            if (_stopped)
            {
                // Stop 之后的订阅只拿当前初值，不再建立语言订阅。
                observer.OnNext(service[key]);
                return new Unsubscriber(this, entry);
            }

            _entries.Add(entry);
            if (_activated)
            {
                Connect(entry);
            }
            else
            {
                // 尚未激活（目标还没挂到可视树或窗口上）：先给初值，等 Activate 再接语言变化。
                observer.OnNext(service[key]);
            }

            return new Unsubscriber(this, entry);
        }

        /// <summary>
        /// 为当前所有观察者建立语言订阅并立即刷新为当前语言的文案。幂等；Stop 之后忽略。
        /// </summary>
        public void Activate()
        {
            if (_stopped || _activated)
            {
                return;
            }

            _activated = true;
            foreach (Entry entry in _entries)
            {
                Connect(entry);
            }
        }

        /// <summary>解除经此建立的订阅并清空观察者；幂等。</summary>
        public void Stop()
        {
            if (_stopped)
            {
                return;
            }

            _stopped = true;
            foreach (Entry entry in _entries)
            {
                entry.DisposeSubscription();
            }

            _entries.Clear();
        }

        // Observe 在订阅时立即给出当前文案，所以 Activate 时也能刷新订阅与激活之间发生的变化。
        private void Connect(Entry entry)
            => entry.Subscription = service.Observe(key).Subscribe(entry.Observer);

        private void Release(Entry entry)
        {
            entry.DisposeSubscription();
            _entries.Remove(entry);
        }

        private sealed class Entry(IObserver<string> observer)
        {
            public IObserver<string> Observer { get; } = observer;

            public IDisposable? Subscription { get; set; }

            public void DisposeSubscription()
            {
                IDisposable? subscription = Subscription;
                Subscription = null;
                subscription?.Dispose();
            }
        }

        private sealed class Unsubscriber(LocalizedBindingSource owner, Entry entry) : IDisposable
        {
            private int _disposed;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                {
                    owner.Release(entry);
                }
            }
        }
    }
}
