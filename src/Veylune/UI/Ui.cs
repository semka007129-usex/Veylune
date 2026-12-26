using System.Windows.Data;
using SPath = System.Windows.Shapes.Path;

namespace Veylune.UI;

/// <summary>Глифы Segoe Fluent Icons / Segoe MDL2 Assets.</summary>
public static class G
{
    /// <summary>Перемотка назад — зеркальная к «Перемотке вперёд» (FastForward EB9D / Rewind EB9E).</summary>
    public const string Rewind = "";
    public const string Home = "", HomeSolid = "", Disc = "", Heart = "", HeartFill = "", Eq = "",
        Palette = "", Download = "", Settings = "", Play = "", Pause = "", Next = "", Prev = "",
        Shuffle = "", Repeat = "", RepeatOne = "", List = "", Close = "", Min = "", Max = "",
        Restore = "", Search = "", Add = "", More = "", Timer = "", Back = "", ChevronRight = "",
        ChevronDown = "", Volume = "", Mute = "", Vol1 = "", Vol2 = "", Vol3 = "", Forward = "",
        Info = "", Delete = "", Share = "", Folder = "", FolderOpen = "", Hide = "", View = "",
        Note = "", Album = "", Person = "", People = "", Globe = "", Keyboard = "", Copy = "",
        Bluetooth = "", Usb = "", Wifi = "", Phone = "", Sync = "", FullScreen = "", Refresh = "",
        Check = "", Edit = "", Picture = "", Import = "", Clear = "", History = "", Duplicate = "",
        Widget = "", Moon = "", Speaker = "", Reset = "", Warning = "", Error = "", Shield = "",
        Document = "", Mail = "", Link = "", Sort = "", Queue = "", PlayNext = "", Power = "",
        Restart = "", Upload = "", Star = "", Sparkle = "", Mic = "", Drag = "", ClosePane = "";
}

/// <summary>Векторные иконки транспорта (заливка).</summary>
public static class P
{
    public const string Play = "M 7,4.2 L 19.5,12 L 7,19.8 Z",
        Pause = "M 6,4.5 H 10 V 19.5 H 6 Z M 14,4.5 H 18 V 19.5 H 14 Z",
        Next = "M 4.5,5 L 14.5,12 L 4.5,19 Z M 16.5,4.8 H 19.5 V 19.2 H 16.5 Z",
        Prev = "M 19.5,5 L 9.5,12 L 19.5,19 Z M 4.5,4.8 H 7.5 V 19.2 H 4.5 Z";
}

public static class Ui
{
    public static SPath PathIcon(string data, double size, Brush fill) => new()
    {
        Data = Geometry.Parse(data), Fill = fill, Stroke = fill, StrokeThickness = 1.4, StrokeLineJoin = PenLineJoin.Round,
        Width = size, Height = size, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    public static Button PathButton(string data, string? tip, Action click, double size = 42, double icon = 18, string brush = "Text")
    {
        var b = new Button { Style = S("Btn.Icon"), Width = size, Height = size, Content = PathIcon(data, icon, B(brush)) };
        if (tip is not null) b.ToolTip = tip;
        b.Click += (_, _) => click();
        return b;
    }

    public static Style S(string key) => (Style)Application.Current.Resources[key];
    public static SolidColorBrush B(string key) => Theme.B(key);

    public static TextBlock Text(string text, double size = 14, string brush = "Text", FontWeight? weight = null, bool wrap = false, Thickness? margin = null)
    {
        var t = new TextBlock
        {
            Text = text, FontSize = size, Foreground = B(brush), FontFamily = Theme.Font, FontWeight = weight ?? FontWeights.Normal,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
        };
        if (margin is { } m) t.Margin = m;
        return t;
    }

    public static TextBlock Icon(string glyph, double size = 16, string brush = "Text") => new()
    {
        Text = glyph, FontFamily = Theme.Icons, FontSize = size, Foreground = B(brush),
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
    };

    public static Button IconButton(string glyph, string? tip, Action click, double size = 38, double font = 16, string brush = "Text")
    {
        var b = new Button { Style = S("Btn.Icon"), Content = glyph, Width = size, Height = size, FontSize = font, Foreground = B(brush) };
        if (tip is not null) b.ToolTip = tip;
        b.Click += (_, _) => click();
        return b;
    }

    static object Label(string text, string? glyph, double size = 13.5)
    {
        if (glyph is null) return new TextBlock { Text = text, FontSize = size };
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(new TextBlock { Text = glyph, FontFamily = Theme.Icons, FontSize = size + 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) });
        sp.Children.Add(new TextBlock { Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center });
        return sp;
    }

