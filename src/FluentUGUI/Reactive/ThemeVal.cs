using System;
using FluentUGUI.Theme;

namespace FluentUGUI.Reactive;

/// <summary>
/// 支持静态值、响应式信号或主题选择函数（<c>t =&gt; t.CardBg</c>）的统一绑定值。
/// </summary>
public readonly struct ThemeVal<T>
{
    private readonly T _staticValue;
    private readonly ISignal<T> _signal;
    private readonly Func<UiTheme, T> _themeSelector;
    private readonly bool _hasValue;

    public ThemeVal(T value)
    {
        _staticValue = value;
        _signal = null;
        _themeSelector = null;
        _hasValue = true;
    }

    public ThemeVal(ISignal<T> signal)
    {
        _staticValue = default;
        _signal = signal;
        _themeSelector = null;
        _hasValue = signal != null;
    }

    public ThemeVal(Func<UiTheme, T> themeSelector)
    {
        _staticValue = default;
        _signal = null;
        _themeSelector = themeSelector;
        _hasValue = themeSelector != null;
    }

    public bool HasValue => _hasValue;

    public void Bind(ISignal<UiTheme> themeSignal, UiScope scope, Action<T> apply)
    {
        if (!_hasValue || apply == null)
            return;

        if (_themeSelector != null)
        {
            Func<UiTheme, T> selector = _themeSelector;
            themeSignal.Select(selector).Bind(scope, apply, emitImmediately: true);
        }
        else if (_signal != null)
        {
            _signal.Bind(scope, apply, emitImmediately: true);
        }
        else
        {
            apply(_staticValue);
        }
    }

    public static implicit operator ThemeVal<T>(T value) => new(value);

    public static implicit operator ThemeVal<T>(Signal<T> signal) => new(signal);

    public static implicit operator ThemeVal<T>(Computed<T> computed) => new(computed);

    public static implicit operator ThemeVal<T>(Func<UiTheme, T> selector) => new(selector);

    public static ThemeVal<T> From(ISignal<T> signal) => new(signal);
}
