using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace StickyNotes__
{
    public partial class ShortcutsWindow : Window
    {
        private static readonly (string Section, (string Keys, string What)[] Items)[] Groups =
        {
            ("Anywhere (global hotkeys)", new[]
            {
                ("Win + Alt + Z", "Show / collapse the sidebar"),
                ("Win + Alt + N", "New note"),
                ("Win + Alt + Space", "Spotlight search and commands"),
                ("Win + Alt + S", "Screenshot a region (with OCR)"),
                ("Win + Alt + Q", "Quick capture"),
                ("Win + Alt + M", "Meeting note"),
                ("Win + Alt + T", "Save open browser tabs"),
                ("Win + Alt + F", "Save files to a note"),
                ("Win + Alt + G", "Tag mind graph"),
            }),
            ("In the sidebar", new[]
            {
                ("Ctrl + K", "Open Spotlight (search and commands)"),
                ("Ctrl + F", "Focus the search box"),
                ("Up / Down", "Move through notes (Down from search jumps in)"),
                ("Home / End", "First / last note"),
                ("Enter", "Open the selected note, or expand a group"),
                ("Space", "Quick Look preview"),
                ("F", "Pin / unpin the selected note"),
                ("Delete", "Delete the selected note (Undo available)"),
                ("Alt + C", "Toggle the category drawer"),
                ("Esc", "Clear search, then collapse the sidebar"),
                ("F1  or  ?", "This list"),
            }),
            ("Search tips", new[]
            {
                ("#tag   tag:work", "Filter by tag"),
                ("cat:Work", "Filter by category"),
                ("is:todo   is:open", "Notes with tasks / open tasks"),
                ("is:fav   is:today", "Pinned / updated today"),
                ("is:untagged", "Notes with no tag or category"),
                ("/new   /graph   /snip", "Spotlight commands"),
            }),
        };

        public ShortcutsWindow()
        {
            InitializeComponent();
            foreach (var (section, items) in Groups)
            {
                ShortcutsPanel.Children.Add(new TextBlock
                {
                    Text = section,
                    Foreground = (Brush)FindResource("AccentBrush"),
                    FontWeight = FontWeights.SemiBold,
                    FontSize = (double)FindResource("FontSizeS"),
                    Margin = new Thickness(0, 10, 0, 6),
                });
                foreach (var (keys, what) in items)
                {
                    var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    var k = new Border
                    {
                        Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(6, 1, 6, 1),
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Child = new TextBlock { Text = keys, Foreground = Brushes.White, FontFamily = new FontFamily("Consolas"), FontSize = (double)FindResource("FontSizeXS") }
                    };
                    Grid.SetColumn(k, 0);
                    var d = new TextBlock { Text = what, Foreground = (Brush)FindResource("TextSoftBrush"), FontSize = (double)FindResource("FontSizeS"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
                    Grid.SetColumn(d, 1);
                    row.Children.Add(k);
                    row.Children.Add(d);
                    ShortcutsPanel.Children.Add(row);
                }
            }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape || e.Key == Key.F1) { Close(); e.Handled = true; }
        }

        private void Window_Deactivated(object sender, System.EventArgs e) => Close();
    }
}
