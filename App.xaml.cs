using System.Configuration;
using System.Data;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace StickyNotes__;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private bool _hasHandle = false;
    private bool _shownErrorNotice;

    static App()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

        // Segoe UI Variable is the Windows 11 UI font; fall back to Segoe UI where it is missing.
        try
        {
            var font = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI");
            var meta = new FrameworkPropertyMetadata(font, FrameworkPropertyMetadataOptions.Inherits);
            System.Windows.Documents.TextElement.FontFamilyProperty.OverrideMetadata(typeof(System.Windows.Documents.TextElement), meta);
            System.Windows.Controls.TextBlock.FontFamilyProperty.OverrideMetadata(typeof(System.Windows.Controls.TextBlock), meta);
            System.Windows.Controls.Control.FontFamilyProperty.OverrideMetadata(typeof(System.Windows.Controls.Control), meta);
        }
        catch
        {
            // Metadata can only be overridden before first use; the default font is fine if it fails.
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (s, ev) =>
        {
            if (ev.ExceptionObject is Exception ex) AppLog.Error(ex, "Unhandled exception");
        };
        TaskScheduler.UnobservedTaskException += (s, ev) =>
        {
            AppLog.Error(ev.Exception, "Unobserved task exception");
            ev.SetObserved();
        };
        DispatcherUnhandledException += (s, ev) =>
        {
            AppLog.Error(ev.Exception, "UI thread exception");
            // Keep the app alive; tell the user once per run instead of silently closing.
            ev.Handled = true;
            if (!_shownErrorNotice)
            {
                _shownErrorNotice = true;
                MessageBox.Show("Something went wrong, but StickyNotes++ is still running.\n\nDetails were saved to:\n" + AppLog.LogFilePath,
                    "StickyNotes++", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };

        try
        {
            _singleInstanceMutex = new Mutex(true, "StickyNotesPlusPlus_SingleInstance_Mutex", out bool createdNew);
            _hasHandle = createdNew;
            if (!createdNew)
            {
                MessageBox.Show("StickyNotes++ is already running. Check your system tray or taskbar.",
                    "Already Running", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }
        }
        catch
        {
            _hasHandle = false;
        }

        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_hasHandle && _singleInstanceMutex != null)
        {
            try { _singleInstanceMutex.ReleaseMutex(); } catch { }
            try { _singleInstanceMutex.Dispose(); } catch { }
        }
        base.OnExit(e);
    }
}
