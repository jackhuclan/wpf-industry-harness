using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace DshUiClone.Controls;

/// <summary>旋转图标：IsSpinning 为真时用 40ms DispatcherTimer 步进旋转角（规避样式动画指变换的不确定性）。</summary>
public sealed class SpinIcon : Control
{
    private DispatcherTimer? _timer;
    private double _angle;

    /// <summary>图标几何（16×16 viewBox，线宽 1.5 描边绘制）。</summary>
    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<SpinIcon, Geometry?>(nameof(Data));

    /// <summary>是否旋转。</summary>
    public static readonly StyledProperty<bool> IsSpinningProperty =
        AvaloniaProperty.Register<SpinIcon, bool>(nameof(IsSpinning));

    /// <summary>描边画刷。</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        AvaloniaProperty.Register<SpinIcon, IBrush?>(nameof(Foreground));

    static SpinIcon()
    {
        AffectsRender<SpinIcon>(DataProperty, ForegroundProperty);
    }

    /// <summary>图标几何。</summary>
    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <summary>是否旋转。</summary>
    public bool IsSpinning
    {
        get => GetValue(IsSpinningProperty);
        set => SetValue(IsSpinningProperty, value);
    }

    /// <summary>描边画刷。</summary>
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsSpinningProperty)
        {
            if (IsSpinning)
            {
                StartSpin();
            }
            else
            {
                StopSpin();
            }
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer?.Stop();
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        Geometry? geometry = Data;
        if (geometry is null)
        {
            return;
        }

        double width = Bounds.Width;
        double height = Bounds.Height;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        double scale = Math.Min(width / 16.0, height / 16.0);
        double offsetX = (width - (16.0 * scale)) / 2.0;
        double offsetY = (height - (16.0 * scale)) / 2.0;
        var pen = new Pen(Foreground ?? Brushes.Gray, 1.5)
        {
            LineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offsetX, offsetY)))
        {
            using (context.PushTransform(Matrix.CreateRotation(_angle * Math.PI / 180.0)))
            {
                context.DrawGeometry(null, pen, geometry);
            }
        }
    }

    private void StartSpin()
    {
        if (_timer is null)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            _timer.Tick += (_, _) =>
            {
                _angle = (_angle + 24.0) % 360.0;
                InvalidateVisual();
            };
        }

        _timer.Start();
    }

    private void StopSpin()
    {
        _timer?.Stop();
        _angle = 0;
        InvalidateVisual();
    }
}