    public static Button Primary(string text, Action click, string? glyph = null)
    {
        var b = new Button { Style = S("Btn.Primary"), Content = Label(text, glyph) };
        b.Click += (_, _) => click();
        return b;
    }

    public static Button Ghost(string text, Action click, string? glyph = null)
    {
        var b = new Button { Style = S("Btn.Ghost"), Content = Label(text, glyph) };
        b.Click += (_, _) => click();
        return b;
    }

    public static Button Link(string text, Action click)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = G.ChevronRight, FontFamily = Theme.Icons, FontSize = 11, Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Style = S("Btn.Link"), Content = sp };
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Закруглённая панель-поверхность.</summary>
    public static Border Panel(UIElement child, double padding = 6, double radius = 18) => new()
    {
        Background = B("Surface"), BorderBrush = B("Border"), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(radius), Padding = new Thickness(padding), Child = child,
    };

    /// <summary>Заголовок раздела с кнопкой «Все ›».</summary>
    public static FrameworkElement SectionHeader(string title, Action? all = null, string? allText = null, double top = 26)
    {
        var g = new Grid { Margin = new Thickness(0, top * 0.8, 0, 10) };
        g.Children.Add(Text(title, 17, "Text", FontWeights.SemiBold));
        if (all is not null)
        {
            var l = Link(allText ?? L.T("Все"), all);
            l.HorizontalAlignment = HorizontalAlignment.Right;
            l.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(l);
        }
        return g;
    }

    public static FrameworkElement PageTitle(string title, string? subtitle = null, UIElement? right = null)
    {
        var g = new Grid { Margin = new Thickness(0, 4, 0, 14) };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var sp = new StackPanel();
        sp.Children.Add(Text(title, 27, "Text", FontWeights.Bold));
        if (subtitle is not null) sp.Children.Add(Text(subtitle, 12.5, "TextDim", margin: new Thickness(1, 1, 0, 0)));
        g.Children.Add(sp);
        if (right is not null) { Grid.SetColumn(right, 1); ((FrameworkElement)right).VerticalAlignment = VerticalAlignment.Center; g.Children.Add(right); }
        return g;
    }

    /// <summary>Обложка с заглушкой (градиент темы + нота). Источник может быть привязкой к Thumb песни.</summary>
    public static Grid Cover(double size, double radius, Track? track = null, ImageSource? image = null, string glyph = G.Note, bool circle = false)
    {
        var g = new Grid();
        if (!double.IsNaN(size)) { g.Width = size; g.Height = size; }
        var r = new CornerRadius(circle ? 9999 : radius);
        g.Children.Add(new Border { CornerRadius = r, Background = Theme.AccentGrad, Opacity = 0.85 });
        var ic = Icon(glyph, double.IsNaN(size) ? 34 : Math.Max(14, size * 0.36), "AccentText");
        ic.Opacity = 0.9;
        g.Children.Add(ic);
        var brush = new ImageBrush { Stretch = Stretch.UniformToFill };
        if (track is not null) BindingOperations.SetBinding(brush, ImageBrush.ImageSourceProperty, new Binding(nameof(Track.Thumb)) { Source = track });
        else brush.ImageSource = image;
        g.Children.Add(new Border { CornerRadius = r, Background = brush });
        return g;
    }

    public static CheckBox Toggle(bool value, Action<bool> changed)
    {
        var c = new CheckBox { Style = S("Toggle"), IsChecked = value, VerticalAlignment = VerticalAlignment.Center };
        c.Checked += (_, _) => changed(true);
        c.Unchecked += (_, _) => changed(false);
        return c;
    }

    public static CheckBox Check(string text, bool value, Action<bool> changed)
    {
        var c = new CheckBox { Style = S("Check"), IsChecked = value, Content = new TextBlock { Text = text, FontSize = 13.5, TextWrapping = TextWrapping.Wrap } };
        c.Checked += (_, _) => changed(true);
        c.Unchecked += (_, _) => changed(false);
        return c;
    }

    public static Slider Slider(double min, double max, double value, Action<double>? changed = null)
    {
        var s = new Slider { Style = S("Slider"), Minimum = min, Maximum = max, Value = value, VerticalAlignment = VerticalAlignment.Center };
        if (changed is not null) s.ValueChanged += (_, e) => changed(e.NewValue);
        return s;
    }

    public static TextBox Input(string placeholder, string text = "")
    {
        return new TextBox { Style = S("Input"), Tag = placeholder, Text = text };
    }

    public static MenuItem Item(string glyph, string text, Action? click, bool enabled = true)
    {
        var m = new MenuItem { Header = text, Icon = new TextBlock { Text = glyph }, IsEnabled = enabled };
        if (click is not null) m.Click += (_, _) => click();
        return m;
    }

    public static ContextMenu Menu(params object?[] items)
    {
        var cm = new ContextMenu();
        foreach (var i in items)
            if (i is not null) cm.Items.Add(i);
        return cm;
    }

    public static void ShowMenu(ContextMenu cm, UIElement target)
    {
        cm.PlacementTarget = target;
        cm.Placement = PlacementMode.Bottom;
        cm.IsOpen = true;
    }

    public static FrameworkElement Spacer(double h) => new Border { Height = h };

    /// <summary>Строка настроек: иконка, название, описание, справа — элемент (тумблер / стрелка).</summary>
    public static FrameworkElement SettingRow(string glyph, string title, string? desc, UIElement? right, Action? click = null)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icBox = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(9), Background = B("AccentSoft"), Child = Icon(glyph, 14, "AccentFg"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        g.Children.Add(icBox);
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(Text(title, 13.5, "Text", FontWeights.Medium));
        if (desc is not null) sp.Children.Add(Text(desc, 11.5, "TextDim", wrap: true, margin: new Thickness(0, 2, 0, 0)));
        Grid.SetColumn(sp, 1);
        g.Children.Add(sp);
        right ??= click is not null ? Icon(G.ChevronRight, 12, "TextDim") : null;
        if (right is not null)
        {
            if (right is FrameworkElement fe) { fe.Margin = new Thickness(12, 0, 0, 0); fe.VerticalAlignment = VerticalAlignment.Center; }
            Grid.SetColumn(right, 2);
            g.Children.Add(right);
        }
        if (click is not null)
        {
            var b = new Button { Style = S("Btn.Row"), Content = g };
            b.Click += (_, _) => click();
            return b;
        }
        if (right is CheckBox cb)
        {
            // Клик по всей строке переключает тумблер
            var b = new Button { Style = S("Btn.Row"), Content = g };
            b.Click += (_, e) => { if (e.OriginalSource != cb) cb.IsChecked = !(cb.IsChecked ?? false); };
            return b;
        }
        return new Border { Padding = new Thickness(12, 9, 12, 9), Child = g };
    }

    /// <summary>Группа настроек: подпись сверху и закруглённая панель с пунктами.</summary>
    public static FrameworkElement Group(string title, params FrameworkElement[] rows)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 6, 0, 14) };
        sp.Children.Add(Text(title.ToUpperInvariant(), 11, "TextFaint", FontWeights.SemiBold, margin: new Thickness(6, 6, 0, 6)));
        var inner = new StackPanel();
        for (var i = 0; i < rows.Length; i++)
        {
            if (i > 0) inner.Children.Add(new Border { Height = 1, Background = B("Border"), Margin = new Thickness(56, 0, 12, 0), Opacity = 0.7 });
            inner.Children.Add(rows[i]);
        }
        sp.Children.Add(Panel(inner, 4));
        return sp;
    }

    public static ScrollViewer Scroll(UIElement content, Thickness? padding = null) => new()
    {
        Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Padding = padding ?? new Thickness(0, 0, 14, 24), Focusable = false,
    };

    /// <summary>
    /// Страница с закреплённой шапкой: <paramref name="header"/> (заголовок, «Назад», кнопки) всегда виден сверху,
    /// прокручивается только <paramref name="body"/> (ScrollViewer или список). <paramref name="right"/> — правый отступ
    /// содержимого прокрутки; пока видна полоса прокрутки, шапка сдвигается на её ширину, чтобы края совпадали.
    /// </summary>
    public static DockPanel Pinned(UIElement header, FrameworkElement body, double right = 0)
    {
        var dock = new DockPanel();
        var hb = new Border { Child = header, Margin = new Thickness(0, 0, right, 0), Background = Brushes.Transparent };
        DockPanel.SetDock(hb, Dock.Top);
        dock.Children.Add(hb);
        dock.Children.Add(body);
        body.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
        {
            if (e.OriginalSource is not ScrollViewer sv || !(ReferenceEquals(sv, body) || ReferenceEquals(sv.TemplatedParent, body))) return;
            var bar = sv.ComputedVerticalScrollBarVisibility == Visibility.Visible ? 12 : 0;
            if (Math.Abs(hb.Margin.Right - (right + bar)) > 0.1) hb.Margin = new Thickness(0, 0, right + bar, 0);
        }));
        return dock;
    }

    /// <summary>Закреплённая шапка + прокручиваемое содержимое (обычные страницы: настройки, темы, эквалайзер…).</summary>
    public static DockPanel PinnedScroll(UIElement header, UIElement content) => Pinned(header, Scroll(content), 14);

    public static void FadeIn(UIElement el, double ms = 220, double dy = 10)
    {
        el.Opacity = 0;
        var tt = new TranslateTransform(0, dy);
        el.RenderTransform = tt;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
    }

    /// <summary>Четырёхконечная звёздочка (декор).</summary>
    public static SPath Sparkle(double size, Brush fill) => new()
    {
        Data = Geometry.Parse("M 50,0 C 54,36 64,46 100,50 C 64,54 54,64 50,100 C 46,64 36,54 0,50 C 36,46 46,36 50,0 Z"),
        Fill = fill, Width = size, Height = size, Stretch = Stretch.Uniform,
    };

    /// <summary>Логотип, окрашенный в цвет темы (используется как маска прозрачности).</summary>
    public static FrameworkElement Logo(double size)
    {
        var img = new BitmapImage(new Uri("pack://application:,,,/Assets/logo.png"));
        return new Border { Width = size, Height = size, Background = Theme.AccentGrad, OpacityMask = new ImageBrush(img) { Stretch = Stretch.Uniform } };
    }

    /// <summary>Подписка на события, пока элемент находится на экране (без утечек памяти).</summary>
    public static void While(FrameworkElement el, Action subscribe, Action unsubscribe)
    {
        var on = false;
        el.Loaded += (_, _) => { if (!on) { on = true; subscribe(); } };
        el.Unloaded += (_, _) => { if (on) { on = false; unsubscribe(); } };
    }

    /// <summary>
    /// Панель с тенью, где текст остаётся чётким: тень рисуется отдельным слоем ПОД панелью.
    /// (Если повесить DropShadowEffect на саму панель, WPF рисует весь её текст картинкой — он замыливается.)
    /// Размещение (отступы, выравнивание, ширина) переносится с панели на общую обёртку.
    /// </summary>
    public static Grid WithShadow(Border card, double blur = 30, double depth = 4, double opacity = 0.45)
    {
        var g = new Grid
        {
            HorizontalAlignment = card.HorizontalAlignment, VerticalAlignment = card.VerticalAlignment, Margin = card.Margin,
            Width = card.Width, MaxWidth = card.MaxWidth, Visibility = card.Visibility,
        };
        card.Margin = new Thickness(0);
        card.HorizontalAlignment = HorizontalAlignment.Stretch;
        card.VerticalAlignment = VerticalAlignment.Stretch;
        card.Width = double.NaN;
        card.MaxWidth = double.PositiveInfinity;
        card.Visibility = Visibility.Visible;
        card.Effect = null;
        g.Children.Add(new Border
        {
            CornerRadius = card.CornerRadius, Background = card.Background, IsHitTestVisible = false,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = blur, ShadowDepth = depth, Opacity = opacity },
        });
        g.Children.Add(card);
        return g;
    }

    /// <summary>Бесконечная анимация, которая работает только пока элемент на экране (иначе такие анимации копятся и программа со временем тормозит).</summary>
    public static void Forever(FrameworkElement owner, IAnimatable target, DependencyProperty prop, AnimationTimeline anim)
    {
        owner.Loaded += (_, _) => target.BeginAnimation(prop, anim);
        owner.Unloaded += (_, _) => target.BeginAnimation(prop, null);
    }

    public static void RoundClip(FrameworkElement el, double r)
    {
        el.SizeChanged += (_, e) => el.Clip = new RectangleGeometry(new Rect(e.NewSize), r, r);
    }

    public static string Clip(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";
}

