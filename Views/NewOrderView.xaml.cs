using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using RestaurantOS.Controls;
using RestaurantOS.Models;
using RestaurantOS.Services;


namespace RestaurantOS.Views;

public partial class NewOrderView : UserControl
{
    // TABLE AND GUEST STATE

    private long? _selectedTableId;

    private bool _isGuestSetupConfirmed;
    private int _preparationSpeedMultiplier = 1;

    private bool _isPlacingOrder;
    private bool _isDraftConfirmationOpen;

    public Func<OrderPlacementRequest, Task<PlacedOrderResult>>?
        PlaceOrderHandler { get; set; }

    private GuestDraft? _activeGuest;
    private bool _isActiveGuestExpanded = false;

    private readonly List<GuestDraft> _guests = new();

    private sealed class GuestDraft
    {
        public string? Gender { get; set; }

        public Dictionary<long, DraftOrderItem> Products { get; }
            = new();
    }

    private sealed class DraftOrderItem
    {
        public MenuProduct Product { get; }

        public int Quantity { get; set; } = 1;

        public decimal LineTotal =>
            Product.PriceUsd * Quantity;

        public DraftOrderItem(MenuProduct product)
        {
            Product = product;
        }
    }

    // MENU STATE

    private readonly MenuService _menuService = new();

    private sealed record MenuProduct(
        long MenuItemId,
        string Name,
        decimal PriceUsd,
        string? ImagePath,
        string CategoryCode);

    private List<MenuProduct> _menuProducts = new();

    private readonly List<Button> _productAddButtons = new();

    private string _selectedCategory = "MC";

    private bool _isMenuLoading;

    // TABLE VISUAL STATE

    private readonly Dictionary<long, Rectangle>
        _tableColors = new();

    private readonly Dictionary<long, Rectangle>
        _tableHitboxes = new();

    private readonly Dictionary<long, TableDetailState>
        _tableStates = new();

    private static readonly Brush SelectedTableBrush =
        new SolidColorBrush(Color.FromRgb(35, 141, 73));

    private static readonly Brush UnavailableTableBrush =
        new SolidColorBrush(Color.FromRgb(184, 42, 53));

    private record TablePosition(
        long TableId,
        double X,
        double Y,
        double Width,
        double Height);

    private static readonly TablePosition[] TablePositions =
    {
        // Ground floor - back row
        new(1, 348, 585, 132, 80),
        new(2, 647, 585, 132, 80),
        new(3, 955, 585, 134, 80),

        // Ground floor - front row
        new(4, 199, 752, 139, 84),
        new(5, 505, 752, 139, 84),
        new(6, 817, 752, 139, 84),
        new(7, 1130, 752, 139, 84),

        // Upper floor - back row
        new(8, 384, 92, 140, 87),
        new(9, 685, 92, 140, 87),
        new(10, 996, 92, 140, 87),

        // Upper floor - front row
        new(11, 370, 301, 141, 87),
        new(12, 690, 301, 142, 87),
        new(13, 1010, 301, 142, 87)
    };

    // CONSTRUCTOR

    public NewOrderView()
    {
        InitializeComponent();

        CreateTableSelectionLayers();

        ChangeTableButton.Click += ChangeTable_Click;
        AddGuestButton.Click += AddGuest_Click;
        RemoveGuestButton.Click += RemoveGuest_Click;
        ConfirmGuestsButton.Click += ConfirmGuests_Click;
        NormalSpeedButton.Click +=
            (_, _) => SelectPreparationSpeed(1);

        FastSpeedButton.Click +=
            (_, _) => SelectPreparationSpeed(10);

        PlaceOrderButton.Click += PlaceOrder_Click;

        MainCoursesCategoryButton.Click +=
            (_, _) => SelectMenuCategory("MC");

        StartersCategoryButton.Click +=
            (_, _) => SelectMenuCategory("ST");

        DessertsCategoryButton.Click +=
            (_, _) => SelectMenuCategory("DS");

        BeveragesCategoryButton.Click +=
            (_, _) => SelectMenuCategory("BV");

        RefreshTableVisuals();
        RefreshPreparationSpeedButtons();
    }

    // ==========================================
    // MENU DATA
    // ==========================================

    public async Task RefreshMenuAsync()
    {
        if (_isMenuLoading)
            return;

        _isMenuLoading = true;

        try
        {
            var items =
                await _menuService.GetActiveMenuAsync();

            _menuProducts = items
                .Select(item => new MenuProduct(
                    item.MenuItemId,
                    item.NameEn,
                    item.PriceUsd,
                    item.ImagePath,
                    item.CategoryCode))
                .ToList();

            RefreshMenuItems();
        }
        catch (Exception ex)
        {
            _menuProducts.Clear();
            _productAddButtons.Clear();

            MenuItemsPanel.Children.Clear();

            MenuItemsPanel.Children.Add(new TextBlock
            {
                Text = "Menu could not be loaded.",

                Foreground = new SolidColorBrush(
                    Color.FromRgb(226, 82, 79)),

                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(8)
            });

            System.Diagnostics.Debug.WriteLine(
                $"Menu loading failed: {ex}");
        }
        finally
        {
            _isMenuLoading = false;
        }
    }

    private void SelectMenuCategory(string categoryCode)
    {
        _selectedCategory = categoryCode;

        RefreshCategoryButtons();

        RefreshMenuItems();

        MenuScrollViewer.ScrollToTop();
    }

    
private void RefreshCategoryButtons()
{
    var selectedBrush =
        (Brush)FindResource("NewOrderSelectedBackground");

    var normalBrush =
        (Brush)FindResource("NewOrderButtonBackground");

    var selectedBorder =
        SummaryBrush(245, 188, 117);

    var normalBorder =
        SummaryBrush(146, 96, 60);

    void UpdateButton(Button button, string code)
    {
        bool selected = _selectedCategory == code;

        button.Background =
            selected ? selectedBrush : normalBrush;

        button.BorderBrush =
            selected ? selectedBorder : normalBorder;
    }

    UpdateButton(MainCoursesCategoryButton, "MC");
    UpdateButton(StartersCategoryButton, "ST");
    UpdateButton(DessertsCategoryButton, "DS");
    UpdateButton(BeveragesCategoryButton, "BV");
}

