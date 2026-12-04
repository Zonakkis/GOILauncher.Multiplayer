using System;
using System.Collections.Generic;

namespace FluentUGUI.Reactive;

/// <summary>
/// 派生只读信号。仅在存在下游订阅者时挂载上游订阅；无订阅者时自动解除上游引用，避免派生链内存泄漏。
/// </summary>
public sealed class Computed<T> : ISignal<T>
{
    private readonly Func<T> _compute;
    private readonly Func<Action, IDisposable> _subscribeUpstream;
    private readonly IEqualityComparer<T> _comparer;
    private readonly List<Action<T>> _listeners = new();

    private IDisposable _upstreamSubscription;
    private T _cachedValue;
    private bool _isActive;

    internal Computed(
        Func<T> compute,
        Func<Action, IDisposable> subscribeUpstream,
        IEqualityComparer<T> comparer = null)
    {
        _compute = compute ?? throw new ArgumentNullException(nameof(compute));
        _subscribeUpstream = subscribeUpstream ?? throw new ArgumentNullException(nameof(subscribeUpstream));
        _comparer = comparer ?? EqualityComparer<T>.Default;
    }

    public T Value => _isActive ? _cachedValue : _compute();

    public IDisposable Subscribe(Action<T> listener, bool emitImmediately = true)
    {
        if (listener == null)
            throw new ArgumentNullException(nameof(listener));

        if (!_isActive)
            Activate();

        _listeners.Add(listener);
        if (emitImmediately)
            listener(_cachedValue);

        return new DelegateDisposable(() =>
        {
            _listeners.Remove(listener);
            if (_listeners.Count == 0 && _isActive)
                Deactivate();
        });
    }

    private void Activate()
    {
        _cachedValue = _compute();
        _isActive = true;
        _upstreamSubscription = _subscribeUpstream(OnUpstreamChanged);
    }

    private void Deactivate()
    {
        _isActive = false;
        IDisposable sub = _upstreamSubscription;
        _upstreamSubscription = null;
        sub?.Dispose();
    }

    private void OnUpstreamChanged()
    {
        if (!_isActive)
            return;

        T next = _compute();
        if (_comparer.Equals(_cachedValue, next))
            return;

        _cachedValue = next;
        Action<T>[] snapshot = _listeners.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
            snapshot[i]?.Invoke(next);
    }
}
