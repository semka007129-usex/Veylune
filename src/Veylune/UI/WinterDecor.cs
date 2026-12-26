namespace Veylune.UI;

internal sealed class WinterDecor : Grid
{
    static readonly Lazy<BitmapSource> Art = new(() =>
    {
        var bitmap = new BitmapImage(new Uri("pack://application:,,,/Assets/winter.png"));
        bitmap.Freeze();
        return bitmap;
    });

    static Image Corner(bool top, double width, double opacity)
    {
        var bitmap = Art.Value;
        int x = bitmap.PixelWidth / 2, y = bitmap.PixelHeight * 3 / 4;
        var crop = top ? new Int32Rect(x, 0, bitmap.PixelWidth - x, y)
                       : new Int32Rect(0, y, x / 3, bitmap.PixelHeight - y);
        var image = new Image
        {
            Source = new CroppedBitmap(bitmap, crop), Width = width, Opacity = opacity,
            HorizontalAlignment = top ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    internal static Image Preview() => Corner(true, 74, 0.9);

    internal WinterDecor()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        Children.Add(Corner(true, 199, 0.44));
        Children.Add(Corner(false, 154, 0.53));
        if (!SystemParameters.ClientAreaAnimation) return;

        var lights = new Canvas { Width = 248, Height = 190, LayoutTransform = new ScaleTransform(199.0 / 248, 199.0 / 248), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        Children.Add(lights);
        var glow = new RadialGradientBrush(Colors.FloralWhite, Colors.Transparent);
        glow.Freeze();
        int i = 0;
        foreach (var (x, y) in new[] { (66, 31), (137, 16), (197, 50), (225, 77), (104, 96), (237, 140) })
        {
            var light = new Border { Width = 12, Height = 12, Background = glow };
            Canvas.SetLeft(light, x - 6);
            Canvas.SetTop(light, y - 6);
            lights.Children.Add(light);
            Pulse(light, ++i, 0.82);
        }
        for (i = 0; i < 9; i++)
        {
            var snow = new Border
            {
                Background = Theme.B("Text"), Width = 2 + i % 3, Height = 2 + i % 3, CornerRadius = new CornerRadius(3),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 170 + i * 31, 8 + i * 43 % 113, 0)
            };
            var drift = new TranslateTransform();
            snow.RenderTransform = drift;
            Children.Add(snow);
            var period = 9 + i;
            Pulse(snow, i, 0.35, period / 2.0);
            Ui.Forever(snow, drift, TranslateTransform.YProperty, new DoubleAnimation(0, 125, TimeSpan.FromSeconds(period))
                { BeginTime = TimeSpan.FromSeconds(i * 0.31), RepeatBehavior = RepeatBehavior.Forever });
        }
    }

    static void Pulse(Border item, int index, double peak, double? duration = null)
    {
        item.Opacity = 0;
        Ui.Forever(item, item, OpacityProperty, new DoubleAnimation(0, peak, TimeSpan.FromSeconds(duration ?? 1.3 + index * 0.27))
        {
            BeginTime = TimeSpan.FromSeconds(index * 0.31), AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        });
    }
}
