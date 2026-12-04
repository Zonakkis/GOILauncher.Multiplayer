using System;
using FluentUGUI.Reactive;
using UnityEngine;

namespace FluentUGUI.Core;

/// <summary>
/// 已挂载到 UGUI 层级中的节点句柄，可用于访问原生 <see cref="GameObject"/> 或主动释放子树。
/// </summary>
public sealed class MountedNode : IDisposable
{
    public GameObject GameObject { get; }
    public RectTransform RectTransform { get; }
    public UiScope Scope { get; }

    public MountedNode(GameObject gameObject, UiScope scope)
    {
        GameObject = gameObject;
        RectTransform = gameObject != null ? gameObject.GetComponent<RectTransform>() : null;
        Scope = scope;
    }

    public void Dispose()
    {
        Scope?.Dispose();
        if (GameObject != null)
            UnityEngine.Object.Destroy(GameObject);
    }
}