/// <summary>
/// Надёжное перетаскивание ползунка (перемотка, размеры): клик в любом месте полосы сразу ставит значение,
/// тянуть можно с любой точки, а значение применяется при отпускании (<paramref name="commit"/>).
/// Соответствие «точка экрана → значение» запоминается при нажатии, поэтому ползунок не «убегает»,
/// даже если интерфейс меняет размер прямо во время перетаскивания.
/// </summary>
public sealed class SliderDrag
{
    readonly Slider _s;
    readonly Action<double>? _preview;
    readonly Action<double> _commit;
    double _left, _width = 1;

    public bool IsDragging { get; private set; }

    public SliderDrag(Slider s, Action<double> commit, Action<double>? preview = null)
    {
        _s = s; _commit = commit; _preview = preview;
        s.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnDown), true);
        s.PreviewMouseMove += OnMove;
        s.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(OnUp), true);
        s.LostMouseCapture += (_, _) => { if (IsDragging) Finish(); };
    }

    double ValueAt(MouseEventArgs e)
    {
        var x = _s.PointToScreen(e.GetPosition(_s)).X;
        var frac = Math.Clamp((x - _left) / _width, 0, 1);
        return _s.Minimum + frac * (_s.Maximum - _s.Minimum);
    }

    void OnDown(object sender, MouseButtonEventArgs e)
    {
        // Половина бегунка с каждой стороны — как у обычного ползунка
        var thumb = (_s.Template?.FindName("PART_Track", _s) as System.Windows.Controls.Primitives.Track)?.Thumb?.ActualWidth ?? 18;
        var a = _s.PointToScreen(new Point(thumb / 2, 0)).X;
        var b = _s.PointToScreen(new Point(Math.Max(thumb / 2 + 1, _s.ActualWidth - thumb / 2), 0)).X;
        _left = a; _width = Math.Max(1, b - a);
        IsDragging = true;
        e.Handled = true;
        _s.CaptureMouse();
        Set(ValueAt(e));
    }

    void OnMove(object sender, MouseEventArgs e)
    {
        if (!IsDragging) return;
        if (e.LeftButton != MouseButtonState.Pressed) { Finish(); return; }
        Set(ValueAt(e));
        e.Handled = true;
    }

    void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (!IsDragging) return;
        Set(ValueAt(e));
        e.Handled = true;
        Finish();
    }

    void Set(double v)
    {
        _s.Value = v;
        _preview?.Invoke(v);
    }

    void Finish()
    {
        if (!IsDragging) return;
        IsDragging = false;
        if (_s.IsMouseCaptured) _s.ReleaseMouseCapture();
        _commit(_s.Value);
    }
}