    private void RefreshMenuItems()
    {
        MenuItemsPanel.Children.Clear();

        _productAddButtons.Clear();

        var categoryProducts = _menuProducts
            .Where(product =>
                product.CategoryCode == _selectedCategory);

        foreach (var product in categoryProducts)
        {
            MenuItemsPanel.Children.Add(
                CreateMenuProductCard(product));
        }

        RefreshProductButtons();
    }

    // ==========================================
    // MENU PRODUCT CARDS
    // ==========================================

    private Border CreateMenuProductCard(MenuProduct product)
    {
        var card = new Border
        {
            Background = (Brush)FindResource("NewOrderProductBackground"),

            BorderBrush = new SolidColorBrush(
                Color.FromRgb(118, 80, 49)),

            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 0, 8),

            MinHeight = 78
        };

        var row = new Grid();

        row.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = new GridLength(76)
            });

        row.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = new GridLength(
                    1, GridUnitType.Star)
            });

        row.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = GridLength.Auto
            });

        // Product image

        var image = new Image
        {
            Width = 70,
            Height = 62,

            Source = MenuImageService.GetImage(
                product.ImagePath),

            Stretch = Stretch.Uniform,

            HorizontalAlignment =
                HorizontalAlignment.Center,

            VerticalAlignment =
                VerticalAlignment.Center
        };

        RenderOptions.SetBitmapScalingMode(
            image,
            BitmapScalingMode.HighQuality);

        if (image.Source != null)
        {
            Grid.SetColumn(image, 0);
            row.Children.Add(image);
        }
        else
        {
            var placeholder = new TextBlock
            {
                Text = "\u2014",
                FontSize = 24,
                Foreground = Brushes.Gray,

                HorizontalAlignment =
                    HorizontalAlignment.Center,

                VerticalAlignment =
                    VerticalAlignment.Center
            };

            Grid.SetColumn(placeholder, 0);
            row.Children.Add(placeholder);
        }

        // Product name and price

        var details = new StackPanel
        {
            Margin = new Thickness(7, 0, 5, 0),

            VerticalAlignment =
                VerticalAlignment.Center
        };

        var nameText = new TextBlock
        {
            Text = product.Name,

            FontSize = 13,

            FontWeight = FontWeights.SemiBold,

            Foreground = new SolidColorBrush(
                Color.FromRgb(245, 233, 223)),

            TextWrapping = TextWrapping.Wrap
        };

        var priceText = new TextBlock
        {
            Text = "$" + product.PriceUsd.ToString(
                "F2",
                CultureInfo.InvariantCulture),

            FontSize = 13,

            FontWeight = FontWeights.Medium,

            Foreground = new SolidColorBrush(
                Color.FromRgb(245, 186, 118)),

            Margin = new Thickness(0, 6, 0, 0)
        };

        details.Children.Add(nameText);
        details.Children.Add(priceText);

        Grid.SetColumn(details, 1);
        row.Children.Add(details);

        // Add product button

        var addButton = new Button
        {
            Style = (Style)FindResource(
                "OrderButtonStyle"),

            Content = "+",

            FontSize = 19,

            Width = 30,
            Height = 32,

            Padding = new Thickness(0),

            Background = (Brush)FindResource("NewOrderProductAddBackground"),

            BorderBrush = (Brush)FindResource("NewOrderProductAddBorder"),

            VerticalAlignment =
                VerticalAlignment.Center,

            Tag = product,

            IsEnabled = CanAddProducts(),

            ToolTip = "Add product"
        };

        addButton.Click += (_, _) =>
        {
            AddProductToActiveGuest(product);
        };

        _productAddButtons.Add(addButton);

        Grid.SetColumn(addButton, 2);
        row.Children.Add(addButton);

        card.Child = row;

        return card;
    }

    // ==========================================
    // ORDER DRAFT
    // ==========================================

    private bool CanAddProducts()
    {
        return !_isPlacingOrder &&
               _isGuestSetupConfirmed &&
               _activeGuest != null &&
               _guests.Contains(_activeGuest) &&
               _selectedTableId.HasValue &&
               IsTableAvailable(_selectedTableId.Value);
    }

    private void RefreshProductButtons()
    {
        bool canAdd = CanAddProducts();
        // Keep the next required step prominent; Place Order takes priority
        // once all existing order validations are satisfied.
        bool guideProducts = canAdd && !CanPlaceOrder();
        var background = (Brush)FindResource(guideProducts
            ? "NewOrderGuideGoldBackground" : "NewOrderProductAddBackground");
        var border = (Brush)FindResource(guideProducts
            ? "NewOrderGuideGoldBorder" : "NewOrderProductAddBorder");
        var foreground = (Brush)FindResource("NewOrderGuideGoldText");

        foreach (var button in _productAddButtons)
        {
            button.IsEnabled = canAdd;
            button.Background = background;
            button.BorderBrush = border;
            if (guideProducts)
                button.Foreground = foreground;
            else
                button.ClearValue(Control.ForegroundProperty);

            ToolTipService.SetShowOnDisabled(button, true);
            button.ToolTip = canAdd ? "Add product" :
                (_isGuestSetupConfirmed ? "Select an available table and guest." :
                    "Confirm guests before adding products.");
        }
    }

    private void AddProductToActiveGuest(MenuProduct product)
    {
        if (!CanAddProducts() || _activeGuest == null)
            return;

        if (_activeGuest.Products.TryGetValue(
            product.MenuItemId,
            out var existingItem))
        {
            if (existingItem.Quantity == int.MaxValue)
                return;

            existingItem.Quantity++;
        }
        else
        {
            _activeGuest.Products.Add(
                product.MenuItemId,
                new DraftOrderItem(product));
        }
        _isActiveGuestExpanded = false;

        RefreshConfirmedGuestCards();
    }

    private decimal GetGuestTotal(GuestDraft guest)
    {
        return guest.Products.Values
            .Sum(item => item.LineTotal);
    }

    private void RefreshOrderTotal()
    {
        decimal total = _isGuestSetupConfirmed
            ? _guests.Sum(guest => GetGuestTotal(guest))
            : 0m;

        OrderTotalText.Text =
            "$" + total.ToString(
                "F2",
                CultureInfo.InvariantCulture);
    }

    // ==========================================
    // PREPARATION SPEED AND ORDER PLACEMENT
    // ==========================================

    private void SelectPreparationSpeed(int multiplier)
    {
        if (_isPlacingOrder || (multiplier != 1 && multiplier != 10))
            return;

        _preparationSpeedMultiplier = multiplier;
        RefreshPreparationSpeedButtons();
    }

   
