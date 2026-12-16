using System.Collections.Generic;
using FluentAssertions;
using FluentUGUI.Core;
using FluentUGUI.Graphics;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using NUnit.Framework;
using UnityEngine;

namespace FluentUGUI.Tests;

[TestFixture]
public class ReactiveTests
{
    [Test]
    public void Signal_DeduplicatesEqualValues_AndEmitsOnChange()
    {
        var signal = Signal.Of("idle");
        var received = new List<string>();

        using var sub = signal.Subscribe(v => received.Add(v));
        signal.Value = "idle";
        signal.Value = "connecting";
        signal.Value = "connecting";
        signal.Value = "connected";

        received.Should().Equal("idle", "connecting", "connected");
    }

    [Test]
    public void Signal_UnsubscribeDuringNotification_DoesNotThrow()
    {
        var signal = Signal.Of(0);
        System.IDisposable sub = null;
        int count = 0;

        sub = signal.Subscribe(v =>
        {
            count++;
            if (v == 1)
                sub.Dispose();
        });

        signal.Value = 1;
        signal.Value = 2;

        count.Should().Be(2); // initial (0) + change (1); 2 ignored after dispose
        signal.SubscriberCount.Should().Be(0);
    }

    [Test]
    public void Computed_Select_ActivatesLazily_AndCleansUpUpstream()
    {
        var source = Signal.Of(10);
        var doubled = source.Select(x => x * 2);

        // 未订阅时不挂上游监听，但直接读 Value 依然返回最新计算值
        source.SubscriberCount.Should().Be(0);
        doubled.Value.Should().Be(20);
        source.Value = 15;
        doubled.Value.Should().Be(30);

        var seen = new List<int>();
        var sub = doubled.Subscribe(v => seen.Add(v));
        source.SubscriberCount.Should().Be(1);

        source.Value = 20;
        seen.Should().Equal(30, 40);

        sub.Dispose();
        source.SubscriberCount.Should().Be(0);
    }

    [Test]
    public void Computed_Combine_DeduplicatesDerivedOutput()
    {
        var a = Signal.Of(1);
        var b = Signal.Of(2);
        var sum = Signal.Combine(a, b, (x, y) => x + y);

        var seen = new List<int>();
        using var sub = sum.Subscribe(v => seen.Add(v));

        a.Value = 2; // sum = 4
        a.Value = 3; // sum = 5
        b.Value = 1; // sum = 4
        // 同步改回相同和：不重复触发
        b.Value = 1;

        seen.Should().Equal(3, 4, 5, 4);
    }

    [Test]
    public void UiScope_DisposesInReverseOrder_AndAutoDisposesLateAdditions()
    {
        var order = new List<int>();
        var scope = new UiScope();

        scope.OnDispose(() => order.Add(1));
        var child = scope.CreateChild();
        child.OnDispose(() => order.Add(2));
        scope.OnDispose(() => order.Add(3));

        scope.Dispose();
        order.Should().Equal(3, 2, 1);

        bool lateDisposed = false;
        scope.OnDispose(() => lateDisposed = true);
        lateDisposed.Should().BeTrue();
    }

    [Test]
    public void Val_ImplicitConversions_SupportStaticSignalAndComputed()
    {
        using var scope = new UiScope();
        var s = Signal.Of("hello");
        var c = s.Select(x => x.ToUpperInvariant());

        Val<string> staticVal = "fixed";
        Val<string> signalVal = s;
        Val<string> computedVal = c;

        string latestStatic = null;
        string latestSignal = null;
        string latestComputed = null;

        staticVal.Bind(scope, v => latestStatic = v);
        signalVal.Bind(scope, v => latestSignal = v);
        computedVal.Bind(scope, v => latestComputed = v);

        latestStatic.Should().Be("fixed");
        latestSignal.Should().Be("hello");
        latestComputed.Should().Be("HELLO");

        s.Value = "world";
        latestSignal.Should().Be("world");
        latestComputed.Should().Be("WORLD");
    }

    [Test]
    public void ThemeVal_ReactsToThemeSignalSwitch()
    {
        using var scope = new UiScope();
        var theme = Signal.Of(UiTheme.DarkFrosted);
        // 用基础值类型选择器避免触发 Color.Equals（裁剪版 UnityEngine 参考程序集无方法体）。
        var cardBgRed = new ThemeVal<float>(t => t.CardBg.r);

        float applied = -1f;
        cardBgRed.Bind(theme, scope, r => applied = r);
        applied.Should().Be(UiTheme.DarkFrosted.CardBg.r);

        theme.Value = UiTheme.LightFrosted;
        applied.Should().Be(UiTheme.LightFrosted.CardBg.r);
    }

