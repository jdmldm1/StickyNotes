using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace StickyNotes__
{
    public partial class TeamsMeetingWindow : Window
    {
        private readonly MainWindow _mainWnd;
        private TeamsMeetingData _currentData = new();
        private CancellationTokenSource? _loginCts;
        private string? _deviceLoginUrl;
        private string? _cachedAccessToken;
        private MicrosoftCloudEnvironment _cachedCloudEnv;

        private const string DefaultPublicClientId = "d3590ed6-52b3-4102-aeff-aad2292ab01c";

        public TeamsMeetingWindow(MainWindow mainWnd)
        {
            InitializeComponent();
            _mainWnd = mainWnd;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(TranscriptInputTextBox.Text))
            {
                TranscriptInputTextBox.Text = @"WEBVTT

00:00:01.000 --> 00:00:05.000
<v Sarah Connor>Good morning team. Today we are aligning on the Q3 roadmap and delivery dates.</v>

00:00:06.000 --> 00:00:11.000
<v John Doe>I will complete the API integration and share the documentation by Friday.</v>

00:00:12.000 --> 00:00:16.500
<v Alex Rivera>Can you review the frontend design specs? I'll assign the Jira ticket to Sarah.</v>

00:00:17.000 --> 00:00:22.000
<v Sarah Connor>Sounds good. Let's make sure our deadline next Wednesday is met.</v>";
                AutoDetect();
            }

            try
            {
                var cfg = SettingsService.Current;
                if (!string.IsNullOrWhiteSpace(cfg.MicrosoftGraphClientId))
                {
                    ClientIdTextBox.Text = cfg.MicrosoftGraphClientId;
                }
                if (!string.IsNullOrWhiteSpace(cfg.MicrosoftGraphTenantId))
                {
                    TenantIdTextBox.Text = cfg.MicrosoftGraphTenantId;
                }
                if (!string.IsNullOrWhiteSpace(cfg.MicrosoftGraphEnvironment))
                {
                    for (int i = 0; i < CloudEnvironmentCombo.Items.Count; i++)
                    {
                        if (CloudEnvironmentCombo.Items[i] is ComboBoxItem item &&
                            string.Equals(item.Tag?.ToString(), cfg.MicrosoftGraphEnvironment, StringComparison.OrdinalIgnoreCase))
                        {
                            CloudEnvironmentCombo.SelectedIndex = i;
                            break;
                        }
                    }
                }
            }
            catch { }

            RefreshSmartcardStatus();
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            _loginCts?.Cancel();
            Close();
        }

        private void TabTranscript_Click(object sender, RoutedEventArgs e)
        {
            TranscriptImportPanel.Visibility = Visibility.Visible;
            CloudSyncPanel.Visibility = Visibility.Collapsed;
            TabTranscriptBtn.Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x30));
            TabTranscriptBtn.Foreground = Brushes.White;
            TabCloudBtn.Background = Brushes.Transparent;
            TabCloudBtn.Foreground = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xB0));
        }

        private void TabCloud_Click(object sender, RoutedEventArgs e)
        {
            TranscriptImportPanel.Visibility = Visibility.Collapsed;
            CloudSyncPanel.Visibility = Visibility.Visible;
            TabCloudBtn.Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x30));
            TabCloudBtn.Foreground = Brushes.White;
            TabTranscriptBtn.Background = Brushes.Transparent;
            TabTranscriptBtn.Foreground = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xB0));
        }

        private void BrowseFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select Calendar or Transcript File",
                Filter = "All Supported (*.ics;*.vtt;*.txt)|*.ics;*.vtt;*.txt|iCalendar Meetings (*.ics)|*.ics|Teams Transcripts (*.vtt;*.txt)|*.vtt;*.txt|All Files (*.*)|*.*",
                DefaultExt = ".ics"
            };

            if (dlg.ShowDialog() == true)
            {
                try
                {
                    string content = File.ReadAllText(dlg.FileName);
                    string nameWithoutExt = Path.GetFileNameWithoutExtension(dlg.FileName);

                    if (dlg.FileName.EndsWith(".ics", StringComparison.OrdinalIgnoreCase))
                    {
                        var parsed = IcsCalendarHelper.ParseIcsContent(content);
                        if (parsed.Count > 0)
                        {
                            var first = parsed[0];
                            MeetingTitleTextBox.Text = first.Title;
                            TranscriptInputTextBox.Text = $"Meeting: {first.Title}\nTime: {first.StartTime:g} - {first.EndTime:t}\nOrganizer: {first.Organizer}\nJoin Link: {first.JoinUrl}\n\nDescription:\n{first.NotesSummary}";
                            _currentData = first;
                            AutoDetect();
                            return;
                        }
                    }

                    TranscriptInputTextBox.Text = content;
                    MeetingTitleTextBox.Text = nameWithoutExt.Replace('_', ' ').Replace('-', ' ');
                    AutoDetect();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Unable to read file: " + ex.Message, "File Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void TranscriptInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            string text = TranscriptInputTextBox.Text;
            int lineCount = string.IsNullOrWhiteSpace(text) ? 0 : text.Split('\n').Length;
            TranscriptStatsText.Text = $"💬 {lineCount} lines";
        }

        private void AutoDetect_Click(object sender, RoutedEventArgs e)
        {
            AutoDetect();
        }

        private void AutoDetect()
        {
            string raw = TranscriptInputTextBox.Text;
            if (string.IsNullOrWhiteSpace(raw)) return;

            string title = MeetingTitleTextBox.Text.Trim();

            if (raw.Contains("WEBVTT", StringComparison.OrdinalIgnoreCase) || raw.Contains("-->"))
            {
                _currentData = TeamsIntegrationHelper.ParseVttTranscript(raw, title);
            }
            else
            {
                _currentData = TeamsIntegrationHelper.ParsePastedRecap(raw, title);
            }

            _currentData.Title = string.IsNullOrWhiteSpace(title) ? _currentData.Title : title;

            AttendeesWrapPanel.Children.Clear();
            if (_currentData.Attendees.Count == 0)
            {
                AttendeesWrapPanel.Children.Add(new TextBlock
                {
                    Text = "None detected (type speaker names with 'Name: ' in transcript)",
                    Foreground = Brushes.Gray,
                    FontSize = 10
                });
            }
            else
            {
                foreach (var att in _currentData.Attendees)
                {
                    var pill = new Border
                    {
                        Background = new SolidColorBrush(Color.FromArgb(40, 59, 130, 246)),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(90, 59, 130, 246)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(6, 1, 6, 1),
                        Margin = new Thickness(0, 0, 4, 2)
                    };
                    pill.Child = new TextBlock
                    {
                        Text = "👤 " + att,
                        Foreground = new SolidColorBrush(Color.FromRgb(0x80, 0xD0, 0xFF)),
                        FontSize = 10
                    };
                    AttendeesWrapPanel.Children.Add(pill);
                }
            }

            ActionItemsBadgeText.Text = $"🎯 {_currentData.ActionItems.Count} action item{(_currentData.ActionItems.Count == 1 ? "" : "s")} detected";
            if (_currentData.IsDoD)
            {
                ImportStatusText.Text = $"🛡️ DoD Teams (dod.teams.microsoft.us): {_currentData.Attendees.Count} attendees, {_currentData.ActionItems.Count} action items.";
                if (SaveAsSecureCheck != null && SaveAsSecureCheck.IsChecked != true)
                {
                    SaveAsSecureCheck.IsChecked = true;
                }
            }
            else
            {
                ImportStatusText.Text = $"Detected {_currentData.Attendees.Count} attendees and {_currentData.ActionItems.Count} action items.";
            }
        }

        private void CreateStickyNote_Click(object sender, RoutedEventArgs e)
        {
            AutoDetect();

            string title = MeetingTitleTextBox.Text.Trim();
            if (string.IsNullOrEmpty(title)) title = "Teams Meeting Notes";
            _currentData.Title = title;

            string formattedContent = TeamsIntegrationHelper.FormatAsStickyNote(_currentData);

            bool makeSecure = SaveAsSecureCheck.IsChecked == true;
            string contentPackage;
            string noteColor = makeSecure ? "charcoal" : "blue";

            if (makeSecure)
            {
                if (!VaultService.IsConfigured)
                {
                    var setupDialog = new PasswordDialog(
                        "Set a password for your secure notes vault. This protects all notes you mark as secure.\n\nThere is no way to recover this password if you forget it.",
                        "Set Up Secure Notes", confirm: true)
                    { Owner = this };
                    if (setupDialog.ShowDialog() != true) return;
                    VaultService.SetupVault(setupDialog.Password);
                }
                else if (!VaultService.IsUnlocked)
                {
                    var unlockDialog = new PasswordDialog("Enter your vault password to encrypt this meeting note.", "Unlock Vault") { Owner = this };
                    if (unlockDialog.ShowDialog() != true) return;
                    if (!VaultService.TryUnlock(unlockDialog.Password))
                    {
                        MessageBox.Show("Incorrect password.", "Unlock Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                }

                string plainPackage = NoteContentHelper.BuildContentFromPlainText(formattedContent);
                contentPackage = VaultService.Encrypt(plainPackage);
            }
            else
            {
                contentPackage = NoteContentHelper.BuildContentFromPlainText(formattedContent);
            }

            int noteId = DatabaseHelper.CreateNote(
                title: title,
                content: contentPackage,
                imagePath: null,
                ocrText: null,
                color: noteColor,
                isSecure: makeSecure
            );

            var note = DatabaseHelper.GetNote(noteId);
            if (note != null)
            {
                note.Category = "Meeting";
                DatabaseHelper.UpdateNote(note);
            }

            try
            {
                DatabaseHelper.AddTagToNote(noteId, "meeting");
                DatabaseHelper.AddTagToNote(noteId, "teams");
                if (makeSecure)
                {
                    DatabaseHelper.AddTagToNote(noteId, "cui");
                    DatabaseHelper.AddTagToNote(noteId, "dod");
                }
            }
            catch { }

            _mainWnd.RefreshNotesList();
            _mainWnd.OpenNoteWindow(noteId);
            Close();
        }

        private void CopyBluf_Click(object sender, RoutedEventArgs e)
        {
            AutoDetect();
            try
            {
                string bluf = TeamsIntegrationHelper.GenerateBlufBrief(_currentData);
                Clipboard.SetText(bluf);
                if (sender is Button btn)
                {
                    string prev = btn.Content.ToString() ?? "📋 Copy BLUF";
                    btn.Content = "✓ Copied!";
                    var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                    t.Tick += (s, args) => { t.Stop(); btn.Content = prev; };
                    t.Start();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Unable to copy BLUF: " + ex.Message, "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void LaunchHud_Click(object sender, RoutedEventArgs e)
        {
            AutoDetect();
            string title = MeetingTitleTextBox.Text.Trim();
            if (string.IsNullOrEmpty(title)) title = "Active Meeting";
            _currentData.Title = title;

            string formattedContent = TeamsIntegrationHelper.FormatAsStickyNote(_currentData);
            string contentPackage = NoteContentHelper.BuildContentFromPlainText(formattedContent);
            int noteId = DatabaseHelper.CreateNote(
                title: title,
                content: contentPackage,
                imagePath: null,
                ocrText: null,
                color: "blue"
            );

            var hud = new MeetingHudWindow(_mainWnd, noteId, _currentData);
            hud.Show();
            Close();
        }

        #region Cloud Sync

        private MicrosoftCloudEnvironment GetSelectedCloudEnvironment()
        {
            if (CloudEnvironmentCombo?.SelectedItem is ComboBoxItem item && item.Tag is string tag)
            {
                if (tag == "USGovDoD") return MicrosoftCloudEnvironment.USGovDoD;
                if (tag == "USGovGCCHigh") return MicrosoftCloudEnvironment.USGovGCCHigh;
            }
            return MicrosoftCloudEnvironment.Commercial;
        }

        private void CloudEnvironmentCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var env = GetSelectedCloudEnvironment();
            if (TenantLabelTextBlock == null || TenantIdTextBox == null || ClientIdTextBox == null || SignInBtn == null) return;

            switch (env)
            {
                case MicrosoftCloudEnvironment.USGovDoD:
                    TenantLabelTextBlock.Text = "DoD Tenant ID (GUID or 'organizations'):";
                    if (TenantIdTextBox.Text == "common") TenantIdTextBox.Text = "organizations";
                    SignInBtn.Content = "🔑 Sign in with DoD Account (dod.teams.microsoft.us)";
                    break;
                case MicrosoftCloudEnvironment.USGovGCCHigh:
                    TenantLabelTextBlock.Text = "GCC High Tenant ID (GUID or 'organizations'):";
                    if (TenantIdTextBox.Text == "common") TenantIdTextBox.Text = "organizations";
                    SignInBtn.Content = "🔑 Sign in with GCC High Account";
                    break;
                default:
                    TenantLabelTextBlock.Text = "Tenant ID (e.g. 'common' or corporate tenant GUID):";
                    if (TenantIdTextBox.Text == "organizations") TenantIdTextBox.Text = "common";
                    SignInBtn.Content = "🔑 Sign in with Microsoft 365";
                    break;
            }
        }

        private void ToggleAzureConfig_Click(object sender, RoutedEventArgs e)
        {
            bool opening = AzureConfigBorder.Visibility != Visibility.Visible;
            AzureConfigBorder.Visibility = opening ? Visibility.Visible : Visibility.Collapsed;
            if (opening) RefreshSmartcardStatus();
        }

        private void RefreshSmartcardStatus()
        {
            if (SmartcardStatusTextBlock == null) return;
            var (hasCerts, desc) = TeamsIntegrationHelper.CheckSmartcardPkiStatus();
            SmartcardStatusTextBlock.Text = desc;
            SmartcardStatusTextBlock.Foreground = hasCerts
                ? new SolidColorBrush(Color.FromRgb(0x86, 0xEF, 0xAC))
                : new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
        }

        private async void SyncLocalOutlookMeetings_Click(object sender, RoutedEventArgs e)
        {
            SyncLocalOutlookBtn.IsEnabled = false;
            SyncLocalOutlookBtn.Content = "⏳ Scanning Outlook Calendar...";
            MeetingsHeaderTextBlock.Text = "📅 Today's Outlook & Teams Meetings (Desktop Sync)";

            try
            {
                var items = await Task.Run(() => OutlookInteropHelper.GetTodaysCalendarEvents());
                if (items == null || items.Count == 0)
                {
                    CloudMeetingsListPanel.Children.Clear();
                    var emptyPanel = new StackPanel { Margin = new Thickness(12) };
                    emptyPanel.Children.Add(new TextBlock
                    {
                        Text = "No appointments found on your Outlook calendar for today.",
                        Foreground = Brushes.LightGray,
                        FontSize = 11,
                        FontWeight = FontWeights.SemiBold
                    });
                    emptyPanel.Children.Add(new TextBlock
                    {
                        Text = "Tip: Make sure Microsoft Outlook desktop is running with your active profile (Home or DoD CAC). For meetings later this week, click 'Full Calendar Picker...'.",
                        Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
                        FontSize = 10,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 4, 0, 0)
                    });
                    CloudMeetingsListPanel.Children.Add(emptyPanel);
                }
                else
                {
                    var meetings = items.Select(item => new TeamsMeetingData
                    {
                        Title = string.IsNullOrWhiteSpace(item.Subject) ? "Outlook Meeting" : item.Subject,
                        StartTime = item.Start,
                        EndTime = item.End,
                        Organizer = item.Organizer,
                        Attendees = new List<string>(item.Attendees),
                        JoinUrl = item.JoinUrl ?? "",
                        NotesSummary = item.BodySnippet ?? "",
                        IsDoD = (item.JoinUrl != null && (item.JoinUrl.Contains("dod.teams.microsoft.us", StringComparison.OrdinalIgnoreCase) || item.JoinUrl.Contains(".mil", StringComparison.OrdinalIgnoreCase))) ||
                                (item.Organizer != null && item.Organizer.Contains(".mil", StringComparison.OrdinalIgnoreCase))
                    }).ToList();

                    RenderCloudMeetings(meetings);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Could not connect to Outlook:\n{ex.Message}\n\nPlease verify that Microsoft Outlook is running on your computer.",
                    "Outlook Calendar Sync",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            finally
            {
                SyncLocalOutlookBtn.IsEnabled = true;
                SyncLocalOutlookBtn.Content = "📅 Load Today's Meetings (Desktop Outlook / Teams)";
            }
        }

        private void OpenFullCalendarPicker_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var picker = new OutlookCalendarPickerWindow(_mainWnd) { Owner = this };
                picker.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not open Calendar Picker:\n{ex.Message}", "Calendar Picker", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OpenIcsFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open Calendar Appointment / Meeting (.ics)",
                Filter = "iCalendar Files (*.ics)|*.ics|All Files (*.*)|*.*",
                DefaultExt = ".ics"
            };

            if (dlg.ShowDialog() == true)
            {
                try
                {
                    string content = File.ReadAllText(dlg.FileName);
                    var meetings = IcsCalendarHelper.ParseIcsContent(content);
                    if (meetings.Count > 0)
                    {
                        MeetingsHeaderTextBlock.Text = $"📅 Imported from {Path.GetFileName(dlg.FileName)} ({meetings.Count} meeting{(meetings.Count == 1 ? "" : "s")})";
                        RenderCloudMeetings(meetings);
                    }
                    else
                    {
                        MessageBox.Show("No meeting events (VEVENT) found in this .ics file.", "Import Calendar File", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Unable to read .ics file:\n" + ex.Message, "File Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void OpenAzurePortal_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://portal.azure.com/#view/Microsoft_AAD_RegisteredApps/CreateApplicationBlade") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not open browser: " + ex.Message, "Azure Portal", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void SaveAzureConfig_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var cfg = SettingsService.Current;
                cfg.MicrosoftGraphClientId = ClientIdTextBox.Text.Trim();
                cfg.MicrosoftGraphTenantId = TenantIdTextBox.Text.Trim();
                cfg.MicrosoftGraphEnvironment = GetSelectedCloudEnvironment().ToString();
                SettingsService.Save(cfg);
                MessageBox.Show("Azure App Configuration saved successfully!", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error saving settings: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void CancelDeviceLogin_Click(object sender, RoutedEventArgs e)
        {
            _loginCts?.Cancel();
            DeviceCodeBanner.Visibility = Visibility.Collapsed;
            ResetSignInButton();
        }

        private void ResetSignInButton()
        {
            SignInBtn.IsEnabled = true;
            var env = GetSelectedCloudEnvironment();
            SignInBtn.Content = env == MicrosoftCloudEnvironment.USGovDoD
                ? "🔑 Sign in with US Gov DoD Account"
                : "🔑 Sign in with Microsoft 365";
            SignInBtn.Background = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4));
        }

        private async void SignInMicrosoft_Click(object sender, RoutedEventArgs e)
        {
            var env = GetSelectedCloudEnvironment();

            string clientId = ClientIdTextBox.Text.Trim();

            if (string.IsNullOrEmpty(clientId))
            {
                AzureConfigBorder.Visibility = Visibility.Visible;
                var res = MessageBox.Show(
                    "Direct Microsoft Graph Cloud API requires an Azure Application (Client) ID.\n\n" +
                    "Why? Microsoft blocks third-party apps from borrowing Microsoft's internal App IDs (like Office/Teams) to protect your account from unauthorized consent.\n\n" +
                    "• Recommended (Zero Login): Use 'Load Today's Meetings' or 'Open .ics / Invite'!\n" +
                    "• Cloud Sync: Would you like to open the Azure Portal to register a free App ID in 60 seconds?",
                    "Azure Client ID Required for Direct Cloud Sync",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (res == MessageBoxResult.Yes)
                {
                    OpenAzurePortal_Click(sender, e);
                }
                return;
            }

            string tenantId = string.IsNullOrWhiteSpace(TenantIdTextBox.Text)
                ? (env == MicrosoftCloudEnvironment.Commercial ? "common" : "organizations")
                : TenantIdTextBox.Text.Trim();

            try
            {
                var cfg = SettingsService.Current;
                cfg.MicrosoftGraphClientId = clientId;
                cfg.MicrosoftGraphTenantId = tenantId;
                cfg.MicrosoftGraphEnvironment = env.ToString();
                SettingsService.Save(cfg);
            }
            catch { }

            SignInBtn.IsEnabled = false;
            SignInBtn.Content = "⏳ Requesting login code...";

            var resp = await TeamsIntegrationHelper.StartDeviceCodeLoginAsync(clientId, tenantId, env);
            if (resp == null || !string.IsNullOrEmpty(resp.error) || string.IsNullOrEmpty(resp.user_code))
            {
                ResetSignInButton();
                string errDesc = resp?.error_description ?? "Network or connection error";

                if (errDesc.Contains("AADSTS70002") || errDesc.Contains("mobile", StringComparison.OrdinalIgnoreCase))
                {
                    var dlgResult = MessageBox.Show(
                        "Almost there! In your Azure App Registration, you need to enable 'Public client flows':\n\n" +
                        "1. Go to Azure Portal -> Your App Registration -> 'Authentication'\n" +
                        "2. Scroll down to 'Advanced settings' -> 'Allow public client flows'\n" +
                        "3. Toggle 'Enable the following mobile and desktop flows' to YES\n" +
                        "4. Click Save at the top\n\n" +
                        "Would you like to open the Authentication page for your App in Azure Portal now?",
                        "Enable Public Client Flows (1 Click)",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Information);

                    if (dlgResult == MessageBoxResult.Yes)
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo($"https://portal.azure.com/#view/Microsoft_AAD_RegisteredApps/ApplicationMenuBlade/~/Authentication/appId/{clientId}") { UseShellExecute = true });
                        }
                        catch { }
                    }
                    return;
                }

                MessageBox.Show(
                    $"Unable to start Microsoft authentication:\n\n{errDesc}\n\nTip: You can use Desktop Outlook & Teams Sync right above, or open an .ics calendar invite without signing in!",
                    "Microsoft Sign In Notice",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            _deviceLoginUrl = resp.verification_uri;
            DeviceCodeTextBox.Text = resp.user_code;
            DeviceCodeInstructionText.Text = $"1. Open {resp.verification_uri}\n2. Enter code: {resp.user_code}\n3. Sign in to your Microsoft account.";
            DeviceCodeBanner.Visibility = Visibility.Visible;

            _loginCts?.Cancel();
            _loginCts = new CancellationTokenSource();
            SignInBtn.Content = "⏳ Waiting for browser sign-in...";

            try
            {
                string? token = await TeamsIntegrationHelper.PollForTokenAsync(clientId, resp.device_code, resp.interval, _loginCts.Token, tenantId, env);

                if (!string.IsNullOrEmpty(token))
                {
                    _cachedAccessToken = token;
                    _cachedCloudEnv = env;
                    DeviceCodeBanner.Visibility = Visibility.Collapsed;
                    SignInBtn.Content = "✓ Connected to Microsoft 365";
                    SignInBtn.Background = new SolidColorBrush(Color.FromRgb(0x16, 0x7a, 0x36));
                    MeetingsHeaderTextBlock.Text = "📅 Recent & Upcoming Calendar Events (Cloud Graph)";

                    var meetings = await TeamsIntegrationHelper.FetchCalendarMeetingsAsync(token, env);
                    RenderCloudMeetings(meetings);
                }
                else
                {
                    DeviceCodeBanner.Visibility = Visibility.Collapsed;
                    ResetSignInButton();
                }
            }
            catch (OperationCanceledException)
            {
                DeviceCodeBanner.Visibility = Visibility.Collapsed;
                ResetSignInButton();
            }
            catch (Exception ex)
            {
                DeviceCodeBanner.Visibility = Visibility.Collapsed;
                ResetSignInButton();
                MessageBox.Show($"Sign in error: {ex.Message}", "Microsoft Sign In", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void RefreshMeetings_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_cachedAccessToken))
            {
                RefreshMeetingsBtn.IsEnabled = false;
                RefreshMeetingsBtn.Content = "⏳...";
                try
                {
                    var meetings = await TeamsIntegrationHelper.FetchCalendarMeetingsAsync(_cachedAccessToken, _cachedCloudEnv);
                    RenderCloudMeetings(meetings);
                }
                finally
                {
                    RefreshMeetingsBtn.IsEnabled = true;
                    RefreshMeetingsBtn.Content = "🔄 Refresh";
                }
            }
            else
            {
                SyncLocalOutlookMeetings_Click(sender, e);
            }
        }

        private void OpenDeviceLogin_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(DeviceCodeTextBox.Text);
                string url = string.IsNullOrEmpty(_deviceLoginUrl) ? "https://login.microsoft.com/device" : _deviceLoginUrl;
                if (SecurityHelper.IsSafeWebUri(url))
                {
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                }
            }
            catch { }
        }

        private void RenderCloudMeetings(List<TeamsMeetingData> meetings)
        {
            CloudMeetingsListPanel.Children.Clear();

            if (meetings.Count == 0)
            {
                var emptyPanel = new StackPanel { Margin = new Thickness(12) };
                emptyPanel.Children.Add(new TextBlock
                {
                    Text = "No calendar events or meetings found for your account.",
                    Foreground = Brushes.LightGray,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold
                });
                emptyPanel.Children.Add(new TextBlock
                {
                    Text = "Tip: Make sure the test event is on the primary calendar of the Microsoft account you signed in with. Click '🔄 Refresh' above to re-check.",
                    Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
                    FontSize = 10,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0)
                });
                CloudMeetingsListPanel.Children.Add(emptyPanel);
                return;
            }

            foreach (var m in meetings)
            {
                var card = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x26)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x30, 0x30, 0x3E)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 6)
                };

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var infoStack = new StackPanel();
                Grid.SetColumn(infoStack, 0);

                infoStack.Children.Add(new TextBlock
                {
                    Text = m.Title,
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 12
                });

                string meta = $"📅 {m.StartTime:g} - {m.EndTime:t}";
                if (!string.IsNullOrEmpty(m.Organizer)) meta += $" · {m.Organizer}";
                if (m.Attendees.Count > 0) meta += $" · 👥 {m.Attendees.Count} attendees";

                infoStack.Children.Add(new TextBlock
                {
                    Text = meta,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x9E, 0x9E, 0xAC)),
                    FontSize = 10,
                    Margin = new Thickness(0, 3, 0, 0)
                });

                grid.Children.Add(infoStack);

                var actionsStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

                if (!string.IsNullOrEmpty(m.JoinUrl))
                {
                    var joinBtn = new Button
                    {
                        Content = "🚀 Join",
                        ToolTip = "Join online Microsoft Teams meeting",
                        Padding = new Thickness(8, 4, 8, 4),
                        Margin = new Thickness(0, 0, 6, 0),
                        Background = new SolidColorBrush(Color.FromRgb(0x4F, 0x46, 0xE5)),
                        Foreground = Brushes.White,
                        FontSize = 10.5,
                        FontWeight = FontWeights.SemiBold,
                        BorderThickness = new Thickness(0),
                        Cursor = Cursors.Hand
                    };
                    joinBtn.Resources.Add(typeof(Border), new Style(typeof(Border))
                    {
                        Setters = { new Setter(Border.CornerRadiusProperty, new CornerRadius(4)) }
                    });
                    string joinUrl = m.JoinUrl;
                    joinBtn.Click += (s, args) =>
                    {
                        try
                        {
                            if (SecurityHelper.IsSafeWebUri(joinUrl))
                            {
                                Process.Start(new ProcessStartInfo(joinUrl) { UseShellExecute = true });
                            }
                        }
                        catch { }
                    };
                    actionsStack.Children.Add(joinBtn);
                }

                var createBtn = new Button
                {
                    Content = "📝 Create Note",
                    ToolTip = "Create a structured sticky note from this meeting",
                    Padding = new Thickness(10, 4, 10, 4),
                    Background = new SolidColorBrush(Color.FromRgb(0x00, 0x84, 0xFF)),
                    Foreground = Brushes.White,
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand
                };
                createBtn.Resources.Add(typeof(Border), new Style(typeof(Border))
                {
                    Setters = { new Setter(Border.CornerRadiusProperty, new CornerRadius(4)) }
                });

                var captured = m;
                createBtn.Click += (s, args) =>
                {
                    string noteContent = TeamsIntegrationHelper.FormatAsStickyNote(captured);
                    string xamlPkg = NoteContentHelper.BuildContentFromPlainText(noteContent);
                    int newNoteId = DatabaseHelper.CreateNote(
                        title: captured.Title,
                        content: xamlPkg,
                        imagePath: null,
                        ocrText: null,
                        color: captured.IsDoD ? "green" : "blue"
                    );

                    var newNote = DatabaseHelper.GetNote(newNoteId);
                    if (newNote != null)
                    {
                        newNote.Category = "Meeting";
                        DatabaseHelper.UpdateNote(newNote);
                    }

                    try
                    {
                        DatabaseHelper.AddTagToNote(newNoteId, "meeting");
                        DatabaseHelper.AddTagToNote(newNoteId, "teams");
                        if (captured.IsDoD) DatabaseHelper.AddTagToNote(newNoteId, "dod");
                    }
                    catch { }

                    _mainWnd.RefreshNotesList();
                    _mainWnd.OpenNoteWindow(newNoteId);
                    Close();
                };

                actionsStack.Children.Add(createBtn);

                Grid.SetColumn(actionsStack, 1);
                grid.Children.Add(actionsStack);

                card.Child = grid;
                CloudMeetingsListPanel.Children.Add(card);
            }
        }

        #endregion
    }
}
