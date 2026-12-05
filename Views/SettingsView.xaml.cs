using System;
using System.Windows;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Win32;
using System.Windows.Controls;
using System.Windows.Media;
using RestaurantOS.Models;
using RestaurantOS.Services;

namespace RestaurantOS.Views;

public partial class SettingsView : UserControl
{
    private ApplicationSettings _saved = new();
    private bool _initialized;
    private bool _loading;
    private bool _needsRepair;
    private int _messageVersion;
    private readonly SettingsService _service = new();

    public event Action<ApplicationSettings>? SettingsSaved;
    public Func<DatabaseAction, string?, Task<string>>? DatabaseActionHandler;
    private bool _databaseActionBusy;

    public SettingsView()
    {
        InitializeComponent();
        _initialized = true;
        SetDraft(_saved);
    }

    public void InitializeSettings(ApplicationSettings settings, string? loadWarning = null)
    {
        _saved = settings;
        _needsRepair = loadWarning != null;
        SetDraft(settings);
        if (loadWarning != null) ShowStatus(loadWarning, true);
    }

    private void SetDraft(ApplicationSettings settings)
    {
        _loading = true;
        try
        {
            RestaurantNameInput.Text = settings.RestaurantName;
            FullscreenToggle.IsChecked = settings.StartInFullscreen;
        }
        finally { _loading = false; }
        UpdateButtons();
    }

    private ApplicationSettings Draft() => new()
    {
        RestaurantName = RestaurantNameInput.Text.Trim(),
        StartInFullscreen = FullscreenToggle.IsChecked == true
    };

