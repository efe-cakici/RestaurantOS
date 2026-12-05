using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using RestaurantOS.Models;
using RestaurantOS.Services;

namespace RestaurantOS.Views;

public partial class MenuManagementView : UserControl
{
    private readonly MenuManagementService _service = new();
    private IReadOnlyList<MenuManagementItem> _items = Array.Empty<MenuManagementItem>();
    private Dictionary<long, bool> _original = new();
    private Dictionary<long, bool> _draft = new();
    private string _categoryCode = "MC";
    private bool _loaded, _busy, _rendering, _initialized;
    public Func<IReadOnlyDictionary<long, bool>, IReadOnlyDictionary<long, bool>, Task>? SaveHandler { get; set; }
    private int _savedMessageVersion;

private async Task ClearSavedMessageAsync()
{
    int version = ++_savedMessageVersion;
    string message = StatusText.Text;

    await Task.Delay(2000);

    if (version == _savedMessageVersion &&
        StatusText.Text == message)
    {
        StatusText.Text = string.Empty;
    }
}

    public static readonly DependencyProperty CardColumnsProperty = DependencyProperty.Register(
        nameof(CardColumns), typeof(int), typeof(MenuManagementView), new PropertyMetadata(2));
    public int CardColumns
    {
        get => (int)GetValue(CardColumnsProperty);
        private set => SetValue(CardColumnsProperty, value);
    }

    private sealed record ProductCard(MenuManagementItem Item, BitmapSource? Image);
    private MenuManagementCategory CurrentCategory => MenuManagementCategory.All.First(c => c.Code == _categoryCode);
    private bool IsDirty => _draft.Any(p => !_original.TryGetValue(p.Key, out bool old) || old != p.Value);
    private int ActiveCountFor(string code) => _items.Count(i => i.CategoryCode == code && _draft[i.MenuItemId]);

    public MenuManagementView()
    {
        InitializeComponent();
        _initialized = true;
        Render();
    }

    public async Task EnsureLoadedAsync()
    {
        if (_loaded || _busy) return;
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        if (_busy) return;
        SetBusy(true);
        StatusText.Text = "Loading menu...";
        try
        {
            var items = await _service.LoadAsync();
            var flags = items.ToDictionary(i => i.MenuItemId, i => i.IsActive);
            _items = items;
            _original = flags;
            _draft = new(flags);
            _loaded = true;
            StatusText.Text = "";
            Render();
        }
        catch (Exception ex) { StatusText.Text = "Menu could not be loaded: " + ex.Message; }
        finally { SetBusy(false); }
    }