private void RefreshPreparationSpeedButtons()
{
    var selectedBrush =
        (Brush)FindResource("NewOrderSelectedBackground");

    var normalBrush =
        (Brush)FindResource("NewOrderButtonBackground");

    var selectedBorder =
        SummaryBrush(245, 188, 117);

    var normalBorder =
        SummaryBrush(146, 96, 60);

    bool normalSelected =
        _preparationSpeedMultiplier == 1;

    NormalSpeedButton.Background =
        normalSelected ? selectedBrush : normalBrush;

    NormalSpeedButton.BorderBrush =
        normalSelected ? selectedBorder : normalBorder;

    FastSpeedButton.Background =
        normalSelected ? normalBrush : selectedBrush;

    FastSpeedButton.BorderBrush =
        normalSelected ? normalBorder : selectedBorder;
}

    // Protect an existing unsubmitted order from menu deactivation.
    public bool ContainsDraftProducts(IEnumerable<long> menuItemIds)
    {
        var ids = new HashSet<long>(menuItemIds);
        return _guests.Any(guest => guest.Products.Keys.Any(ids.Contains));
    }

    private bool CanPlaceOrder()
    {
        return !_isPlacingOrder &&
               PlaceOrderHandler != null &&
               CanAddProducts() &&
               _guests.Count >= 1 &&
               _guests.Count <= 4 &&
               _guests.All(guest =>
                   (guest.Gender == "Male" || guest.Gender == "Female") &&
                   guest.Products.Count > 0 &&
                   guest.Products.Values.All(item => item.Quantity > 0));
    }

    private async void PlaceOrder_Click(object sender, RoutedEventArgs e)
    {
        var handler = PlaceOrderHandler;

        if (!CanPlaceOrder() || handler == null || !_selectedTableId.HasValue)
            return;

        var guests = _guests
            .Select((guest, index) => new OrderGuestRequest(
                index + 1,
                guest.Gender!,
                guest.Products.Values
                    .Select(item => new OrderProductRequest(
                        item.Product.MenuItemId,
                        item.Quantity))
                    .ToList()))
            .ToList();

        var request = new OrderPlacementRequest(
            _selectedTableId.Value,
            _preparationSpeedMultiplier,
            guests);

        _isPlacingOrder = true;
        IsEnabled = false;
        PlaceOrderButton.Content = "Placing Order...";
        RefreshGuestControls();

        try
        {
            await handler(request);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "The order could not be placed.\n\n" + ex.Message,
                "RestaurantOS - Order Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            _isPlacingOrder = false;
            IsEnabled = true;
            PlaceOrderButton.Content = "Place Order";
            RefreshGuestControls();
            return;
        }

        try
        {
            // The order has been saved. Clear the draft before enabling input.
            if (IsTableAvailable(request.TableId))
                _tableStates[request.TableId] = TableDetailState.Preparing;

            _selectedTableId = null;
            _guests.Clear();
            _activeGuest = null;
            _isActiveGuestExpanded = false;
            _preparationSpeedMultiplier = 1;

            RefreshGuestRows();
            RefreshTableVisuals();
            RefreshPreparationSpeedButtons();
        }
        finally
        {
            _isPlacingOrder = false;
            IsEnabled = true;
            PlaceOrderButton.Content = "Place Order";
            RefreshGuestControls();
        }
    }

    // ==========================================
    // TABLE SELECTION LAYERS
    // ==========================================

    private void CreateTableSelectionLayers()
    {
        TableColorLayer.Children.Clear();
        TableSelectionLayer.Children.Clear();

        _tableColors.Clear();
        _tableHitboxes.Clear();

        foreach (var table in TablePositions)
        {
            var colorOverlay = new Rectangle
            {
                Width = table.Width,
                Height = table.Height,

                RadiusX = 15,
                RadiusY = 15,

                Fill = Brushes.Transparent,

                Opacity = 0.76,

                IsHitTestVisible = false
            };

            Canvas.SetLeft(colorOverlay, table.X);
            Canvas.SetTop(colorOverlay, table.Y);

            TableColorLayer.Children.Add(colorOverlay);

            _tableColors.Add(
                table.TableId,
                colorOverlay);

            var hitbox = new Rectangle
            {
                Width = table.Width + 58,
                Height = table.Height + 32,

                RadiusX = 18,
                RadiusY = 18,

                Fill = Brushes.Transparent,

                Tag = table.TableId,

                Cursor = Cursors.Arrow
            };

            Canvas.SetLeft(hitbox, table.X - 29);
            Canvas.SetTop(hitbox, table.Y - 25);

            hitbox.MouseLeftButtonDown +=
                TableSelection_Click;

            TableSelectionLayer.Children.Add(hitbox);

            _tableHitboxes.Add(
                table.TableId,
                hitbox);
        }
    }

    public void UpdateTableStates(
        IReadOnlyDictionary<long, TableDetailState> states)
    {
        _tableStates.Clear();

        foreach (var state in states)
        {
            _tableStates[state.Key] = state.Value;
        }

        // Keep a draft with products if the table becomes unavailable.
        // Placement remains disabled until the table is available again.
        if (!_isPlacingOrder &&
            !_isDraftConfirmationOpen &&
            _selectedTableId.HasValue &&
            !IsTableAvailable(_selectedTableId.Value) &&
            !HasDraftProducts())
        {
            _selectedTableId = null;

            _guests.Clear();

            RefreshGuestRows();
        }

        RefreshTableVisuals();
    }

    private bool IsTableAvailable(long tableId)
    {
        return _tableStates.TryGetValue(
            tableId,
            out var state)
            && state == TableDetailState.Available;
    }

    private void TableSelection_Click(
        object sender,
        MouseButtonEventArgs e)
    {
        if (sender is not Rectangle hitbox ||
            hitbox.Tag is not long tableId)
        {
            return;
        }

        e.Handled = true;

        TrySelectTable(tableId);
    }

    // Used by the existing map selection and the Table Detail shortcut.
    // A same-table shortcut preserves the current draft exactly as it is.
    public bool TrySelectTable(long tableId, Func<bool>? canCommit = null)
    {
        if (_isPlacingOrder || _isDraftConfirmationOpen ||
            !IsTableAvailable(tableId) || !_tableHitboxes.ContainsKey(tableId) ||
            (canCommit != null && !canCommit()))
            return false;

        if (_selectedTableId == tableId)
            return true;

        long? previousTableId = _selectedTableId;
        if (!ConfirmTableDraftDiscard())
            return false;

        // A modal confirmation pumps the dispatcher: recheck before discarding.
        if (_isPlacingOrder || _isDraftConfirmationOpen ||
            _selectedTableId != previousTableId || !IsTableAvailable(tableId) ||
            (canCommit != null && !canCommit()))
            return false;

        _selectedTableId = tableId;
        _guests.Clear();
        RefreshGuestRows();
        RefreshTableVisuals();
        return true;
    }

    private void ChangeTable_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_isPlacingOrder || _isDraftConfirmationOpen ||
            !_selectedTableId.HasValue)
        {
            return;
        }

        long? previousTableId = _selectedTableId;

        if (!ConfirmTableDraftDiscard() ||
            _isPlacingOrder || _selectedTableId != previousTableId)
        {
            return;
        }

        _selectedTableId = null;

        _guests.Clear();

        RefreshGuestRows();

        RefreshTableVisuals();
    }

    private void RefreshTableVisuals()
    {
        foreach (var table in TablePositions)
        {
            long tableId = table.TableId;

            bool stateKnown =
                _tableStates.ContainsKey(tableId);

            bool available =
                IsTableAvailable(tableId);

            bool selected =
                available &&
                _selectedTableId == tableId;

            Rectangle overlay =
                _tableColors[tableId];

            Rectangle hitbox =
                _tableHitboxes[tableId];

            if (!stateKnown)
            {
                overlay.Fill = Brushes.Transparent;
            }
            else if (!available)
            {
                overlay.Fill = UnavailableTableBrush;
            }
            else if (selected)
            {
                overlay.Fill = SelectedTableBrush;
            }
            else
            {
                overlay.Fill = Brushes.Transparent;
            }

            hitbox.Cursor = available
                ? Cursors.Hand
                : Cursors.Arrow;

            hitbox.IsHitTestVisible = available;
        }

        SelectedTableText.Text =
            _selectedTableId.HasValue
                ? $"Table {_selectedTableId.Value:D2}" +
                  (IsTableAvailable(_selectedTableId.Value)
                      ? string.Empty : " (Unavailable)")
                : "\u2014";

        ChangeTableButton.IsEnabled =
            _selectedTableId.HasValue;

        RefreshGuestControls();
    }

    // ==========================================
    // GUEST SETUP
    // ==========================================

    private void AddGuest_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!_selectedTableId.HasValue ||
            !IsTableAvailable(_selectedTableId.Value) ||
            _guests.Count >= 4)
        {
            return;
        }

        _guests.Add(new GuestDraft());

        RefreshGuestRows();
    }

    private void RemoveGuest_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_guests.Count == 0)
            return;

        TryRemoveGuest(_guests[_guests.Count - 1]);
    }

    // ==========================================
    // DRAFT LOSS PROTECTION
    // ==========================================

    private bool HasDraftProducts()
    {
        return _guests.Any(guest => guest.Products.Count > 0);
    }

    private bool ConfirmDraftAction(
        string title,
        string context,
        string message,
        string confirmText)
    {
        if (_isPlacingOrder || _isDraftConfirmationOpen)
            return false;

        _isDraftConfirmationOpen = true;

        try
        {
            return ConfirmationDialog.Confirm(
                owner: Window.GetWindow(this),
                title: title,
                context: context,
                message: message,
                confirmText: confirmText,
                cancelText: "Keep Draft");
        }
        finally
        {
            _isDraftConfirmationOpen = false;
        }
    }

    private bool ConfirmTableDraftDiscard()
    {
        if (!HasDraftProducts())
            return true;

        string context = _selectedTableId.HasValue
            ? $"Table {_selectedTableId.Value:D2}"
            : "Current draft";

        return ConfirmDraftAction(
            "Change table?",
            context,
            "Changing the table will remove all guests and products " +
            "from the current order draft.",
            "Change Table");
    }

    private void TryRemoveGuest(GuestDraft guest)
    {
        if (_isPlacingOrder || _isDraftConfirmationOpen)
            return;

        int guestIndex = _guests.IndexOf(guest);
        if (guestIndex < 0)
            return;

        long? previousTableId = _selectedTableId;

        if (guest.Products.Count > 0)
        {
            string context = _selectedTableId.HasValue
                ? $"Table {_selectedTableId.Value:D2}  \u00B7  Guest {guestIndex + 1}"
                : $"Guest {guestIndex + 1}";

            if (!ConfirmDraftAction(
                "Remove guest?",
                context,
                "All products assigned to this guest will be removed " +
                "from the order draft. Other guests will be kept.",
                "Remove Guest"))
            {
                return;
            }
        }

        if (_isPlacingOrder || _selectedTableId != previousTableId ||
            !_guests.Remove(guest))
        {
            return;
        }

        RefreshGuestRows();
    }

    private void RefreshGuestControls()
    {
        bool tableSelected =
            _selectedTableId.HasValue &&
            IsTableAvailable(_selectedTableId.Value);

        // Highlight the table frame only until a table has been selected.
        // Existing draft protection and table selection rules remain unchanged.
        bool needsTable = !_selectedTableId.HasValue && !_isPlacingOrder;
        TableSelectionFrame.BorderBrush = (Brush)FindResource(needsTable
            ? "NewOrderTableFrameActiveBorder" : "NewOrderTableFrameBorder");
        TableSelectionGlow.Opacity = needsTable ? 1.0 : 0.0;

        bool allGendersSelected =
            _guests.Count > 0 &&
            _guests.TrueForAll(
                guest => guest.Gender == "Male" ||
                         guest.Gender == "Female");

        GuestCountText.Text = $"{_guests.Count}/4";

        AddGuestButton.IsEnabled =
            tableSelected && _guests.Count < 4;

        // Highlight the first guest action only while a table has no guests.
        if (tableSelected && _guests.Count == 0 && !_isPlacingOrder)
        {
            AddGuestButton.Background = (Brush)FindResource("NewOrderGuideGoldBackground");
            AddGuestButton.BorderBrush = (Brush)FindResource("NewOrderGuideGoldBorder");
            AddGuestButton.Foreground = (Brush)FindResource("NewOrderGuideGoldText");
        }
        else
        {
            AddGuestButton.ClearValue(Control.BackgroundProperty);
            AddGuestButton.ClearValue(Control.BorderBrushProperty);
            AddGuestButton.ClearValue(Control.ForegroundProperty);
        }

        RemoveGuestButton.IsEnabled =
            tableSelected && _guests.Count > 0;

        ConfirmGuestsButton.IsEnabled =
            tableSelected &&
            _guests.Count >= 1 &&
            _guests.Count <= 4 &&
            allGendersSelected &&
            !_isGuestSetupConfirmed;

        ConfirmGuestsButton.Content =
            _isGuestSetupConfirmed
                ? "Confirmed"
                : "Confirm";

        PlaceOrderButton.IsEnabled = CanPlaceOrder();

        ToolTipService.SetShowOnDisabled(ConfirmGuestsButton, true);
        ConfirmGuestsButton.ToolTip = _isGuestSetupConfirmed
            ? "Guests confirmed. Choose products from the menu."
            : !tableSelected ? "Select an available table first."
            : _guests.Count == 0 ? "Add at least one guest."
            : !allGendersSelected ? "Choose a gender for every guest."
            : "Confirm guests to start adding products.";

        ToolTipService.SetShowOnDisabled(PlaceOrderButton, true);
        PlaceOrderButton.ToolTip = PlaceOrderButton.IsEnabled
            ? "Place the order."
            : "Confirm guests and add at least one product for every guest.";

        RefreshProductButtons();
    }

    private void RefreshGuestRows()
    {
        InvalidateGuestConfirmation();

        GuestSetupPanel.Children.Clear();

        for (int i = 0; i < _guests.Count; i++)
        {
            GuestDraft guest = _guests[i];

            var card = new Border
            {
                Background = (Brush)FindResource("NewOrderProductBackground"),

                BorderBrush = new SolidColorBrush(
                    guest.Gender != null
                        ? Color.FromRgb(189, 136, 88)
                        : Color.FromRgb(128, 84, 56)),

                BorderThickness = new Thickness(1),

                CornerRadius = new CornerRadius(9),

                Padding = new Thickness(8, 5, 8, 5),

                Margin = new Thickness(2, 2, 2, 9),

                MinHeight = 43,

                Effect = guest.Gender != null
                    ? new DropShadowEffect
                    {
                        Color = Color.FromRgb(
                            245, 186, 118),

                        BlurRadius = 7,
                        ShadowDepth = 0,
                        Opacity = 0.22
                    }
                    : null
            };

            var row = new Grid();

            row.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = new GridLength(
                        1, GridUnitType.Star)
                });

            row.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = GridLength.Auto
                });

            row.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = GridLength.Auto
                });

            row.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = GridLength.Auto
                });

            // Guest number

            var guestLabel = new TextBlock
            {
                Text = $"Guest {i + 1}",

                FontSize = 11,

                FontWeight = FontWeights.SemiBold,

                Foreground = new SolidColorBrush(
                    Color.FromRgb(245, 233, 223)),

                VerticalAlignment =
                    VerticalAlignment.Center
            };

            Grid.SetColumn(guestLabel, 0);
            row.Children.Add(guestLabel);

            // Male button

            var maleButton =
                CreateGenderButton(guest, "Male");

            Grid.SetColumn(maleButton, 1);
            row.Children.Add(maleButton);

            // Female button

            var femaleButton =
                CreateGenderButton(guest, "Female");

            Grid.SetColumn(femaleButton, 2);
            row.Children.Add(femaleButton);

            // Delete button

            var deleteButton = new Button
            {
                Style = (Style)FindResource(
                    "OrderButtonStyle"),

                Width = 25,
                Height = 29,

                Padding = new Thickness(0),

                Margin = new Thickness(3, 0, 0, 0),

                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),

                ToolTip = "Remove guest"
            };

            var trashIcon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(
                    "M3,6 L17,6 M7,6 L7,3 L13,3 L13,6 " +
                    "M5,6 L6,18 L14,18 L15,6 " +
                    "M8,9 L8,15 M12,9 L12,15"),

                Stroke = new SolidColorBrush(
                    Color.FromRgb(226, 82, 79)),

                StrokeThickness = 1.6,

                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,

                Width = 15,
                Height = 18,

                Stretch = Stretch.Uniform
            };

            deleteButton.Content = trashIcon;

            deleteButton.Click += (_, _) => TryRemoveGuest(guest);

            Grid.SetColumn(deleteButton, 3);
            row.Children.Add(deleteButton);

            card.Child = row;

            GuestSetupPanel.Children.Add(card);
        }

        RefreshGuestControls();
    }

    private Button CreateGenderButton(
        GuestDraft guest,
        string gender)
    {
        bool isSelected = guest.Gender == gender;
        bool isMale = gender == "Male";

        var button = new Button
        {
            Style = (Style)FindResource(
                "OrderButtonStyle"),

            Width = 29,
            Height = 32,

            Padding = new Thickness(0),

            Margin = new Thickness(3, 0, 0, 0),

            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,

            BorderThickness = new Thickness(0),

            ToolTip = gender
        };

        var symbol = new TextBlock
        {
            Text = isMale
                ? "\u2642\uFE0E"
                : "\u2640\uFE0E",

            FontFamily =
                new FontFamily("Segoe UI Symbol"),

            FontSize = 23,

            FontWeight = FontWeights.SemiBold,

            Foreground = new SolidColorBrush(
                isMale
                    ? Color.FromRgb(129, 191, 255)
                    : Color.FromRgb(243, 157, 191)),

            Opacity = isSelected ? 1.0 : (guest.Gender == null ? 0.85 : 0.35),

            HorizontalAlignment =
                HorizontalAlignment.Center,

            VerticalAlignment =
                VerticalAlignment.Center
        };

        button.Content = symbol;

        button.Click += (_, _) =>
        {
            if (guest.Gender == gender)
                return;

            guest.Gender = gender;

            RefreshGuestRows();
        };

        return button;
    }

    // ==========================================
    // GUEST CONFIRMATION
    // ==========================================

    private void ConfirmGuests_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!_selectedTableId.HasValue ||
            !IsTableAvailable(_selectedTableId.Value) ||
            _guests.Count < 1 ||
            _guests.Count > 4)
        {
            return;
        }

        if (!_guests.TrueForAll(
            guest => guest.Gender == "Male" ||
                     guest.Gender == "Female"))
        {
            return;
        }

        _isGuestSetupConfirmed = true;

