using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace StickyNotes__
{
    public class OutlookCalendarViewModel
    {
        public OutlookCalendarItem Item { get; }
        public string Subject => Item.Subject;
        public string TimeDisplay => Item.TimeDisplay;
        public string Organizer => string.IsNullOrEmpty(Item.Organizer) ? "Organizer: (You)" : Item.Organizer;
        public string Location => Item.Location;
        public Visibility LocationVisibility => string.IsNullOrEmpty(Item.Location) ? Visibility.Collapsed : Visibility.Visible;
        public Visibility JoinUrlVisibility => string.IsNullOrEmpty(Item.JoinUrl) ? Visibility.Collapsed : Visibility.Visible;
        public string AttendeesSummary => Item.Attendees.Count > 0
            ? $"👥 {Item.Attendees.Count} attendee{(Item.Attendees.Count == 1 ? "" : "s")} ({string.Join(", ", Item.Attendees.Take(3))}{(Item.Attendees.Count > 3 ? "..." : "")})"
            : "No external attendees";

        public OutlookCalendarViewModel(OutlookCalendarItem item)
        {
            Item = item;
        }
    }

    public partial class OutlookCalendarPickerWindow : Window
    {
        private readonly MainWindow _mainWnd;

        public OutlookCalendarPickerWindow(MainWindow mainWnd)
        {
            InitializeComponent();
            _mainWnd = mainWnd;
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadMeetingsAsync();
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            await LoadMeetingsAsync();
        }

        private async Task LoadMeetingsAsync()
        {
            LoadingText.Visibility = Visibility.Visible;
            EmptyStatePanel.Visibility = Visibility.Collapsed;
            MeetingsListBox.Visibility = Visibility.Collapsed;

            var items = await Task.Run(() =>
            {
                try
                {
                    return OutlookInteropHelper.GetTodaysCalendarEvents();
                }
                catch
                {
                    return new List<OutlookCalendarItem>();
                }
            });

            LoadingText.Visibility = Visibility.Collapsed;

            if (items == null || items.Count == 0)
            {
                EmptyStatePanel.Visibility = Visibility.Visible;
                return;
            }

            var viewModels = items.Select(i => new OutlookCalendarViewModel(i)).ToList();
            MeetingsListBox.ItemsSource = viewModels;
            MeetingsListBox.Visibility = Visibility.Visible;
        }

        private void MeetingCard_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement elem && elem.DataContext is OutlookCalendarViewModel vm)
            {
                CreateNoteFromMeeting(vm.Item);
                Close();
            }
        }

        private void CreateBlankMeeting_Click(object sender, RoutedEventArgs e)
        {
            var item = new OutlookCalendarItem
            {
                Subject = "Meeting",
                Start = DateTime.Now,
                End = DateTime.Now.AddMinutes(30)
            };
            CreateNoteFromMeeting(item);
            Close();
        }

        private void CreateNoteFromMeeting(OutlookCalendarItem item)
        {
            DateTime now = item.Start != default ? item.Start : DateTime.Now;
            string title = $"Meeting - {item.Subject} ({now:MMM d, yyyy})";

            var sb = new StringBuilder();
            sb.AppendLine($"# 👥 {item.Subject}");
            sb.AppendLine($"📅 **Time**: {item.TimeDisplay}");
            if (!string.IsNullOrEmpty(item.Organizer))
            {
                sb.AppendLine($"👤 **Organizer**: {item.Organizer}");
            }
            if (item.Attendees.Count > 0)
            {
                sb.AppendLine($"👥 **Attendees**: {string.Join(", ", item.Attendees)}");
            }
            if (!string.IsNullOrEmpty(item.Location))
            {
                sb.AppendLine($"📍 **Location**: {item.Location}");
            }
            if (!string.IsNullOrEmpty(item.JoinUrl))
            {
                sb.AppendLine($"🔗 **Teams Link**: {item.JoinUrl}");
            }
            sb.AppendLine();
            sb.AppendLine("### 🎯 Action Items");
            sb.AppendLine("- [ ] Follow up on meeting discussion");
            sb.AppendLine("- [ ] Coordinate deliverables");
            sb.AppendLine();
            sb.AppendLine("### 📝 Notes & Discussion");
            if (!string.IsNullOrEmpty(item.BodySnippet))
            {
                sb.AppendLine($"> {item.BodySnippet.Replace("\r\n", "\n> ")}");
                sb.AppendLine();
            }
            sb.AppendLine("- Key point 1");
            sb.AppendLine("- Key point 2");

            string plainText = sb.ToString();

            // Convert to FlowDocument XAML
            var doc = new FlowDocument
            {
                Foreground = System.Windows.Media.Brushes.White,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI, sans-serif")
            };

            foreach (var line in plainText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
            {
                if (line.StartsWith("# "))
                {
                    doc.Blocks.Add(new Paragraph(new Run(line.Substring(2))) { FontWeight = FontWeights.Bold, FontSize = 16, Margin = new Thickness(0, 0, 0, 4) });
                }
                else if (line.StartsWith("### "))
                {
                    doc.Blocks.Add(new Paragraph(new Run(line.Substring(4))) { FontWeight = FontWeights.Bold, FontSize = 13, Margin = new Thickness(0, 6, 0, 2) });
                }
                else
                {
                    doc.Blocks.Add(new Paragraph(new Run(line)) { Margin = new Thickness(0, 0, 0, 1) });
                }
            }

            var range = new TextRange(doc.ContentStart, doc.ContentEnd);
            string xamlContent = NoteContentHelper.SaveRange(range);

            int noteId = DatabaseHelper.CreateNote(title, xamlContent, null, null, "blue");
            var note = DatabaseHelper.GetNote(noteId);
            if (note != null)
            {
                note.Category = "Meetings";
                note.W = 440;
                note.H = 540;
                DatabaseHelper.UpdateNote(note);
            }

            DatabaseHelper.AddTagToNote(noteId, "meeting");
            DatabaseHelper.AddTagToNote(noteId, "outlook");

            _mainWnd.RefreshNotesList();
            _mainWnd.RefreshTagsFilter();
            _mainWnd.OpenNoteWindow(noteId);
            _mainWnd.ShowStatusToast($"Created note for \"{item.Subject}\"");
        }
    }
}
