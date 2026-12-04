using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FluentUGUI.Graphics;

/// <summary>
/// 轻量按压缩放反馈组件。
/// 刻意不实现 <see cref="IDragHandler"/> / <see cref="IScrollHandler"/>，避免像 EventTrigger 那样截获外层 ScrollRect 的滑动或滚轮事件。
/// </summary>
public sealed class PressFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    public RectTransform Target;
    public Selectable GuardSelectable;
    public float PressedScale = 0.97f;

    private Vector3 _baseScale = Vector3.one;
    private bool _hasBaseScale;
    private bool _isPressed;

    private void OnEnable()
    {
        ResetScale();
    }

    private void OnDisable()
    {
        ResetScale();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (GuardSelectable != null && !GuardSelectable.IsInteractable())
            return;

        RectTransform target = Target != null ? Target : transform as RectTransform;
        if (target == null)
            return;

        if (!_hasBaseScale)
        {
            _baseScale = target.localScale;
            _hasBaseScale = true;
        }

        _isPressed = true;
        target.localScale = _baseScale * PressedScale;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        ResetScale();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (_isPressed)
            ResetScale();
    }

    private void ResetScale()
    {
        if (!_isPressed)
            return;

        _isPressed = false;
        RectTransform target = Target != null ? Target : transform as RectTransform;
        if (target != null && _hasBaseScale)
            target.localScale = _baseScale;
    }
}
