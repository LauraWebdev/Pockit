using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Media;
using Avalonia.Styling;
using Pockit.App.Services;

namespace Pockit.App.Controls;

public enum PageTransitionKind
{
    Entrance,
    DrillIn,
    DrillOut,
}

/// <summary>Page transitions</summary>
public sealed class FluentPageTransition(PageTransitionKind kind) : IPageTransition
{
    public static TimeSpan EnterDuration { get; } = TimeSpan.FromMilliseconds(300);

    public static TimeSpan ExitDuration { get; } = TimeSpan.FromMilliseconds(100);

    public const double EntranceOffset = 40;

    private static readonly Easing EnterEasing = new SplineEasing(0, 0, 0, 1);
    private static readonly Easing ExitEasing = new SplineEasing(1, 0, 1, 1);

    public PageTransitionKind Kind { get; } = kind;

    public async Task Start(Visual? from, Visual? to, bool forward, CancellationToken cancellationToken)
    {
        if (to is not null)
        {
            to.IsVisible = true;
        }

        if (Motion.IsReduced)
        {
            if (from is not null)
            {
                from.IsVisible = false;
            }

            return;
        }

        var exit = from is null ? Task.CompletedTask : FadeOutAsync(from, cancellationToken);
        var enter = to is null ? Task.CompletedTask : EnterAsync(to, cancellationToken);
        await exit;
        if (from is not null)
        {
            from.IsVisible = false;
        }

        await enter;
    }

    private static Task FadeOutAsync(Visual from, CancellationToken cancellationToken)
    {
        var animation = new Animation
        {
            Duration = ExitDuration,
            Easing = ExitEasing,
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(Visual.OpacityProperty, 1d) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(Visual.OpacityProperty, 0d) } },
            },
        };

        return animation.RunAsync(from, cancellationToken);
    }

    private Task EnterAsync(Visual to, CancellationToken cancellationToken)
    {
        to.RenderTransformOrigin = RelativePoint.Center;
        var (startSetter, endSetter) = Kind switch
        {
            PageTransitionKind.DrillIn => ((Setter)new Setter(ScaleTransform.ScaleXProperty, 0.94), new Setter(ScaleTransform.ScaleXProperty, 1d)),
            PageTransitionKind.DrillOut => (new Setter(ScaleTransform.ScaleXProperty, 1.06), new Setter(ScaleTransform.ScaleXProperty, 1d)),
            _ => (new Setter(TranslateTransform.YProperty, EntranceOffset), new Setter(TranslateTransform.YProperty, 0d)),
        };

        var start = new KeyFrame { Cue = new Cue(0), Setters = { new Setter(Visual.OpacityProperty, 0d), startSetter } };
        var end = new KeyFrame { Cue = new Cue(1), Setters = { new Setter(Visual.OpacityProperty, 1d), endSetter } };
        if (Kind != PageTransitionKind.Entrance)
        {
            var scale = (double)startSetter.Value!;
            start.Setters.Add(new Setter(ScaleTransform.ScaleYProperty, scale));
            end.Setters.Add(new Setter(ScaleTransform.ScaleYProperty, 1d));
        }

        var animation = new Animation
        {
            Duration = EnterDuration,
            Easing = EnterEasing,
            FillMode = FillMode.Both,
            Children = { start, end },
        };

        return animation.RunAsync(to, cancellationToken);
    }
}
