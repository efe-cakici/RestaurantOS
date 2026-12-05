using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using RestaurantOS.Data;

namespace RestaurantOS;

public partial class App : Application
{
    private const string RestartFlag = "--restaurantos-restart";
    private Mutex? _databaseInstanceLock;
    private bool _ownsDatabaseInstanceLock;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            // One upgraded application process per database, including across sessions.
            // The replacement process waits until the previous application's OnExit.
            string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                Path.GetFullPath(DatabaseInitializer.DatabasePath).ToUpperInvariant())));
            _databaseInstanceLock = new Mutex(false, @"Global\RestaurantOS_" + key);
            bool restarting = e.Args.Contains(RestartFlag, StringComparer.Ordinal);
            try
            {
                _ownsDatabaseInstanceLock = _databaseInstanceLock.WaitOne(
                    restarting ? TimeSpan.FromSeconds(45) : TimeSpan.Zero);
            }
            catch (AbandonedMutexException) { _ownsDatabaseInstanceLock = true; }
            if (!_ownsDatabaseInstanceLock)
            {
                MessageBox.Show("RestaurantOS is already running. Close the other instance first.",
                    "RestaurantOS", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }
            var window = new MainWindow();
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show("RestaurantOS could not start.\n\n" + ex.Message,
                "RestaurantOS", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { base.OnExit(e); }
        finally
        {
            if (_ownsDatabaseInstanceLock) _databaseInstanceLock?.ReleaseMutex();
            _databaseInstanceLock?.Dispose();
        }
    }

    internal static void StartReplacementProcess()
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Application executable not found.");
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            WorkingDirectory = Environment.CurrentDirectory
        };
        // Works with apphost/published EXE as well as dotnet RestaurantOS.dll.
        if (string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            string dll = typeof(App).Assembly.Location;
            if (string.IsNullOrWhiteSpace(dll)) throw new InvalidOperationException("Application assembly not found.");
            start.ArgumentList.Add(dll);
        }
        start.ArgumentList.Add(RestartFlag);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start RestaurantOS.");
    }
}