    private void View_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        CardColumns = e.NewSize.Width < 880 ? 1 : 2;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        CategoryTabs.IsEnabled = !busy;
        ActiveList.IsEnabled = !busy;
        ReserveList.IsEnabled = !busy;
        UpdateControls();
    }

    private static SolidColorBrush ColorBrush(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
    private static string CategoryIcon(string code) => code switch
    {
        "MC" => "M2,13 C2,8 7,4 14,4 C19,4 22,7 22,11 C22,17 15,21 9,21 C5,21 2,18 2,13 Z M6,13 C7,9 13,7 17,8 C19,9 17,12 14,12 L11,12 C9,12 9,15 7,15 Z",
        "ST" => "M2,11 L22,11 C21,19 17,22 12,22 C7,22 3,19 2,11 Z M12,9 C8,9 5,6 6,3 C10,3 12,5 12,9 Z M13,8 C13,4 16,2 19,2 C19,6 16,8 13,8 Z",
        "BV" => "M5,8 L19,8 L17,22 L7,22 Z M12,8 L14,2 L20,1 M4,8 L20,8",
        _ => "M3,10 L15,2 L22,8 L22,21 L3,21 Z M3,10 L22,8 M3,15 L22,13 M3,19 L22,17"
    };

    private void Render()
    {
        if (!_initialized) return;
        _rendering = true;
        try
        {
            CategoryTabs.Children.Clear();
            foreach (var c in MenuManagementCategory.All.OrderBy(c => c.Code switch
                     { "MC" => 0, "ST" => 1, "DS" => 2, "BV" => 3, _ => 4 }))
            {
                bool selected = c.Code == _categoryCode;
                var button = new Button
                {
                    Style = (Style)FindResource("ActionButton"),
                    Margin = new Thickness(3,0,3,0), Padding = new Thickness(6,10,6,10),
                    Background = selected ? (Brush)FindResource("GoldBrush") : ColorBrush("#33231B"),
                    BorderBrush = ColorBrush(selected ? "#E9B474" : "#76513A"),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    ToolTip = c.Name
                };
                var layout = new Grid();
                layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var icon = new System.Windows.Shapes.Path { Data = Geometry.Parse(CategoryIcon(c.Code)), Width = 24, Height = 24,
                    Stroke = ColorBrush("#F1C68E"), StrokeThickness = 1.7, Stretch = Stretch.Uniform,
                    StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0,0,7,0) };
                layout.Children.Add(icon);
                var labels = new StackPanel();
                labels.Children.Add(new TextBlock { Text = c.Name, FontSize = 12, FontWeight = FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap, Foreground = ColorBrush("#FFF1E1") });
                labels.Children.Add(new TextBlock { Text = _loaded ? $"{ActiveCountFor(c.Code)} / {c.Total}" : $"Ã¢â‚¬â€ / {c.Total}",
                    FontSize = 12, Foreground = ColorBrush("#FFD098"), Margin = new Thickness(0,2,0,0) });
                labels.Children.Add(new TextBlock { Text = $"Minimum {c.Minimum} active", FontSize = 10,
                    TextWrapping = TextWrapping.Wrap, Foreground = ColorBrush("#DCC1AA") });
                Grid.SetColumn(labels,1); layout.Children.Add(labels);
                button.Content = layout;
                button.Click += (_, _) => { if (_busy || _categoryCode == c.Code) return; _categoryCode = c.Code; Render(); ScrollTop(ActiveList); ScrollTop(ReserveList); };
                CategoryTabs.Children.Add(button);
            }
            var products = _items.Where(x => x.CategoryCode == _categoryCode)
                .OrderBy(x => x.DisplayOrder).ThenBy(x => x.MenuItemId)
                .Select(x => x with { IsActive = _draft[x.MenuItemId] })
                .Select(x => new ProductCard(x, MenuImageService.GetImage(x.ImagePath))).ToList();
            ActiveList.ItemsSource = products.Where(p => p.Item.IsActive).ToList();
            ReserveList.ItemsSource = products.Where(p => !p.Item.IsActive).ToList();
            ActiveList.SelectedIndex = -1;
            ReserveList.SelectedIndex = -1;
            var cat = CurrentCategory;
            int active = products.Count(p => p.Item.IsActive);
            ActiveCount.Text = _loaded ? $"{active} / {cat.Total} Active" : $"Ã¢â‚¬â€ / {cat.Total}";
            ReserveCount.Text = _loaded ? $"{products.Count - active} / {cat.Total} Reserve" : $"Ã¢â‚¬â€ / {cat.Total}";
            ReserveEmpty.Visibility = _loaded && active == products.Count ? Visibility.Visible : Visibility.Collapsed;
            LimitNotice.Visibility = _loaded && active <= cat.Minimum ? Visibility.Visible : Visibility.Collapsed;
            LimitText.Text = $"Minimum active limit reached for {cat.Name}.\nKeep at least {cat.Minimum} items active.";
        }
        finally { _rendering = false; }
        UpdateControls();
    }

    private static void ScrollTop(DependencyObject parent)
    {
        for (int i=0; i<VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent,i);
            if (child is ScrollViewer viewer) { viewer.ScrollToTop(); return; }
            ScrollTop(child);
        }
    }

    private void UpdateControls()
    {
        if (!_initialized) return;
        bool atLimit = _loaded && ActiveCountFor(_categoryCode) <= CurrentCategory.Minimum;
        MoveLock.Visibility = atLimit ? Visibility.Visible : Visibility.Collapsed;
        MoveButton.IsEnabled = _loaded && !_busy && !atLimit && ActiveList.SelectedItem is ProductCard;
        ActivateButton.IsEnabled = _loaded && !_busy && ReserveList.SelectedItem is ProductCard;
        SaveButton.IsEnabled = _loaded && !_busy && IsDirty && SaveHandler != null;
        ResetButton.IsEnabled = !_busy && (!_loaded || IsDirty);
    }

    private void ActiveList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_initialized || _rendering) return;
        if (ActiveList.SelectedItem != null) ReserveList.SelectedIndex = -1;
        UpdateControls();
    }
    private void ReserveList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_initialized || _rendering) return;
        if (ReserveList.SelectedItem != null) ActiveList.SelectedIndex = -1;
        UpdateControls();
    }
    private void Move_Click(object sender, RoutedEventArgs e) => Transfer(false);
    private void Activate_Click(object sender, RoutedEventArgs e) => Transfer(true);
    private void Transfer(bool activate)
    {
        if (!_loaded || _busy) return;
        var card = (activate ? ReserveList : ActiveList).SelectedItem as ProductCard;
        if (card == null || card.Item.CategoryCode != _categoryCode || _draft[card.Item.MenuItemId] == activate) return;
        if (!activate && ActiveCountFor(_categoryCode) <= CurrentCategory.Minimum) return;
        _draft[card.Item.MenuItemId] = activate;
        StatusText.Text = IsDirty ? "Unsaved changes" : "";
        Render();
    }

    private async void Reset_Click(object sender, RoutedEventArgs e) => await ReloadAsync();
    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!_loaded || _busy || !IsDirty || SaveHandler == null) return;
        SetBusy(true);
        try
        {
            await SaveHandler(new Dictionary<long,bool>(_original), new Dictionary<long,bool>(_draft));
            _original = new(_draft);
            StatusText.Text = "Menu changes saved.";
            _ = ClearSavedMessageAsync();
            Render();
        }
        catch (Exception ex) { StatusText.Text = ex.Message; }
        finally { SetBusy(false); }
    }
}
