using System;

namespace FluentUGUI.Reactive;

/// <summary>
/// 只读响应式信号，保存当前值并在变化时通知订阅者。
/// </summary>
public interface ISignal<T>
{
    T Value { get; }

    /// <summary>
    /// 订阅值变化。<paramref name="emitImmediately"/> 为 true 时立即用当前值触发一次。
    /// </summary>
    IDisposable Subscribe(Action<T> listener, bool emitImmediately = true);
}
