using System;
using System.Collections.Generic;
using UnityEngine;

namespace FluentUGUI.Reactive;

/// <summary>
/// 订阅与资源托管作用域。挂载到 UI 节点后，在节点销毁或显式释放时按后进先出顺序清理全部绑定。
/// </summary>
public sealed class UiScope : IDisposable
{
    private readonly List<IDisposable> _disposables = new();
    private bool _disposed;

    public bool IsDisposed => _disposed;

    public T Add<T>(T disposable) where T : IDisposable
    {
        if (disposable == null)
            return default;

        if (_disposed)
        {
            disposable.Dispose();
            return disposable;
        }

        _disposables.Add(disposable);
        return disposable;
    }

    public IDisposable OnDispose(Action callback)
    {
        if (callback == null)
            return DelegateDisposable.Empty;

        return Add(new DelegateDisposable(callback));
    }

    public UiScope CreateChild()
    {
        var child = new UiScope();
        if (_disposed)
        {
            child.Dispose();
            return child;
        }

        _disposables.Add(child);
        return child;
    }

    public void Clear()
    {
        if (_disposables.Count == 0)
            return;

        var snapshot = _disposables.ToArray();
        _disposables.Clear();

        for (int i = snapshot.Length - 1; i >= 0; i--)
            snapshot[i]?.Dispose();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Clear();
    }

    internal static UiScope AttachTo(GameObject target, UiScope scope)
    {
        if (target == null || scope == null)
            return scope;

        var guard = target.GetComponent<UiScopeGuard>() ?? target.AddComponent<UiScopeGuard>();
        guard.Track(scope);
        return scope;
    }
}

internal sealed class DelegateDisposable : IDisposable
{
    public static readonly IDisposable Empty = new DelegateDisposable(null);

    private Action _onDispose;

    public DelegateDisposable(Action onDispose)
    {
        _onDispose = onDispose;
    }

    public void Dispose()
    {
        Action action = _onDispose;
        _onDispose = null;
        action?.Invoke();
    }
}

/// <summary>
/// 挂在根/子树节点上的生命周期守卫，确保 <see cref="GameObject"/> 被销毁时自动释放关联的 <see cref="UiScope"/>。
/// </summary>
internal sealed class UiScopeGuard : MonoBehaviour
{
    private readonly List<UiScope> _scopes = new();

    public void Track(UiScope scope)
    {
        if (scope != null && !_scopes.Contains(scope))
            _scopes.Add(scope);
    }

    private void OnDestroy()
    {
        for (int i = _scopes.Count - 1; i >= 0; i--)
            _scopes[i]?.Dispose();

        _scopes.Clear();
    }
}
