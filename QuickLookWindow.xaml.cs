using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace StickyNotes__
{
    public partial class QuickLookWindow : Window
    {
        private static QuickLookWindow? _currentInstance;

        public static void ShowForViewModel(MainWindow mainWnd, NoteCardViewModel vm, Point? anchorPoint = null)
        {
            if (_currentInstance != null)
            {
                try { _currentInstance.Close(); } catch { }
                _currentInstance = null;
            }

            var wnd = new QuickLookWindow(mainWnd, vm, anchorPoint);
            _currentInstance = wnd;
            wnd.Closed += (s, e) => { if (_currentInstance == wnd) _currentInstance = null; };
            wnd.Show();
        }

        public static void ShowForNoteId(MainWindow mainWnd, int noteId, Point? anchorPoint = null)
        {
            var note = DatabaseHelper.GetNote(noteId);
            if (note == null) return;
            var vm = new NoteCardViewModel
            {
                Id = note.Id,
                Title = note.Title,
                Color = note.Color,
                Snippet = note.IsSecure ? "Protected — click to unlock" : note.PlainText,
                FullPlainText = note.PlainText,
                ImagePath = note.ImagePath,
                Category = note.Category,
                IsFavorite = note.IsFavorite,
                IsSecure = note.IsSecure,
                UpdatedAt = note.UpdatedAt,
                Classification = note.Classification
            };
            vm.InitComputedProperties();
            ShowForViewModel(mainWnd, vm, anchorPoint);
        }

        private readonly MainWindow _mainWnd;
        private readonly NoteCardViewModel _vm;

        public QuickLookWindow(MainWindow mainWnd, NoteCardViewModel vm, Point? anchorPoint = null)
        {
            InitializeComponent();
            _mainWnd = mainWnd;
            _vm = vm;

            PopulateData();
            PositionWindow(anchorPoint);
        }

        private void PopulateData()
        {
            TitleText.Text = string.IsNullOrWhiteSpace(_vm.Title) ? "Sticky Note" : _vm.Title;
            CategoryText.Text = string.IsNullOrEmpty(_vm.Category) ? "General" : _vm.Category;
            DateText.Text = _vm.DateText;
            ContentText.Text = string.IsNullOrWhiteSpace(_vm.FullPlainText) ? "Empty note" : _vm.FullPlainText;
            ColorDot.Fill = _vm.CardHeaderBrush;

            // Classification
            var note = DatabaseHelper.GetNote(_vm.Id);
            if (note != null && !string.IsNullOrEmpty(note.Classification))
            {
                ClassificationBanner.Visibility = Visibility.Visible;
                ClassificationText.Text = note.Classification.ToUpperInvariant();

                string bannerColor = note.Classification.Contains("CUI", StringComparison.OrdinalIgnoreCase)
                    ? "#5C2D91"
                    : (note.Classification.Contains("SECRET", StringComparison.OrdinalIgnoreCase) ? "#C8102E" : "#007A3D");

                ClassificationBanner.Background = (Brush)new BrushConverter().ConvertFromString(bannerColor)!;
            }
            else
            {
                ClassificationBanner.Visibility = Visibility.Collapsed;
            }

            // Image
            if (!string.IsNullOrEmpty(_vm.ResolvedImagePath) && File.Exists(_vm.ResolvedImagePath))
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(_vm.ResolvedImagePath);
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    NoteImagePreview.Source = bmp;
                    ImageContainer.Visibility = Visibility.Visible;
                }
                catch
                {
                    ImageContainer.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                ImageContainer.Visibility = Visibility.Collapsed;
            }
        }

        private void PositionWindow(Point? anchorPoint)
        {
            // Position to the left of the MainWindow sidebar
            double targetLeft = _mainWnd.Left - Width - 10;
            if (targetLeft < 10) targetLeft = 10;

            double targetTop = anchorPoint.HasValue ? anchorPoint.Value.Y - 40 : _mainWnd.Top + 80;
            if (targetTop < 20) targetTop = 20;

            double screenH = SystemParameters.PrimaryScreenHeight;
            if (targetTop + 450 > screenH) targetTop = screenH - 460;

            Left = targetLeft;
            Top = targetTop;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape || e.Key == Key.Space)
            {
                Close();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                OpenButton_Click(sender, e);
                e.Handled = true;
            }
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            Close();
        }

        private void OpenButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
            _mainWnd.OpenNoteWindow(_vm.Id);
        }

        private void EmailButton_Click(object sender, RoutedEventArgs e)
        {
            if (!OutlookInteropHelper.IsOutlookInstalled())
            {
                MessageBox.Show("Microsoft Outlook is not detected on this system.", "Outlook", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string title = string.IsNullOrWhiteSpace(_vm.Title) ? "Sticky Note" : _vm.Title;
            string html = System.Net.WebUtility.HtmlEncode(_vm.FullPlainText).Replace("\n", "<br/>");
            OutlookInteropHelper.CreateDraftEmail(title, html);
            _mainWnd.ShowStatusToast("Outlook email draft opened ✉️");
            Close();
        }
    }
}
