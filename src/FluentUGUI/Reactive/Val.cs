using System;

namespace FluentUGUI.Reactive;

/// <summary>
/// 统一接受静态值或 <see cref="ISignal{T}"/> 的参数包装，让控件 API 无需为静态/响应式写双份重载。
/// </summary>
public readonly struct Val<T>
{
    private readonly T _staticValue;
    private readonly ISignal<T> _signal;

    public Val(T value)
    {
        _staticValue = value;
        _signal = null;
    }

    public Val(ISignal<T> signal)
    {
        _staticValue = default;
        _signal = signal;
    }

    public bool IsReactive => _signal != null;

    public T Current => _signal != null ? _signal.Value : _staticValue;

    public void Bind(UiScope scope, Action<T> apply)
    {
        if (apply == null)
            return;

        if (_signal != null)
            _signal.Bind(scope, apply, emitImmediately: true);
        else
            apply(_staticValue);
    }

    public static implicit operator Val<T>(T value) => new(value);

    public static implicit operator Val<T>(Signal<T> signal) => new(signal);

    public static implicit operator Val<T>(Computed<T> computed) => new(computed);

    public static Val<T> From(ISignal<T> signal) => new(signal);
}
