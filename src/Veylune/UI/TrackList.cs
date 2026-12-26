namespace Veylune.UI;

/// <summary>
/// Виртуализированный список песен. Клик — играть (очередь = этот список), Ctrl/Shift — выделение,
/// «⋮» и правый клик — меню, перетаскивание — в плейлисты (и смена порядка внутри плейлиста).
/// </summary>
public sealed class TrackList : ListBox
{
    public List<Track> Tracks { get; private set; } = [];
    public Playlist? Playlist { get; set; }
    /// <summary>Режим выбора: клик отмечает песню, а не включает её.</summary>
    public bool SelectMode { get; set; }
    /// <summary>Перестановка внутри списка (ids, индекс вставки).</summary>
    public Action<List<string>, int>? Reorder { get; set; }

    Point _down;
    Track? _downTrack;
    bool _dragged;

    static TrackList()
    {
        // Клик по песне не должен прокручивать список (строка, получив фокус, просила «показать себя целиком» — список дёргался)
        EventManager.RegisterClassHandler(typeof(ListBoxItem), RequestBringIntoViewEvent, new RequestBringIntoViewEventHandler((s, e) =>
        {
            if (Mouse.LeftButton == MouseButtonState.Pressed && s is ListBoxItem item && ItemsControlFromItemContainer(item) is TrackList) e.Handled = true;
        }));
    }