/// <summary>Адаптивная сетка карточек: число колонок зависит от ширины, карточки растягиваются равномерно.</summary>
public sealed class AdaptiveGrid : Panel
{
    public double MinItemWidth { get; set; } = 150;
    public double Spacing { get; set; } = 16;
    public int MaxRows { get; set; }
    public int MinColumns { get; set; } = 2;

    int Columns(double width) => Math.Max(MinColumns, (int)((width + Spacing) / (MinItemWidth + Spacing)));

    protected override Size MeasureOverride(Size available)
    {
        var w = double.IsInfinity(available.Width) ? 800 : available.Width;
        var cols = Columns(w);
        var itemW = Math.Max(10, (w - Spacing * (cols - 1)) / cols);
        double total = 0, rowH = 0;
        var visible = MaxRows > 0 ? cols * MaxRows : int.MaxValue;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var c = InternalChildren[i];
            if (i >= visible) { c.Measure(new Size(0, 0)); continue; }
            c.Measure(new Size(itemW, double.PositiveInfinity));
            rowH = Math.Max(rowH, c.DesiredSize.Height);
            if (i % cols == cols - 1 || i == Math.Min(InternalChildren.Count, visible) - 1)
            {
                total += rowH + (total > 0 ? Spacing : 0);
                rowH = 0;
            }
        }
        return new Size(w, total);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var cols = Columns(final.Width);
        var itemW = Math.Max(10, (final.Width - Spacing * (cols - 1)) / cols);
        var visible = MaxRows > 0 ? cols * MaxRows : int.MaxValue;
        double y = 0;
        var n = InternalChildren.Count;
        for (var row = 0; row * cols < Math.Min(n, visible); row++)
        {
            double rowH = 0;
            for (var c = 0; c < cols; c++)
            {
                var i = row * cols + c;
                if (i >= n || i >= visible) break;
                rowH = Math.Max(rowH, InternalChildren[i].DesiredSize.Height);
            }
            for (var c = 0; c < cols; c++)
            {
                var i = row * cols + c;
                if (i >= n || i >= visible) break;
                InternalChildren[i].Arrange(new Rect(c * (itemW + Spacing), y, itemW, rowH));
            }
            y += rowH + Spacing;
        }
        for (var i = visible; i < n; i++) InternalChildren[i].Arrange(new Rect(0, 0, 0, 0));
        return final;
    }
}

