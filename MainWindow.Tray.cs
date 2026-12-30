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
        private System.Windows.Forms.NotifyIcon? _notifyIcon;
        private void InitializeNotifyIcon()
        {
            _notifyIcon = new System.Windows.Forms.NotifyIcon();
            try
            {
                var iconUri = new Uri("pack://application:,,,/app_icon.ico");
                var streamInfo = Application.GetResourceStream(iconUri);
                if (streamInfo?.Stream != null)
                    _notifyIcon.Icon = new System.Drawing.Icon(streamInfo.Stream);
                else
                    _notifyIcon.Icon = System.Drawing.SystemIcons.Application;
            }
            catch
            {
                _notifyIcon.Icon = System.Drawing.SystemIcons.Application;
            }
            _notifyIcon.Text = "StickyNotes++";
            _notifyIcon.Visible = true;
            _notifyIcon.DoubleClick += (s, e) => RestoreFromTray();

            var contextMenu = new System.Windows.Forms.ContextMenuStrip();

            var openItem = new System.Windows.Forms.ToolStripMenuItem("Open StickyNotes++");
            openItem.Click += (s, e) => RestoreFromTray();
            contextMenu.Items.Add(openItem);

            var collapseItem = new System.Windows.Forms.ToolStripMenuItem("Collapse to Edge Handle");
            collapseItem.Click += (s, e) =>
            {
                if (this.Visibility == Visibility.Visible)
                    CollapseSidebar(animate: true);
                else
                    ShowEdgeHandle();
            };
            contextMenu.Items.Add(collapseItem);

            var exitItem = new System.Windows.Forms.ToolStripMenuItem("Exit");
            exitItem.Click += (s, e) => ExitApplication();
            contextMenu.Items.Add(exitItem);

            _notifyIcon.ContextMenuStrip = contextMenu;
        }
        private void RestoreFromTray()
        {
            ExpandSidebar(animate: true);
        }
        public void ExitApplication()
        {
            _notifyIcon?.Dispose();
            _notifyIcon = null;

            try { _edgeHandleWnd?.Close(); } catch { }

            var openWindows = new List<NoteWindow>(_openNoteWindows.Values);
            foreach (var noteWnd in openWindows)
            {
                try { noteWnd.Close(); } catch { }
            }

            try { _noteManagerWnd?.Close(); } catch { }
            try { _graphWnd?.Close(); } catch { }

            Application.Current.Shutdown();
        }
        protected override void OnStateChanged(EventArgs e)
        {
            if (this.WindowState == WindowState.Minimized)
            {
                MinimizeToTray();
                this.WindowState = WindowState.Normal;
            }
            base.OnStateChanged(e);
        }
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            _notifyIcon?.Dispose();
            base.OnClosing(e);
        }
        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            MinimizeToTray();
        }
        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            ExitApplication();
        }
        public void ApplySidebarOpacity(double opacity)
        {
            opacity = Math.Max(0.2, Math.Min(1.0, opacity));
            // With the system backdrop on, keep the gradient but thin it out so the material shows through.
            byte alpha = (byte)(opacity * (_useBackdrop ? 0.65 : 1.0) * 255);
            // Dark navy gradient; the opacity slider only changes its alpha.
            var brush = new System.Windows.Media.LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(alpha, 0x06, 0x10, 0x30),
                System.Windows.Media.Color.FromArgb(alpha, 0x03, 0x07, 0x15),
                new System.Windows.Point(0, 0), new System.Windows.Point(0, 1));
            brush.Freeze();
            MainWindowBorder.Background = brush;
        }
        private void LoadSavedOpacity()
        {
            try
            {
                var config = SettingsService.Current;
                if (config.SidebarOpacity > 0)
                    ApplySidebarOpacity(config.SidebarOpacity);
            }
            catch { }
        }
        private DispatcherTimer? _statusToastTimer;
        private Action? _statusToastAction;

        public void ShowStatusToast(string message, int durationMs = 2800, string? actionText = null, Action? action = null)
        {
            StatusToastText.Text = message;
            _statusToastAction = action;
            StatusToastActionButton.Content = actionText ?? "";
            StatusToastActionButton.Visibility = (actionText != null && action != null) ? Visibility.Visible : Visibility.Collapsed;

            if (StatusToast.Visibility != Visibility.Visible)
            {
                StatusToast.Opacity = 0;
                StatusToast.Visibility = Visibility.Visible;
                StatusToast.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
            }

            _statusToastTimer?.Stop();
            _statusToastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(durationMs) };
            _statusToastTimer.Tick += (s, e) =>
            {
                _statusToastTimer?.Stop();
                HideStatusToast();
            };
            _statusToastTimer.Start();
        }

        private void HideStatusToast()
        {
            var fade = new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(140));
            fade.Completed += (s, e) =>
            {
                StatusToast.Visibility = Visibility.Collapsed;
                StatusToast.BeginAnimation(OpacityProperty, null);
                StatusToast.Opacity = 1;
            };
            StatusToast.BeginAnimation(OpacityProperty, fade);
        }

        private void StatusToastActionButton_Click(object sender, RoutedEventArgs e)
        {
            var action = _statusToastAction;
            _statusToastAction = null;
            _statusToastTimer?.Stop();
            HideStatusToast();
            action?.Invoke();
        }

        /// <summary>
        /// Deletes a note but keeps everything needed to bring it back: an "Undo" toast restores the row, its tags and
        /// its attachment records. The screenshot file is only removed once the undo window has passed.
        /// </summary>
        public void DeleteNoteWithUndo(int noteId)
        {
            var note = DatabaseHelper.GetNote(noteId);
            if (note == null) return;

            var tags = DatabaseHelper.GetNoteTags(noteId);
            var attachments = DatabaseHelper.GetNoteAttachments(noteId);
            string title = string.IsNullOrWhiteSpace(note.Title) ? "Note" : note.Title;

            if (_openNoteWindows.TryGetValue(noteId, out NoteWindow? noteWindow))
            {
                noteWindow.Close();
            }

            DatabaseHelper.DeleteNote(noteId);
            RefreshNotesList();
            RefreshTagsFilter();

            bool undone = false;
            string? imagePath = note.ImagePath;

            // Remove the orphaned screenshot only after the undo window closes.
            var cleanup = new DispatcherTimer { Interval = TimeSpan.FromSeconds(9) };
            cleanup.Tick += (s, e) =>
            {
                cleanup.Stop();
                if (!undone && !string.IsNullOrEmpty(imagePath) && File.Exists(imagePath))
                {
                    try { File.Delete(imagePath); } catch (Exception ex) { AppLog.Error(ex, "delete screenshot"); }
                }
            };
            cleanup.Start();

            ShowStatusToast($"Deleted \"{title}\"", 8000, "Undo", () =>
            {
                undone = true;
                if (DatabaseHelper.RestoreNote(note, tags, attachments))
                {
                    RefreshNotesList();
                    RefreshTagsFilter();
                    ShowStatusToast("Note restored");
                }
                else
                {
                    ShowStatusToast("Could not restore the note");
                }
            });
        }

        private void NewNoteButton_Click(object sender, RoutedEventArgs e) => CreateNewNote();

        private void ScreenshotButton_Click(object sender, RoutedEventArgs e) => TakeRegionScreenshot();

        private void SaveTabsButton_Click(object sender, RoutedEventArgs e) => SaveBrowserTabs();

        private void AddFileButton_Click(object sender, RoutedEventArgs e) => SaveFilesToNewNote();

        private void MeetingNoteButton_Click(object sender, RoutedEventArgs e)
        {
            if (OutlookInteropHelper.IsOutlookInstalled())
            {
                var menu = new ContextMenu();
                var calItem = new MenuItem { Header = "📅  Select from Today's Outlook Meetings (Local / CAC)..." };
                calItem.Click += (s, args) =>
                {
                    var picker = new OutlookCalendarPickerWindow(this) { Owner = this };
                    picker.ShowDialog();
                };
                var blankItem = new MenuItem { Header = "📝  Blank Meeting Note..." };
                blankItem.Click += (s, args) => CreateQuickMeetingNote();
                menu.Items.Add(calItem);
                menu.Items.Add(blankItem);
                menu.PlacementTarget = sender as UIElement;
                menu.IsOpen = true;
            }
            else
            {
                CreateQuickMeetingNote();
            }
        }
        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            var openWindows = _openNoteWindows.Values.ToList();
            foreach (var wnd in openWindows)
            {
                wnd.Close();
            }

            try
            {
                _edgeHandleWnd?.Close();
                _spotlightWnd?.Close();
                _quickCaptureWnd?.Close();
            }
            catch { }

            UnregisterAppBar();

            ComponentDispatcher.ThreadFilterMessage -= ComponentDispatcher_ThreadFilterMessage;
            UnregisterAllHotKeys();

            _clipboardTimer?.Stop();
        }
    }
}
