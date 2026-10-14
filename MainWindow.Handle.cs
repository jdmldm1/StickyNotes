using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace StickyNotes__
{
    public partial class MainWindow : Window
    {
        private EdgeHandleWindow? _edgeHandleWnd;
        private bool _isAnimating;
        private bool _isPeeking;
        private System.Windows.Threading.DispatcherTimer? _peekLeaveTimer;

        public void InitializePeekListeners()
        {
            this.MouseEnter += (s, e) =>
            {
                _peekLeaveTimer?.Stop();
            };

            this.MouseLeave += (s, e) =>
            {
                if (_isPeeking)
                {
                    if (_peekLeaveTimer == null)
                    {
                        _peekLeaveTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                        _peekLeaveTimer.Tick += (ts, te) =>
                        {
                            _peekLeaveTimer?.Stop();
                            if (_isPeeking)
                            {
                                _isPeeking = false;
                                CollapseSidebar();
                            }
                        };
                    }
                    _peekLeaveTimer.Stop();
                    _peekLeaveTimer.Start();
                }
            };

            this.PreviewMouseDown += (s, e) =>
            {
                if (_isPeeking)
                {
                    _isPeeking = false;
                    _peekLeaveTimer?.Stop();
                    if (SettingsService.Current.ReserveScreenSpace)
                    {
                        RegisterAppBar();
                        SetAppBarPosition((int)SidebarWidth);
                        this.Topmost = false;
                    }
                }
            };
        }

        public double SidebarWidth
        {
            get => this.Width > 200 ? this.Width : (SettingsService.Current.SidebarWidth > 200 ? SettingsService.Current.SidebarWidth : 350);
            set => this.Width = value;
        }

        private bool _isResizingWidth;
        private Point _resizeStartScreenPoint;
        private double _resizeStartWidth;

        private void LeftResizeGrip_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && sender is UIElement elem)
            {
                _isResizingWidth = true;
                _resizeStartScreenPoint = PointToScreen(e.GetPosition(this));
                _resizeStartWidth = this.Width;
                elem.CaptureMouse();
                e.Handled = true;
            }
        }

        private void LeftResizeGrip_MouseMove(object sender, MouseEventArgs e)
        {
            if (_isResizingWidth)
            {
                Point current = PointToScreen(e.GetPosition(this));
                double delta = _resizeStartScreenPoint.X - current.X;
                double newWidth = Math.Clamp(_resizeStartWidth + delta, 280, 700);
                ApplySidebarWidth(newWidth);
                e.Handled = true;
            }
        }

        private void LeftResizeGrip_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isResizingWidth)
            {
                _isResizingWidth = false;
                if (sender is UIElement elem) elem.ReleaseMouseCapture();

                var config = SettingsService.Current;
                config.SidebarWidth = this.Width;
                SettingsService.Save(config);
                e.Handled = true;
            }
        }

        public void ApplySidebarWidth(double newWidth)
        {
            newWidth = Math.Clamp(newWidth, 280, 700);
            this.Width = newWidth;
            double screenWidth = SystemParameters.PrimaryScreenWidth;
            this.Left = screenWidth - newWidth;

            if (SettingsService.Current.ReserveScreenSpace && _isAppBarRegistered && !_isAnimating)
            {
                SetAppBarPosition((int)newWidth);
            }
        }

        public void PeekSidebar()
        {
            if (_isAnimating || this.Visibility == Visibility.Visible)
            {
                if (this.Visibility == Visibility.Visible)
                    _peekLeaveTimer?.Stop();
                return;
            }

            _isPeeking = true;
            _edgeHandleWnd?.Hide();

            double screenWidth = SystemParameters.PrimaryScreenWidth;
            double screenHeight = SystemParameters.PrimaryScreenHeight;
            double targetLeft = screenWidth - SidebarWidth;

            this.WindowState = WindowState.Normal;
            this.Top = 0;
            this.Height = screenHeight;
            this.Width = SidebarWidth;
            this.Left = screenWidth;
            this.Topmost = true;
            this.Show();

            _isAnimating = true;
            var anim = new DoubleAnimation
            {
                From = screenWidth,
                To = targetLeft,
                Duration = TimeSpan.FromMilliseconds(200),
                EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut }
            };

            anim.Completed += (s, e) =>
            {
                this.BeginAnimation(Window.LeftProperty, null);
                this.Left = targetLeft;
                _isAnimating = false;
                // Refresh after the slide so list rebuilds never hitch the animation.
                if (_isNotesListDirty) RefreshNotesList();
            };

            this.BeginAnimation(Window.LeftProperty, anim);
        }

        public void ExpandSidebar(bool animate = true)
        {
            if (_isAnimating) return;

            _isPeeking = false;
            _peekLeaveTimer?.Stop();
            _edgeHandleWnd?.Hide();

            double screenWidth = SystemParameters.PrimaryScreenWidth;
            double screenHeight = SystemParameters.PrimaryScreenHeight;
            double targetLeft = screenWidth - SidebarWidth;

            this.WindowState = WindowState.Normal;
            this.Top = 0;
            this.Height = screenHeight;
            this.Width = SidebarWidth;

            if (!animate)
            {
                this.Left = targetLeft;
                this.Show();
                if (_isNotesListDirty) RefreshNotesList();
                if (SettingsService.Current.ReserveScreenSpace)
                {
                    RegisterAppBar();
                    SetAppBarPosition((int)SidebarWidth);
                    this.Topmost = false;
                }
                else
                {
                    this.Topmost = true;
                }
                this.Activate();
                return;
            }

            _isAnimating = true;
            this.Left = screenWidth;
            this.Topmost = true;
            this.Show();

            var anim = new DoubleAnimation
            {
                From = screenWidth,
                To = targetLeft,
                Duration = TimeSpan.FromMilliseconds(220),
                EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut }
            };

            anim.Completed += (s, e) =>
            {
                this.BeginAnimation(Window.LeftProperty, null);
                this.Left = targetLeft;
                _isAnimating = false;
                // Refresh after the slide so list rebuilds never hitch the animation.
                if (_isNotesListDirty) RefreshNotesList();

                if (SettingsService.Current.ReserveScreenSpace)
                {
                    RegisterAppBar();
                    SetAppBarPosition((int)SidebarWidth);
                    this.Topmost = false;
                }
                else
                {
                    this.Topmost = true;
                }
                this.Activate();
            };

            this.BeginAnimation(Window.LeftProperty, anim);
        }

        public void CollapseSidebar(bool animate = true)
        {
            if (_isAnimating) return;

            _isPeeking = false;
            _peekLeaveTimer?.Stop();

            if (_isAppBarRegistered)
            {
                UnregisterAppBar();
            }

            double screenWidth = SystemParameters.PrimaryScreenWidth;

            if (!animate)
            {
                this.Hide();
                ShowEdgeHandle();
                return;
            }

            _isAnimating = true;
            this.Topmost = true;

            var anim = new DoubleAnimation
            {
                From = this.Left,
                To = screenWidth,
                Duration = TimeSpan.FromMilliseconds(180),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };

            anim.Completed += (s, e) =>
            {
                this.BeginAnimation(Window.LeftProperty, null);
                this.Hide();
                _isAnimating = false;
                ShowEdgeHandle();
            };

            this.BeginAnimation(Window.LeftProperty, anim);
        }

        public void ShowEdgeHandle()
        {
            if (_edgeHandleWnd == null)
            {
                _edgeHandleWnd = new EdgeHandleWindow(this);
            }
            _edgeHandleWnd.PositionOnScreen();
            _edgeHandleWnd.Show();
        }

        public void HideEdgeHandle()
        {
            _edgeHandleWnd?.Hide();
        }

        public void MinimizeToTray()
        {
            if (_isAppBarRegistered)
            {
                UnregisterAppBar();
            }
            this.Hide();
            _edgeHandleWnd?.Hide();
        }

        public void SnapToRightEdge()
        {
            double screenWidth = SystemParameters.PrimaryScreenWidth;
            double screenHeight = SystemParameters.PrimaryScreenHeight;
            this.Left = screenWidth - SidebarWidth;
            this.Top = 0;
            this.Width = SidebarWidth;
            this.Height = screenHeight;
            this.Topmost = true;
        }

        public void OpenSettingsWindow()
        {
            var settingsWnd = new SettingsWindow { Owner = this };
            settingsWnd.ShowDialog();
            LoadSavedOpacity();

            if (this.Visibility == Visibility.Visible)
            {
                if (SettingsService.Current.ReserveScreenSpace && !_isAppBarRegistered)
                {
                    RegisterAppBar();
                    SetAppBarPosition((int)SidebarWidth);
                    this.Topmost = false;
                }
                else if (!SettingsService.Current.ReserveScreenSpace && _isAppBarRegistered)
                {
                    UnregisterAppBar();
                    SnapToRightEdge();
                }
            }
        }

        private void CollapseButton_Click(object sender, RoutedEventArgs e)
        {
            CollapseSidebar(animate: true);
        }

        private void NotesListBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.None && TryHandleListNavigationKey(e.Key))
                e.Handled = true;
        }

        private bool TryHandleListNavigationKey(Key key)
        {
            if (Keyboard.Modifiers != ModifierKeys.None) return false;
            switch (key)
            {
                case Key.Down: MoveListSelection(1); return true;
                case Key.Up: MoveListSelection(-1); return true;
                case Key.PageDown: MoveListSelection(8); return true;
                case Key.PageUp: MoveListSelection(-8); return true;
                case Key.Home: SelectListIndex(0); return true;
                case Key.End: SelectListIndex(NotesListBox.Items.Count - 1); return true;
                default: return false;
            }
        }

        private void MoveListSelection(int delta)
        {
            if (NotesListBox == null || NotesListBox.Items.Count == 0) return;
            int current = NotesListBox.SelectedIndex;
            // Nothing selected yet: Down starts at the top, Up at the bottom.
            int target = current < 0 ? (delta > 0 ? 0 : NotesListBox.Items.Count - 1) : current + delta;
            SelectListIndex(target);
        }

        private void SelectListIndex(int index)
        {
            if (NotesListBox == null || NotesListBox.Items.Count == 0) return;
            index = Math.Clamp(index, 0, NotesListBox.Items.Count - 1);
            NotesListBox.SelectedIndex = index;
            NotesListBox.ScrollIntoView(NotesListBox.SelectedItem);
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (SearchTextBox != null && !string.IsNullOrEmpty(SearchTextBox.Text))
                {
                    SearchTextBox.Text = "";
                }
                else
                {
                    CollapseSidebar(animate: true);
                }
                e.Handled = true;
                return;
            }

            // Ctrl+K opens Spotlight (search + "/" commands); F1 shows the shortcut list
            if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                ToggleSpotlight();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.F1 || (e.Key == Key.OemQuestion && Keyboard.Modifiers == ModifierKeys.Shift && Keyboard.FocusedElement is not TextBox))
            {
                ShowShortcuts();
                e.Handled = true;
                return;
            }

            // Global search focus shortcut: Ctrl+F
            if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (SearchTextBox != null)
                {
                    SearchTextBox.Focus();
                    SearchTextBox.SelectAll();
                    e.Handled = true;
                    return;
                }
            }

            // Alt+C toggles Category Drawer
            if ((e.SystemKey == Key.C && (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt) ||
                (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt))
            {
                if (CategoryDrawerBorder != null)
                {
                    bool isVisible = CategoryDrawerBorder.Visibility == Visibility.Visible;
                    CategoryDrawerBorder.Visibility = isVisible ? Visibility.Collapsed : Visibility.Visible;
                    if (!isVisible) RefreshNavigationDrawer();
                    e.Handled = true;
                    return;
                }
            }

            // Down arrow in the search box hands focus to the results list
            if (e.Key == Key.Down && Keyboard.FocusedElement == SearchTextBox && Keyboard.Modifiers == ModifierKeys.None)
            {
                MoveListSelection(1);
                NotesListBox.Focus();
                e.Handled = true;
                return;
            }

            // If focus is inside a TextBox (like SearchTextBox), let standard text editing occur
            if (Keyboard.FocusedElement is TextBox)
            {
                return;
            }

            if (TryHandleListNavigationKey(e.Key))
            {
                e.Handled = true;
                return;
            }

            // Spacebar = Quick Look preview
            if (e.Key == Key.Space)
            {
                OpenQuickLookForSelectedNote();
                e.Handled = true;
                return;
            }

            // Enter = Open selected note
            if (e.Key == Key.Enter)
            {
                if (NotesListBox?.SelectedItem is NoteGroupHeaderViewModel header)
                {
                    ToggleGroup(header);
                    e.Handled = true;
                    return;
                }

                if (NotesListBox?.SelectedItem is NoteCardViewModel vm)
                {
                    OpenNoteWindow(vm.Id);
                    e.Handled = true;
                    return;
                }
            }

            // F = Toggle favorite on selected note
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.None)
            {
                if (NotesListBox?.SelectedItem is NoteCardViewModel vm)
                {
                    DatabaseHelper.SetFavorite(vm.Id, !vm.IsFavorite);
                    RefreshNotesList();
                    e.Handled = true;
                    return;
                }
            }

            // Delete = Delete selected note
            if (e.Key == Key.Delete)
            {
                if (NotesListBox?.SelectedItem is NoteCardViewModel vm)
                {
                    DeleteNoteWithUndo(vm.Id);
                    e.Handled = true;
                    return;
                }
            }
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            if (SettingsService.Current.AutoCollapse && this.Visibility == Visibility.Visible && !_isAnimating)
            {
                if (_openNoteWindows.Values.Any(w => w.IsActive) ||
                    (_noteManagerWnd != null && _noteManagerWnd.IsActive) ||
                    (_graphWnd != null && _graphWnd.IsActive) ||
                    (_edgeHandleWnd != null && _edgeHandleWnd.IsActive))
                {
                    return;
                }
                CollapseSidebar(animate: true);
            }
        }
    }
}