/// <summary>Сетка, высота которой всегда равна ширине (квадратные обложки).</summary>
public sealed class SquareGrid : Grid
{
    public double Ratio { get; set; } = 1;

    protected override Size MeasureOverride(Size available)
    {
        if (double.IsInfinity(available.Width)) return base.MeasureOverride(available);
        var s = new Size(available.Width, available.Width * Ratio);
        base.MeasureOverride(s);
        return s;
    }

    protected override Size ArrangeOverride(Size final) => base.ArrangeOverride(new Size(final.Width, final.Width * Ratio));
}

/// <summary>Базовый класс страницы.</summary>
public abstract class View : Grid
{
    /// <summary>Какой пункт бокового меню подсвечивать.</summary>
    public virtual string Nav => "home";
    /// <summary>Подсказка в строке поиска.</summary>
    public virtual string SearchHint => L.T("Поиск музыки...");
    /// <summary>Скрывать ли строку воспроизведения и поиск (экран «Сейчас играет»).</summary>
    public virtual bool HidesPlayerBar => false;

    protected MainWindow Main => MainWindow.Instance;

    /// <summary>Построить содержимое (вызывается при открытии, смене языка и изменении библиотеки).</summary>
    public abstract void Build();

    /// <summary>Реакция на изменение библиотеки (по умолчанию — перестроить страницу, сохранив прокрутку).</summary>
    public virtual void OnLibraryChanged() => Rebuild();

