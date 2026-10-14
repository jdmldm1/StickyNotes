using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace StickyNotes__
{
    public partial class MainWindow : Window
    {
        private System.Windows.Threading.DispatcherTimer? _jeffsNotesSyncTimer;
        private bool _jeffsNotesSyncInProgress;
        public void ApplyJeffsNotesSyncSettings()
        {
            var config = SettingsService.Current;

            _jeffsNotesSyncTimer?.Stop();
            _jeffsNotesSyncTimer = null;

            if (!config.JeffsNotesSyncEnabled || string.IsNullOrWhiteSpace(config.JeffsNotesUrl))
                return;

            int minutes = config.JeffsNotesSyncIntervalMinutes > 0 ? config.JeffsNotesSyncIntervalMinutes : 15;
            _jeffsNotesSyncTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(minutes)
            };
            _jeffsNotesSyncTimer.Tick += async (s, e) => await RunBackgroundJeffsNotesSyncAsync();
            _jeffsNotesSyncTimer.Start();

            _ = RunBackgroundJeffsNotesSyncAsync();
        }
        private async Task RunBackgroundJeffsNotesSyncAsync()
        {
            var config = SettingsService.Current;
            if (!config.JeffsNotesSyncEnabled || string.IsNullOrWhiteSpace(config.JeffsNotesUrl)) return;

            try
            {
                await RunJeffsNotesSyncAsync(config.JeffsNotesUrl);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Background JeffsNotes sync failed: " + ex.Message);
            }
        }
        public async Task<JeffsNotesSyncResult> RunJeffsNotesSyncAsync(string url)
        {
            if (_jeffsNotesSyncInProgress)
                return new JeffsNotesSyncResult { Success = false, Error = "A sync is already in progress." };

            _jeffsNotesSyncInProgress = true;
            try
            {
                var config = SettingsService.Current;
                var result = await JeffsNotesSyncService.SyncAsync(url, config.JeffsNotesLastSyncedAt);

                if (result.NewWatermark != null)
                {
                    config.JeffsNotesLastSyncedAt = result.NewWatermark;
                    SettingsService.Save(config);
                }

                foreach (int noteId in result.AffectedLocalNoteIds)
                {
                    if (_openNoteWindows.TryGetValue(noteId, out var noteWnd))
                        noteWnd.ReloadNoteFromDb();
                }

                if (result.Pulled > 0 || result.DeletedLocally > 0)
                {
                    RefreshNotesList();
                    RefreshTagsFilter();
                }

                return result;
            }
            finally
            {
                _jeffsNotesSyncInProgress = false;
            }
        }

        private async void SyncIconButton_Click(object sender, RoutedEventArgs e)
        {
            var config = SettingsService.Current;
            if (string.IsNullOrWhiteSpace(config.JeffsNotesUrl))
            {
                var confirm = MessageBox.Show(
                    "JeffsNotes server URL is not configured. Would you like to open Settings to set it up now?",
                    "Sync with JeffsNotes", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (confirm == MessageBoxResult.Yes)
                {
                    var settingsWnd = new SettingsWindow { Owner = this };
                    settingsWnd.ShowDialog();
                    LoadSavedOpacity();
                }
                return;
            }

            try
            {
                if (sender is Button btn)
                {
                    btn.IsEnabled = false;
                    btn.Content = "⏳";
                }

                var result = await RunJeffsNotesSyncAsync(config.JeffsNotesUrl);

                if (result.Success)
                {
                    MessageBox.Show(result.Summary(), "Sync Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(result.Summary(), "Sync Failed", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Sync failed: " + ex.Message, "Sync Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                if (sender is Button btn)
                {
                    btn.IsEnabled = true;
                    btn.Content = "🔄";
                }
            }
        }

        private void SyncIconButton_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            var menu = new ContextMenu();
            var jItem = new MenuItem { Header = "🔄  Sync with JeffsNotes Server" };
            jItem.Click += (s, args) => SyncIconButton_Click(sender, new RoutedEventArgs());
            var oneDriveItem = new MenuItem { Header = "☁️  Sync Markdown Vault to OneDrive..." };
            oneDriveItem.Click += (s, args) => SyncVaultToOneDrive();

            menu.Items.Add(jItem);
            menu.Items.Add(oneDriveItem);
            menu.PlacementTarget = sender as UIElement;
            menu.IsOpen = true;
            e.Handled = true;
        }

        public async void SyncVaultToOneDrive()
        {
            try
            {
                var locations = OneDriveSyncHelper.DetectOneDriveLocations();
                if (locations == null || locations.Count == 0)
                {
                    MessageBox.Show(
                        "No OneDrive folders were detected on this machine.\n\n" +
                        "If you are using a DoD CAC or Personal Microsoft account with OneDrive, please ensure the OneDrive sync client is running and syncing files locally.",
                        "OneDrive Not Detected", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                if (locations.Count > 1)
                {
                    var menu = new ContextMenu();
                    var header = new MenuItem { Header = "Select Target OneDrive Root:", IsEnabled = false, FontWeight = FontWeights.Bold };
                    menu.Items.Add(header);
                    menu.Items.Add(new Separator());

                    foreach (var loc in locations)
                    {
                        var item = new MenuItem { Header = loc.DisplayLabel };
                        string p = loc.Path;
                        item.Click += async (s, args) => await PerformOneDriveSyncAsync(p);
                        menu.Items.Add(item);
                    }

                    menu.PlacementTarget = this;
                    menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Center;
                    menu.IsOpen = true;
                    return;
                }

                await PerformOneDriveSyncAsync(locations[0].Path);
            }
            catch (Exception ex)
            {
                MessageBox.Show("OneDrive sync error: " + ex.Message, "OneDrive Sync Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task PerformOneDriveSyncAsync(string oneDriveRoot)
        {
            ShowStatusToast("Syncing Markdown Vault to OneDrive...");
            try
            {
                var (exportedNotes, copiedAttachments, targetDir) = await Task.Run(() =>
                {
                    return OneDriveSyncHelper.SyncToOneDriveVault(oneDriveRoot);
                });

                ShowStatusToast($"Exported {exportedNotes} notes to OneDrive!", 3500);

                var confirm = MessageBox.Show(
                    $"Successfully synced StickyNotes vault to OneDrive!\n\n" +
                    $"• Notes exported: {exportedNotes} Markdown (.md) files\n" +
                    $"• Attachments copied: {copiedAttachments}\n" +
                    $"• Target directory:\n{targetDir}\n\n" +
                    $"Would you like to open the OneDrive vault folder in File Explorer?",
                    "OneDrive Vault Sync Complete", MessageBoxButton.YesNo, MessageBoxImage.Information);

                if (confirm == MessageBoxResult.Yes && Directory.Exists(targetDir))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = targetDir,
                        UseShellExecute = true
                    });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to sync vault to OneDrive: " + ex.Message, "Sync Failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
