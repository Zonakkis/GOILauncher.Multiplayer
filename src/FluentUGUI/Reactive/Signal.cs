using System;
using System.Collections.Generic;

namespace FluentUGUI.Reactive;

/// <summary>
/// 可变响应式信号。赋值时按 <see cref="IEqualityComparer{T}"/> 去重，仅在值实际改变时广播。
/// </summary>
public sealed class Signal<T> : ISignal<T>
{
    private readonly List<Action<T>> _listeners = new();
    private readonly IEqualityComparer<T> _comparer;
    private T _value;

    public Signal(T initialValue = default, IEqualityComparer<T> comparer = null)
    {
        _value = initialValue;
        _comparer = comparer ?? EqualityComparer<T>.Default;
    }

    public T Value
    {
        get => _value;
        set => Set(value);
    }

    public int SubscriberCount => _listeners.Count;

    public bool Set(T newValue)
    {
        if (_comparer.Equals(_value, newValue))
            return false;

        _value = newValue;
        Notify();
        return true;
    }

    public bool Update(Func<T, T> updater)
    {
        if (updater == null)
            throw new ArgumentNullException(nameof(updater));

        return Set(updater(_value));
    }

    /// <summary>强制向当前所有订阅者广播一次当前值。</summary>
    public void Notify()
    {
        if (_listeners.Count == 0)
            return;

        Action<T>[] snapshot = _listeners.ToArray();
        T current = _value;
        for (int i = 0; i < snapshot.Length; i++)
            snapshot[i]?.Invoke(current);
    }

    public IDisposable Subscribe(Action<T> listener, bool emitImmediately = true)
    {
        if (listener == null)
            throw new ArgumentNullException(nameof(listener));

        _listeners.Add(listener);
        if (emitImmediately)
            listener(_value);

        return new DelegateDisposable(() => _listeners.Remove(listener));
    }
}

public static class Signal
{
    public static Signal<T> Of<T>(T initialValue = default, IEqualityComparer<T> comparer = null)
    {
        return new Signal<T>(initialValue, comparer);
    }

    public static Computed<TResult> Combine<T1, T2, TResult>(
        ISignal<T1> first,
        ISignal<T2> second,
        Func<T1, T2, TResult> selector,
        IEqualityComparer<TResult> comparer = null)
    {
        if (first == null) throw new ArgumentNullException(nameof(first));
        if (second == null) throw new ArgumentNullException(nameof(second));
        if (selector == null) throw new ArgumentNullException(nameof(selector));

        return new Computed<TResult>(
            () => selector(first.Value, second.Value),
            onUpstream =>
            {
                IDisposable d1 = first.Subscribe(_ => onUpstream(), emitImmediately: false);
                IDisposable d2 = second.Subscribe(_ => onUpstream(), emitImmediately: false);
                return new DelegateDisposable(() =>
                {
                    d2.Dispose();
                    d1.Dispose();
                });
            },
            comparer);
    }

    public static Computed<TResult> Combine<T1, T2, T3, TResult>(
        ISignal<T1> first,
        ISignal<T2> second,
        ISignal<T3> third,
        Func<T1, T2, T3, TResult> selector,
        IEqualityComparer<TResult> comparer = null)
    {
        if (first == null) throw new ArgumentNullException(nameof(first));
        if (second == null) throw new ArgumentNullException(nameof(second));
        if (third == null) throw new ArgumentNullException(nameof(third));
        if (selector == null) throw new ArgumentNullException(nameof(selector));

        return new Computed<TResult>(
            () => selector(first.Value, second.Value, third.Value),
            onUpstream =>
            {
                IDisposable d1 = first.Subscribe(_ => onUpstream(), emitImmediately: false);
                IDisposable d2 = second.Subscribe(_ => onUpstream(), emitImmediately: false);
                IDisposable d3 = third.Subscribe(_ => onUpstream(), emitImmediately: false);
                return new DelegateDisposable(() =>
                {
                    d3.Dispose();
                    d2.Dispose();
                    d1.Dispose();
                });
            },
            comparer);
    }
}

public static class SignalExtensions
{
    public static Computed<TResult> Select<T, TResult>(
        this ISignal<T> source,
        Func<T, TResult> selector,
        IEqualityComparer<TResult> comparer = null)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (selector == null) throw new ArgumentNullException(nameof(selector));

        return new Computed<TResult>(
            () => selector(source.Value),
            onUpstream => source.Subscribe(_ => onUpstream(), emitImmediately: false),
            comparer);
    }

    public static IDisposable Bind<T>(this ISignal<T> source, UiScope scope, Action<T> listener, bool emitImmediately = true)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (scope == null) throw new ArgumentNullException(nameof(scope));
        if (listener == null) throw new ArgumentNullException(nameof(listener));

        return scope.Add(source.Subscribe(listener, emitImmediately));
    }
}