    private void General_Changed(object sender, RoutedEventArgs e)
    {
        if (!_initialized || _loading) return;
        ShowStatus(string.Empty);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var draft = Draft();
        bool dirty = draft != _saved || RestaurantNameInput.Text != _saved.RestaurantName;
        bool valid;
        try { SettingsService.Normalize(draft); valid = true; }
        catch (ArgumentException) { valid = false; }
        FullscreenLabel.Text = draft.StartInFullscreen ? "On" : "Off";
        CancelButton.IsEnabled = dirty;
        SaveButton.IsEnabled = valid && (dirty || _needsRepair);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        SetDraft(_saved);
        ShowStatus(string.Empty);
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var settings = SettingsService.Normalize(Draft());
            _service.Save(settings);
            _saved = settings;
            _needsRepair = false;
            SetDraft(settings);
            SettingsSaved?.Invoke(settings);
            ShowStatus("Settings saved successfully.", success: true);
            int version = _messageVersion;
            await System.Threading.Tasks.Task.Delay(2000);
            if (version == _messageVersion) ShowStatus(string.Empty);
        }
        catch (Exception ex)
        {
            ShowStatus("Settings could not be saved. " + ex.Message, true);
        }
    }

    private void ShowStatus(string message, bool error = false, bool success = false)
    {
        _messageVersion++;
        StatusText.Text = message;
        StatusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
            error ? "#E49989" : success ? "#B6CB98" : "#BDA795"));
    }

    private async void Backup_Click(object sender, RoutedEventArgs e) =>
        await ExecuteDataActionAsync(DatabaseAction.Backup);

    private async void Restore_Click(object sender, RoutedEventArgs e) =>
        await ExecuteDataActionAsync(DatabaseAction.Restore);

    private async void Reset_Click(object sender, RoutedEventArgs e) =>
        await ExecuteDataActionAsync(DatabaseAction.Reset);

    private async Task ExecuteDataActionAsync(DatabaseAction action)
    {
        if (_databaseActionBusy) return;
        if (DatabaseActionHandler == null)
        {
            ShowStatus("Database management is not available.", true);
            return;
        }
        _databaseActionBusy = true;
        try
        {
            Window owner = Window.GetWindow(this) ?? throw new InvalidOperationException("Window is unavailable.");
            string? path = null;
            if (action == DatabaseAction.Backup)
            {
                if (!ConfirmDataAction("Backup Database?",
                    "Create a backup of the latest saved restaurant data, including orders, menu choices and simulation progress. Existing files will not be overwritten.",
                    "Create Backup", false)) return;
                var picker = new SaveFileDialog
                {
                    Title = "Save RestaurantOS Backup", Filter = "SQLite database (*.db)|*.db",
                    DefaultExt = ".db", AddExtension = true, OverwritePrompt = false,
                    FileName = $"RestaurantOS_Backup_{DateTime.Now:yyyyMMdd_HHmmss}.db"
                };
                if (picker.ShowDialog(owner) != true) return;
                path = picker.FileName;
            }
            else if (action == DatabaseAction.Restore)
            {
                var picker = new OpenFileDialog
                {
                    Title = "Select RestaurantOS Backup", Filter = "SQLite database (*.db)|*.db",
                    CheckFileExists = true, Multiselect = false
                };
                if (picker.ShowDialog(owner) != true) return;
                path = picker.FileName;
                if (!ConfirmDataAction("Restore Database?",
                    "Your current saved restaurant progress will be replaced by this backup:\n" + path +
                    "\n\nA safety backup will be created and RestaurantOS will restart. Unsaved drafts will be lost. General settings will be preserved.",
                    "Restore & Restart", true)) return;
            }
            else
            {
                if (!ConfirmDataAction("Reset Simulation?",
                    "All current and past orders, guests and simulation progress will be cleared. The restaurant will return to Day 1. Saved menu choices and general settings will be preserved. A safety backup will be created before restarting. Unsaved drafts will be lost.",
                    "Reset & Restart", true)) return;
            }
            IsEnabled = false;
            ShowStatus("Working... Please do not close RestaurantOS.");
            string result = await DatabaseActionHandler(action, path);
            if (action == DatabaseAction.Backup)
            {
                ShowStatus("Backup created successfully.", success: true);
                MessageBox.Show(owner, "Backup saved to:\n" + result, "RestaurantOS - Backup", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            ShowStatus("Operation failed. " + ex.Message, true);
            if (Window.GetWindow(this) is Window owner)
                MessageBox.Show(owner, ex.Message, "RestaurantOS - Database Management", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _databaseActionBusy = false;
            IsEnabled = true;
        }
    }

    private bool ConfirmDataAction(string title, string description, string confirmLabel, bool destructive)
    {
        Window? owner = Window.GetWindow(this);
        var dialog = new Window
        {
            Title = title, Width = 470, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false, Background = new SolidColorBrush(Color.FromRgb(30, 22, 19)),
            Foreground = new SolidColorBrush(Color.FromRgb(242, 228, 215)),
            FontFamily = new FontFamily("Segoe UI")
        };
        if (owner != null) { dialog.Owner = owner; dialog.Topmost = owner.Topmost; }
        var body = new StackPanel { Margin = new Thickness(22) };
        var heading = new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("SettingsAccent"), TextWrapping = TextWrapping.Wrap };
        body.Children.Add(heading);
        body.Children.Add(new TextBlock { Text = description, FontSize = 14, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 14, 0, 24), LineHeight = 21 });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", Style = (Style)FindResource("SettingsButton"), IsCancel = true,
            Margin = new Thickness(0, 0, 8, 0) };
        var confirm = new Button { Content = confirmLabel, Style = (Style)FindResource("SettingsButton"),
            Background = destructive ? new SolidColorBrush(Color.FromRgb(104, 48, 39)) : (Brush)FindResource("SettingsGold"),
            BorderBrush = destructive ? new SolidColorBrush(Color.FromRgb(174, 91, 77)) : (Brush)FindResource("SettingsAccent") };
        confirm.Click += (_, _) => { dialog.DialogResult = true; };
        buttons.Children.Add(cancel); buttons.Children.Add(confirm); body.Children.Add(buttons);
        dialog.Content = body;
        dialog.Loaded += (_, _) => cancel.Focus();
        return dialog.ShowDialog() == true;
    }
}
