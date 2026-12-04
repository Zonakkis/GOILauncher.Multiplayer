using System;
using System.Collections;
using System.Collections.Generic;

namespace FluentUGUI.Reactive;

public enum ListChangeKind
{
    Add,
    Insert,
    Remove,
    Replace,
    Reset
}

public readonly struct ReactiveListChange<T>
{
    public ListChangeKind Kind { get; }
    public int Index { get; }
    public T Item { get; }

    public ReactiveListChange(ListChangeKind kind, int index = -1, T item = default)
    {
        Kind = kind;
        Index = index;
        Item = item;
    }
}

/// <summary>
/// 响应式列表，配合 <c>ForEach</c> 驱动动态行增删与整表刷新。
/// </summary>
public sealed class ReactiveList<T> : IEnumerable<T>
{
    private readonly List<T> _items = new();
    private readonly List<Action<ReactiveListChange<T>>> _listeners = new();

    public ReactiveList()
    {
    }

    public ReactiveList(IEnumerable<T> initialItems)
    {
        if (initialItems != null)
            _items.AddRange(initialItems);
    }

    public int Count => _items.Count;

    public T this[int index]
    {
        get => _items[index];
        set
        {
            _items[index] = value;
            Emit(new ReactiveListChange<T>(ListChangeKind.Replace, index, value));
        }
    }

    public void Add(T item)
    {
        int index = _items.Count;
        _items.Add(item);
        Emit(new ReactiveListChange<T>(ListChangeKind.Add, index, item));
    }

    public void Insert(int index, T item)
    {
        _items.Insert(index, item);
        Emit(new ReactiveListChange<T>(ListChangeKind.Insert, index, item));
    }

    public bool Remove(T item)
    {
        int index = _items.IndexOf(item);
        if (index < 0)
            return false;

        RemoveAt(index);
        return true;
    }

    public void RemoveAt(int index)
    {
        T removed = _items[index];
        _items.RemoveAt(index);
        Emit(new ReactiveListChange<T>(ListChangeKind.Remove, index, removed));
    }

    public void ReplaceAll(IEnumerable<T> items)
    {
        _items.Clear();
        if (items != null)
            _items.AddRange(items);

        Emit(new ReactiveListChange<T>(ListChangeKind.Reset));
    }

    public void Clear()
    {
        if (_items.Count == 0)
            return;

        _items.Clear();
        Emit(new ReactiveListChange<T>(ListChangeKind.Reset));
    }

    public IDisposable Subscribe(Action<ReactiveListChange<T>> listener)
    {
        if (listener == null)
            throw new ArgumentNullException(nameof(listener));

        _listeners.Add(listener);
        return new DelegateDisposable(() => _listeners.Remove(listener));
    }

    public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private void Emit(ReactiveListChange<T> change)
    {
        if (_listeners.Count == 0)
            return;

        Action<ReactiveListChange<T>>[] snapshot = _listeners.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
            snapshot[i]?.Invoke(change);
    }
}