    public TrackList()
    {
        Style = Ui.S("List");
        ItemTemplate = (DataTemplate)Application.Current.Resources["TrackRow"];
        SelectionMode = SelectionMode.Extended;
        AllowDrop = true;
        AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(OnButton));
        PreviewMouseLeftButtonDown += OnDown;
        PreviewMouseMove += OnMove;
        PreviewMouseLeftButtonUp += OnUp;
        PreviewMouseRightButtonDown += OnRight;
        DragOver += OnDragOver;
        Drop += OnDrop;
        KeyDown += OnKey;
    }

    /// <summary>Шапка страницы, которая прокручивается вместе со списком.</summary>
    public UIElement? Header { get; set; }

    sealed class HeaderItem(UIElement content) { public UIElement Content { get; } = content; }

    sealed class TemplateSel(DataTemplate header, DataTemplate track) : DataTemplateSelector
    {
        public override DataTemplate SelectTemplate(object item, DependencyObject container) => item is HeaderItem ? header : track;
    }

    sealed class StyleSel(Style header, Style track) : StyleSelector
    {
        public override Style SelectStyle(object item, DependencyObject container) => item is HeaderItem ? header : track;
    }

    public void SetTracks(List<Track> tracks)
    {
        Tracks = tracks;
        if (Header is null) { ItemsSource = tracks; return; }
        var items = new List<object>(tracks.Count + 1) { new HeaderItem(Header) };
        items.AddRange(tracks);
        if (ItemTemplateSelector is null)
        {
            var f = new FrameworkElementFactory(typeof(ContentPresenter));
            f.SetBinding(ContentPresenter.ContentProperty, new System.Windows.Data.Binding(nameof(HeaderItem.Content)));
            var trackTemplate = ItemTemplate;
            ItemTemplate = null;
            ItemTemplateSelector = new TemplateSel(new DataTemplate { VisualTree = f }, trackTemplate);
            var def = (Style)Ui.S("List").Setters.OfType<Setter>().First(x => x.Property == ItemContainerStyleProperty).Value;
            var hs = new Style(typeof(ListBoxItem));
            hs.Setters.Add(new Setter(FocusableProperty, false));
            hs.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            hs.Setters.Add(new Setter(TemplateProperty, new ControlTemplate(typeof(ListBoxItem)) { VisualTree = cp }));
            ItemContainerStyle = null;
            ItemContainerStyleSelector = new StyleSel(hs, def);
            VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Standard);
            Padding = new Thickness(0, 0, 0, 16);
        }
        ItemsSource = items;
    }

    /// <summary>
    /// Страница со списком: верхние элементы (заголовок, кнопка «Назад», обложка, кнопки) закреплены сверху
    /// и не уезжают при прокрутке — прокручивается только список песен.
    /// </summary>
    public static UIElement WithHeader(DockPanel dock, TrackList list)
    {
        var header = new StackPanel();
        foreach (var c in dock.Children.Cast<UIElement>().ToList())
        {
            dock.Children.Remove(c);
            header.Children.Add(c);
        }
        return Ui.Pinned(header, list);
    }

    List<Track> SelectionFor(Track t)
    {
        var sel = SelectedItems.OfType<Track>().ToList();
        return sel.Count > 1 && sel.Contains(t) ? Tracks.Where(sel.Contains).ToList() : [t];
    }

    static Track? TrackAt(object src) =>
        src is DependencyObject d ? Dialogs.FindParent<ListBoxItem>(d)?.DataContext as Track : null;

    void OnButton(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is Button { Tag: "more" } b && b.DataContext is Track t)
        {
            var cm = TrackActions.Menu(SelectionFor(t), Tracks, Playlist);
            Ui.ShowMenu(cm, b);
            e.Handled = true;
        }
    }

    void OnDown(object sender, MouseButtonEventArgs e)
    {
        _down = e.GetPosition(this);
        _downTrack = Dialogs.FindParent<Button>(e.OriginalSource as DependencyObject) is null ? TrackAt(e.OriginalSource) : null;
        _dragged = false;
        if (SelectMode && _downTrack is not null)
        {
            // В режиме выбора клик переключает отметку песни
            if (SelectedItems.Contains(_downTrack)) SelectedItems.Remove(_downTrack); else SelectedItems.Add(_downTrack);
            e.Handled = true;
            return;
        }
        // Клик по уже выделенной группе не должен сбрасывать выделение до начала перетаскивания
        if (_downTrack is not null && SelectedItems.Count > 1 && SelectedItems.Contains(_downTrack) && Keyboard.Modifiers == ModifierKeys.None)
            e.Handled = true;
    }

    void OnMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _downTrack is null || _dragged) return;
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _down.X) < 8 && Math.Abs(p.Y - _down.Y) < 8) return;
        _dragged = true;
        var tracks = SelectionFor(_downTrack);
        MainWindow.Instance.StartTrackDrag(this, tracks);
        _downTrack = null;
    }

    void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragged || _downTrack is null) { _downTrack = null; return; }
        if (SelectMode) { _downTrack = null; return; }
        if (Keyboard.Modifiers != ModifierKeys.None) { _downTrack = null; return; }
        var t = TrackAt(e.OriginalSource);
        if (t is not null && t == _downTrack)
        {
            SelectedItems.Clear();
            SelectedItem = t;
            if (Player.Current == t) MainWindow.Instance.OpenNowPlaying();
            else Player.Play(t, Tracks);
        }
        _downTrack = null;
    }

    void OnRight(object sender, MouseButtonEventArgs e)
    {
        var t = TrackAt(e.OriginalSource);
        if (t is null) return;
        if (!SelectedItems.Contains(t)) { SelectedItems.Clear(); SelectedItem = t; }
        var cm = TrackActions.Menu(SelectionFor(t), Tracks, Playlist);
        cm.Placement = PlacementMode.MousePoint;
        cm.IsOpen = true;
        e.Handled = true;
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        var sel = SelectedItems.OfType<Track>().ToList();
        if (sel.Count == 0) return;
        if (e.Key == Key.Enter) { Player.Play(sel[0], Tracks); e.Handled = true; }
        else if (e.Key == Key.Delete) { TrackActions.RemoveFromApp(sel); e.Handled = true; }
        else if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control) { SelectAll(); e.Handled = true; }
    }

    void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = Reorder is not null && e.Data.GetDataPresent(MainWindow.DragFormat) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
        // Автопрокрутка у краёв
        if (Reorder is not null && FindScroll() is { } sv)
        {
            var y = e.GetPosition(this).Y;
            if (y < 40) sv.ScrollToVerticalOffset(sv.VerticalOffset - 12);
            else if (y > ActualHeight - 40) sv.ScrollToVerticalOffset(sv.VerticalOffset + 12);
        }
    }

    void OnDrop(object sender, DragEventArgs e)
    {
        if (Reorder is null) return;
        var ids = MainWindow.DraggedTracks(e.Data).Select(t => t.Id).ToList();
        if (ids.Count == 0) return;
        var target = TrackAt(e.OriginalSource);
        var index = Tracks.Count;
        if (target is not null && Dialogs.FindParent<ListBoxItem>(e.OriginalSource as DependencyObject) is { } item)
        {
            index = Tracks.IndexOf(target);
            if (e.GetPosition(item).Y > item.ActualHeight / 2) index++;
        }
        Reorder(ids, index);
        e.Handled = true;
    }

    ScrollViewer? FindScroll()
    {
        if (VisualTreeHelper.GetChildrenCount(this) == 0) return null;
        return VisualTreeHelper.GetChild(this, 0) as ScrollViewer;
    }

    public void ScrollToCurrent()
    {
        if (Player.Current is { } t && Tracks.Contains(t))
            Dispatcher.BeginInvoke(() => { ScrollIntoView(t); SelectedItem = t; }, DispatcherPriority.Background);
    }
}