    [Test]
    public void ReactiveList_EmitsIncrementalAndResetChanges()
    {
        var list = new ReactiveList<string>(["a", "b"]);
        var events = new List<ReactiveListChange<string>>();

        using var sub = list.Subscribe(e => events.Add(e));
        list.Add("c");
        list.Insert(1, "x");
        list[0] = "A";
        list.RemoveAt(2);
        list.ReplaceAll(["p", "q"]);
        list.Clear();

        events.Should().HaveCount(6);
        events[0].Kind.Should().Be(ListChangeKind.Add);
        events[0].Index.Should().Be(2);
        events[1].Kind.Should().Be(ListChangeKind.Insert);
        events[1].Index.Should().Be(1);
        events[2].Kind.Should().Be(ListChangeKind.Replace);
        events[2].Item.Should().Be("A");
        events[3].Kind.Should().Be(ListChangeKind.Remove);
        events[3].Index.Should().Be(2);
        events[4].Kind.Should().Be(ListChangeKind.Reset);
        events[5].Kind.Should().Be(ListChangeKind.Reset);
        list.Count.Should().Be(0);
    }

    [Test]
    public void GeometryAndLayoutHelpers_MapExpectedValues()
    {
        Insets insets = Insets.LTRB(4f, 8f, 12f, 16f);
        insets.Left.Should().Be(4f);
        insets.Top.Should().Be(8f);
        insets.Right.Should().Be(12f);
        insets.Bottom.Should().Be(16f);

        CornerRadius r = 12f;
        r.TopLeft.Should().Be(12f);
        r.BottomRight.Should().Be(12f);

        RectTransformHelper.ResolveChildAlignment(LayoutAxis.Horizontal, MainAxisAlign.End, CrossAxisAlign.Center)
            .Should().Be(TextAnchor.MiddleRight);
        RectTransformHelper.ResolveChildAlignment(LayoutAxis.Vertical, MainAxisAlign.Center, CrossAxisAlign.End)
            .Should().Be(TextAnchor.MiddleRight);

        RectTransformHelper.ResolveInteractiveTints(isLight: false, out float darkHover, out float darkPressed);
        darkHover.Should().BeGreaterThan(1f);
        darkPressed.Should().BeLessThan(1f);

        RectTransformHelper.ResolveInteractiveTints(isLight: true, out float lightHover, out float lightPressed);
        lightHover.Should().BeLessThan(1f);
        lightPressed.Should().BeLessThan(lightHover);
    }

    [Test]
    public void RoundedRectGraphic_CompositeOver_PreservesBaseFillUnderTranslucentStroke()
    {
        var darkCard = new Color32 { r = 25, g = 30, b = 40, a = 240 };
        var glassBorder = new Color32 { r = 255, g = 255, b = 255, a = 25 };

        Color32 blended = RoundedRectGraphic.CompositeOver(darkCard, glassBorder);
        blended.a.Should().BeGreaterThanOrEqualTo(darkCard.a);
        blended.r.Should().BeGreaterThan(darkCard.r);
        blended.g.Should().BeGreaterThan(darkCard.g);
        blended.b.Should().BeGreaterThan(darkCard.b);
    }

    [Test]
    public void UiRoot_PopupStack_ClosesTopmostFirst()
    {
        var closed = new List<string>();
        UiRoot.RegisterOpenPopup(() => closed.Add("first"));
        UiRoot.RegisterOpenPopup(() => closed.Add("second"));

        UiRoot.HasOpenPopup.Should().BeTrue();
        UiRoot.TryCloseActivePopup().Should().BeTrue();
        UiRoot.TryCloseActivePopup().Should().BeTrue();
        UiRoot.TryCloseActivePopup().Should().BeFalse();
        UiRoot.HasOpenPopup.Should().BeFalse();

        closed.Should().Equal("second", "first");
    }

    [Test]
    public void AllMonoBehavioursInFluentUgui_MustBeNonGeneric()
    {
        var assembly = typeof(UiRoot).Assembly;
        var genericMonoBehaviours = new List<string>();

        foreach (var type in assembly.GetTypes())
        {
            if (typeof(MonoBehaviour).IsAssignableFrom(type) && (type.IsGenericType || type.IsGenericTypeDefinition))
                genericMonoBehaviours.Add(type.FullName);
        }

        genericMonoBehaviours.Should().BeEmpty("Unity 不支持泛型或嵌套在泛型类中的 MonoBehaviour");
    }

    [Test]
    public void DropdownNode_RefreshOn_NotifiesOnExternalSignalChange_AndUnsubscribesOnScopeDispose()
    {
        var selected = Signal.Of("light");
        var language = Signal.Of("zh-CN");
        var dropdown = UI.Dropdown(selected, new[] { "light", "dark" }, v => v)
            .RefreshOn(language);

        int refreshCount = 0;
        var scope = new UiScope();
        dropdown.BindRefreshTriggers(scope, () => refreshCount++);

        // 绑定时不立即触发（初始文本由挂载自身渲染）
        refreshCount.Should().Be(0);
        language.SubscriberCount.Should().Be(1);

        language.Value = "zh-CN";
        refreshCount.Should().Be(0);

        language.Value = "en-US";
        refreshCount.Should().Be(1);

        scope.Dispose();
        language.SubscriberCount.Should().Be(0);

        language.Value = "zh-CN";
        refreshCount.Should().Be(1);
    }

    [Test]
    public void DropdownNode_RefreshOn_NullTrigger_ThrowsArgumentNullException()
    {
        var selected = Signal.Of("a");
        var dropdown = UI.Dropdown(selected, new[] { "a", "b" });

        System.Action act = () => dropdown.RefreshOn<string>(null);
        act.Should().Throw<System.ArgumentNullException>();
    }
}