_activeGuest = _guests[0];
_isActiveGuestExpanded = false;

SummaryTableText.Text =
    $"Table {_selectedTableId.Value:D2}   -   " +
    $"{_guests.Count} " +
    (_guests.Count == 1 ? "Guest" : "Guests");

RefreshGuestControls();

RefreshConfirmedGuestCards();
}

    private void InvalidateGuestConfirmation()
    {
        _isGuestSetupConfirmed = false;
        _isActiveGuestExpanded = false;

        _activeGuest = null;

        GuestOrderCardsPanel.Children.Clear();

        SummaryTableText.Text = "Table   -   0 Guests";

        OrderTotalText.Text = "$0.00";

        PlaceOrderButton.IsEnabled = false;

        RefreshProductButtons();
    }

    // ==========================================
    // ORDER SUMMARY
    // ==========================================

   
    private void RefreshConfirmedGuestCards()
    {
        GuestOrderCardsPanel.Children.Clear();

        RefreshOrderTotal();
        RefreshGuestControls();

        if (!_isGuestSetupConfirmed)
            return;

        for (int i = 0; i < _guests.Count; i++)
        {
            GuestDraft guest = _guests[i];

            bool isActive =
                ReferenceEquals(_activeGuest, guest);

            bool isExpanded =
                isActive && _isActiveGuestExpanded;

            bool isMale = guest.Gender == "Male";

            // Main guest card
            var card = new Border
            {
                Background = (Brush)FindResource("NewOrderProductBackground"),

                BorderBrush = isActive
                    ? SummaryBrush(245, 186, 118)
                    : SummaryBrush(128, 84, 56),

                BorderThickness = new Thickness(1),

                CornerRadius = new CornerRadius(9),

                Padding = new Thickness(8),

                Margin = new Thickness(1, 1, 5, 10)
            };

            var content = new StackPanel();

            // GUEST HEADER

            var headerButton = new Button
            {
                Style = (Style)FindResource(
                    "OrderButtonStyle"),

                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),

                Padding = new Thickness(3, 5, 3, 5),

                HorizontalContentAlignment =
                    HorizontalAlignment.Stretch
            };

            var header = new Grid();

            header.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = GridLength.Auto
                });

            header.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = new GridLength(
                        1, GridUnitType.Star)
                });

            header.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = GridLength.Auto
                });

            header.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = GridLength.Auto
                });

            // Gender symbol

            var genderIcon = new TextBlock
            {
                Text = isMale
                    ? "\u2642\uFE0E"
                    : "\u2640\uFE0E",

                FontFamily =
                    new FontFamily("Segoe UI Symbol"),

                FontSize = 20,

                Foreground = isMale
                    ? SummaryBrush(129, 191, 255)
                    : SummaryBrush(243, 157, 191),

                Margin = new Thickness(0, 0, 8, 0),

                VerticalAlignment =
                    VerticalAlignment.Center
            };

            Grid.SetColumn(genderIcon, 0);
            header.Children.Add(genderIcon);

            // Guest number

            var guestLabel = new TextBlock
            {
                Text = $"Guest {i + 1}",

                FontSize = 13,

                FontWeight = FontWeights.SemiBold,

                Foreground = SummaryBrush(245, 233, 223),

                VerticalAlignment =
                    VerticalAlignment.Center
            };

            Grid.SetColumn(guestLabel, 1);
            header.Children.Add(guestLabel);

            // Guest total

            var guestPrice = new TextBlock
            {
                Text = FormatSummaryPrice(
                    GetGuestTotal(guest)),

                FontSize = 12,

                Foreground = SummaryBrush(245, 186, 118),

                Margin = new Thickness(4, 0, 8, 0),

                VerticalAlignment =
                    VerticalAlignment.Center
            };

            Grid.SetColumn(guestPrice, 2);
            header.Children.Add(guestPrice);

            // Expand / collapse arrow

            var arrow = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(
                    isExpanded
                        ? "M2,8 L7,3 L12,8"
                        : "M2,3 L7,8 L12,3"),

                Stroke = SummaryBrush(206, 180, 159),

                StrokeThickness = 1.7,

                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,

                Width = 12,
                Height = 8,

                Stretch = Stretch.Uniform,

                VerticalAlignment =
                    VerticalAlignment.Center
            };

            Grid.SetColumn(arrow, 3);
            header.Children.Add(arrow);

            headerButton.Content = header;

            headerButton.Click += (_, _) =>
            {
                if (ReferenceEquals(_activeGuest, guest))
                {
                    _isActiveGuestExpanded =
                        !_isActiveGuestExpanded;
                }
                else
                {
                    _activeGuest = guest;

                    _isActiveGuestExpanded = true;
                }

                RefreshConfirmedGuestCards();
            };

            content.Children.Add(headerButton);

            // EXPANDED CARD

            if (isExpanded)
            {
                content.Children.Add(new Border
                {
                    Height = 1,

                    Background =
                        SummaryBrush(128, 84, 56),

                    Margin =
                        new Thickness(2, 7, 2, 8)
                });

                if (guest.Products.Count == 0)
                {
                    content.Children.Add(new TextBlock
                    {
                        Text = "No items yet",

                        FontSize = 11,

                        Foreground =
                            SummaryBrush(173, 146, 123),

                        Margin =
                            new Thickness(4, 8, 4, 8),

                        HorizontalAlignment =
                            HorizontalAlignment.Center
                    });
                }
                else
                {
                    foreach (var item in guest.Products.Values)
                    {
                        content.Children.Add(
                            CreateSummaryProductRow(
                                guest, item));
                    }
                }
            }

            // COLLAPSED CARD: SMALL PRODUCT IMAGES

            else if (guest.Products.Count > 0)
            {
                var productIcons = new WrapPanel
                {
                    Orientation = Orientation.Horizontal,

                    Margin = new Thickness(5, 6, 2, 2)
                };

                foreach (var item in guest.Products.Values)
                {
                    var iconGroup = new StackPanel
                    {
                        Orientation =
                            Orientation.Horizontal,

                        Margin =
                            new Thickness(0, 0, 7, 4),

                        ToolTip =
                            $"{item.Product.Name} \u00D7{item.Quantity}"
                    };

                    iconGroup.Children.Add(
                        CreateSummaryProductImage(
                            item.Product, 24));

                    if (item.Quantity > 1)
                    {
                        iconGroup.Children.Add(new TextBlock
                        {
                            Text = $"\u00D7{item.Quantity}",

                            FontSize = 10,

                            Foreground =
                                SummaryBrush(245, 186, 118),

                            VerticalAlignment =
                                VerticalAlignment.Center,

                            Margin =
                                new Thickness(2, 0, 0, 0)
                        });
                    }

                    productIcons.Children.Add(iconGroup);
                }

                content.Children.Add(productIcons);
            }

            card.Child = content;

            GuestOrderCardsPanel.Children.Add(card);
        }
    }

    // ==========================================
    // EXPANDED PRODUCT ROW
    // ==========================================

    private Border CreateSummaryProductRow(
        GuestDraft guest,
        DraftOrderItem item)
    {
        var container = new Border
        {
            Background = SummaryBrush(43, 27, 18),

            BorderBrush = SummaryBrush(118, 80, 49),

            BorderThickness = new Thickness(1),

            CornerRadius = new CornerRadius(6),

            Padding = new Thickness(7),

            Margin = new Thickness(0, 0, 0, 6)
        };

        var content = new StackPanel();

        // Product image and name

        var topRow = new Grid();

        topRow.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = GridLength.Auto
            });

        topRow.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = new GridLength(
                    1, GridUnitType.Star)
            });

        var image = CreateSummaryProductImage(
            item.Product, 30);

        image.Margin = new Thickness(0, 0, 7, 0);

        Grid.SetColumn(image, 0);
        topRow.Children.Add(image);

        var productName = new TextBlock
        {
            Text = item.Product.Name,

            FontSize = 11,

            FontWeight = FontWeights.SemiBold,

            Foreground = SummaryBrush(245, 233, 223),

            TextWrapping = TextWrapping.Wrap,

            VerticalAlignment =
                VerticalAlignment.Center
        };

        Grid.SetColumn(productName, 1);
        topRow.Children.Add(productName);

        content.Children.Add(topRow);

        // Quantity and price controls

        var bottomRow = new Grid
        {
            Margin = new Thickness(0, 7, 0, 0)
        };

        bottomRow.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = GridLength.Auto
            });

        bottomRow.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = new GridLength(
                    1, GridUnitType.Star)
            });

        bottomRow.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = GridLength.Auto
            });

        var quantityPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal
        };

        // Minus button

        var minusButton =
            CreateSummaryActionButton(
                "\u2212", "Decrease quantity");

        minusButton.IsEnabled =
            item.Quantity > 1;

        minusButton.Click += (_, _) =>
        {
            ChangeSummaryQuantity(
                guest, item, -1);
        };

        quantityPanel.Children.Add(minusButton);

        // Quantity text

        var quantityText = new TextBlock
        {
            Text = item.Quantity.ToString(),

            FontSize = 12,

            FontWeight = FontWeights.SemiBold,

            Foreground = SummaryBrush(245, 233, 223),

            MinWidth = 20,

            TextAlignment = TextAlignment.Center,

            VerticalAlignment =
                VerticalAlignment.Center
        };

        quantityPanel.Children.Add(quantityText);

        // Plus button

        var plusButton =
            CreateSummaryActionButton(
                "+", "Increase quantity");

        plusButton.Click += (_, _) =>
        {
            ChangeSummaryQuantity(
                guest, item, 1);
        };

        quantityPanel.Children.Add(plusButton);

        Grid.SetColumn(quantityPanel, 0);
        bottomRow.Children.Add(quantityPanel);

        // Line total

        var linePrice = new TextBlock
        {
            Text = FormatSummaryPrice(
                item.LineTotal),

            FontSize = 12,

            FontWeight = FontWeights.Medium,

            Foreground = SummaryBrush(245, 186, 118),

            HorizontalAlignment =
                HorizontalAlignment.Right,

            VerticalAlignment =
                VerticalAlignment.Center,

            Margin = new Thickness(4, 0, 7, 0)
        };

        Grid.SetColumn(linePrice, 1);
        bottomRow.Children.Add(linePrice);

        // Red delete icon

        var trashIcon = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(
                "M3,6 L17,6 M7,6 L7,3 L13,3 L13,6 " +
                "M5,6 L6,18 L14,18 L15,6 " +
                "M8,9 L8,15 M12,9 L12,15"),

            Stroke = SummaryBrush(226, 82, 79),

            StrokeThickness = 1.6,

            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,

            Width = 13,
            Height = 16,

            Stretch = Stretch.Uniform
        };

        var deleteButton =
            CreateSummaryActionButton(
                trashIcon, "Remove product");

        deleteButton.Background =
            Brushes.Transparent;

        deleteButton.BorderThickness =
            new Thickness(0);

        deleteButton.Click += (_, _) =>
        {
            RemoveSummaryProduct(guest, item);
        };

        Grid.SetColumn(deleteButton, 2);
        bottomRow.Children.Add(deleteButton);

        content.Children.Add(bottomRow);

        container.Child = content;

        return container;
    }

    // ==========================================
    // QUANTITY AND DELETE OPERATIONS
    // ==========================================

    private void ChangeSummaryQuantity(
        GuestDraft guest,
        DraftOrderItem item,
        int change)
    {
        if (!CanAddProducts() ||
            !ReferenceEquals(_activeGuest, guest))
        {
            return;
        }

        if (!guest.Products.TryGetValue(
                item.Product.MenuItemId,
                out var currentItem) ||
            !ReferenceEquals(currentItem, item))
        {
            return;
        }

        long newQuantity =
            (long)currentItem.Quantity + change;

        if (newQuantity < 1 ||
            newQuantity > int.MaxValue)
        {
            return;
        }

        currentItem.Quantity = (int)newQuantity;

        RefreshConfirmedGuestCards();
    }

    private void RemoveSummaryProduct(
        GuestDraft guest,
        DraftOrderItem item)
    {
        if (!CanAddProducts() ||
            !ReferenceEquals(_activeGuest, guest))
        {
            return;
        }

        guest.Products.Remove(
            item.Product.MenuItemId);

        RefreshConfirmedGuestCards();
    }

    // ==========================================
    // SHARED SUMMARY UI HELPERS
    // ==========================================

    private FrameworkElement CreateSummaryProductImage(
        MenuProduct product,
        double size)
    {
        var source =
            MenuImageService.GetImage(
                product.ImagePath);

        if (source == null)
        {
            return new TextBlock
            {
                Text = "\u2014",

                Width = size,
                Height = size,

                Foreground =
                    SummaryBrush(206, 180, 159),

                TextAlignment =
                    TextAlignment.Center,

                ToolTip = product.Name
            };
        }

        var image = new Image
        {
            Source = source,

            Width = size,
            Height = size,

            Stretch = Stretch.Uniform,

            ToolTip = product.Name
        };

        RenderOptions.SetBitmapScalingMode(
            image,
            BitmapScalingMode.HighQuality);

        return image;
    }

    private Button CreateSummaryActionButton(
        object content,
        string tooltip)
    {
        return new Button
        {
            Style = (Style)FindResource(
                "OrderButtonStyle"),

            Content = content,

            Width = 23,
            Height = 25,

            Padding = new Thickness(0),

            FontSize = 15,

            Background =
                (Brush)FindResource("NewOrderButtonBackground"),

            BorderBrush =
                SummaryBrush(146, 96, 60),

            ToolTip = tooltip
        };
    }

    private static SolidColorBrush SummaryBrush(
        byte red,
        byte green,
        byte blue)
    {
        return new SolidColorBrush(
            Color.FromRgb(red, green, blue));
    }

    private static string FormatSummaryPrice(
        decimal price)
    {
        return "$" + price.ToString(
            "F2",
            CultureInfo.InvariantCulture);
    }
}
