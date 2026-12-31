using System;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media.Animation;
using Serilog;
using Windows.Foundation;
using Windows.UI.ViewManagement;
using Wino.Mail.Controls.ContactPicture;
using Wino.Mail.Controls.MailListView;

namespace Wino.Mail.WinUI.Helpers;

/// <summary>
/// Motion for opening and closing a message: the sender picture travels between its list row and the reader,
/// and the reader content rises into place. Used from the UI thread only. The motion is decoration, so nothing
/// here may fail the selection or the navigation it accompanies.
/// </summary>
internal static class MailOpenAnimation
{
    private const string OpenKey = "MailOpenSenderPicture";
    private const string ReturnKey = "MailReturnSenderPicture";
    private const float RiseDistance = 10f;

    // A prepared picture floats above the page until it starts, so a message that is slow to load opens without it.
    private static readonly TimeSpan MaximumWait = TimeSpan.FromMilliseconds(250);

    // Holding an arrow key opens messages faster than a picture can land.
    private static readonly TimeSpan QuickSwitchInterval = TimeSpan.FromMilliseconds(350);

    private static readonly TimeSpan RevealDuration = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan RevealStagger = TimeSpan.FromMilliseconds(40);
    private static readonly TimeSpan FadeOutDuration = TimeSpan.FromMilliseconds(90);
    private static readonly UISettings UISettings = new();

    private static PendingOpen? _pendingOpen;
    private static long _lastOpenTimestamp;

    public static bool IsEnabled => UISettings.AnimationsEnabled;

    public static bool IsQuickSwitch { get; private set; }

    public static void PrepareOpen(WinoMailListView list, Guid mailId)
    {
        CancelOpen();

        if (!IsEnabled)
            return;

        IsQuickSwitch = Stopwatch.GetElapsedTime(_lastOpenTimestamp) < QuickSwitchInterval;
        _lastOpenTimestamp = Stopwatch.GetTimestamp();

        if (IsQuickSwitch)
            return;

        try
        {
            if (FindSenderPicture(list, mailId) is not { } picture)
                return;

            var pending = new PendingOpen(
                mailId,
                ConnectedAnimationService.GetForCurrentView().PrepareToAnimate(OpenKey, picture));

            _pendingOpen = pending;
            _ = ExpireAsync(pending);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Could not prepare the open animation of a message.");
        }
    }

    public static bool HasPendingOpen(Guid mailId) => _pendingOpen?.MailId == mailId;

    public static void StartOpen(Guid mailId, UIElement readerPicture)
    {
        if (_pendingOpen is not { } pending || pending.MailId != mailId)
            return;

        _pendingOpen = null;
        Start(pending.Animation, readerPicture, new GravityConnectedAnimationConfiguration { IsShadowEnabled = false });
    }

    public static void CancelOpen()
    {
        if (_pendingOpen is not { } pending)
            return;

        _pendingOpen = null;
        Cancel(pending.Animation);
    }

    public static ConnectedAnimation? PrepareReturn(UIElement readerPicture)
    {
        if (!IsEnabled || readerPicture.Visibility != Visibility.Visible)
            return null;

        try
        {
            return ConnectedAnimationService.GetForCurrentView().PrepareToAnimate(ReturnKey, readerPicture);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Could not prepare the close animation of a message.");
            return null;
        }
    }

    public static void StartReturn(ConnectedAnimation animation, WinoMailListView list, Guid mailId)
    {
        FrameworkElement? picture = null;

        try
        {
            // The list was collapsed behind the reader, so its rows have no current position yet.
            list.UpdateLayout();
            picture = FindSenderPicture(list, mailId);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Could not find the row a closed message returns to.");
        }

        if (picture is null)
            Cancel(animation);
        else
            Start(animation, picture, new DirectConnectedAnimationConfiguration());
    }

    public static void Reveal(params ReadOnlySpan<UIElement> elements)
    {
        if (!IsEnabled)
            return;

        for (var index = 0; index < elements.Length; index++)
            Reveal(elements[index], RevealStagger * index);
    }

    public static void FadeOut(UIElement element) => MoveTo(element, 0f, RiseDistance, FadeOutDuration);

    /// <summary>
    /// Brings back an element that <see cref="FadeOut"/> hid, from wherever that has got to. Runs even when
    /// animations were turned off meanwhile, because the element would stay invisible otherwise.
    /// </summary>
    public static void FadeIn(UIElement element) => MoveTo(element, 1f, 0f, RevealDuration);

    private static void MoveTo(UIElement element, float opacity, float offset, TimeSpan duration)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var easing = compositor.CreateCubicBezierEasingFunction(new Vector2(0.1f, 0.9f), new Vector2(0.2f, 1f));

        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1f, opacity, easing);
        fade.Duration = duration;

        var move = compositor.CreateVector3KeyFrameAnimation();
        move.InsertKeyFrame(1f, new Vector3(0f, offset, 0f), easing);
        move.Duration = duration;

        visual.StartAnimation(nameof(Visual.Opacity), fade);
        visual.StartAnimation("Translation", move);
    }

    private static void Reveal(UIElement element, TimeSpan delay)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var easing = compositor.CreateCubicBezierEasingFunction(new Vector2(0.1f, 0.9f), new Vector2(0.2f, 1f));

        var opacity = compositor.CreateScalarKeyFrameAnimation();
        opacity.InsertKeyFrame(0f, 0f);
        opacity.InsertKeyFrame(1f, 1f, easing);
        opacity.Duration = RevealDuration;
        opacity.DelayTime = delay;
        opacity.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;

        var rise = compositor.CreateVector3KeyFrameAnimation();
        rise.InsertKeyFrame(0f, new Vector3(0f, RiseDistance, 0f));
        rise.InsertKeyFrame(1f, Vector3.Zero, easing);
        rise.Duration = RevealDuration;
        rise.DelayTime = delay;
        rise.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;

        visual.StartAnimation(nameof(Visual.Opacity), opacity);
        visual.StartAnimation("Translation", rise);
    }

    private static async Task ExpireAsync(PendingOpen pending)
    {
        await Task.Delay(MaximumWait);

        if (ReferenceEquals(_pendingOpen, pending))
            CancelOpen();
    }

    private static void Start(ConnectedAnimation animation, UIElement destination, ConnectedAnimationConfiguration configuration)
    {
        try
        {
            animation.Configuration = configuration;

            if (!animation.TryStart(destination))
                animation.Cancel();
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Could not start a sender picture animation.");
        }
    }

    private static void Cancel(ConnectedAnimation animation)
    {
        try
        {
            animation.Cancel();
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Could not cancel a sender picture animation.");
        }
    }

    // Rows just outside the viewport stay realized; a picture coming from one would cross the title bar.
    private static WinoContactPicture? FindSenderPicture(WinoMailListView list, Guid mailId)
    {
        var picture = list.GetRealizedRow(mailId)?.FindDescendants<WinoContactPicture>().FirstOrDefault();

        if (picture is not { IsLoaded: true, ActualHeight: > 0 })
            return null;

        var top = picture.TransformToVisual(list).TransformPoint(new Point(0, 0)).Y;
        return top >= 0 && top + picture.ActualHeight <= list.ActualHeight ? picture : null;
    }

    private sealed record PendingOpen(Guid MailId, ConnectedAnimation Animation);
}