    /// <summary>
    /// Перестроить страницу, оставив прокрутку на месте (переключатели в настройках, выбор темы и т.п.
    /// больше не возвращают в начало страницы).
    /// </summary>
    public void Rebuild()
    {
        var offs = Scrolls(this).Select(v => v.VerticalOffset).ToList();
        Build();
        if (!offs.Any(o => o > 0.5)) return;
        void Restore()
        {
            var now = Scrolls(this);
            for (var i = 0; i < now.Count && i < offs.Count; i++)
                if (Math.Abs(now[i].VerticalOffset - offs[i]) > 0.5) now[i].ScrollToVerticalOffset(offs[i]);
        }
        // Сразу (до отрисовки — без мигания) и ещё раз после разметки — для списков, которые достраиваются позже
        try { UpdateLayout(); Restore(); UpdateLayout(); } catch { }
        Dispatcher.BeginInvoke(Restore, DispatcherPriority.Loaded);
    }

    static List<ScrollViewer> Scrolls(DependencyObject root)
    {
        var list = new List<ScrollViewer>();
        void Walk(DependencyObject d)
        {
            var n = VisualTreeHelper.GetChildrenCount(d);
            for (var i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is ScrollViewer sv) list.Add(sv);
                Walk(c);
            }
        }
        Walk(root);
        return list;
    }

    public virtual void OnClosed() { }
}
