using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace StickyNotes__
{
    public class OutlookCalendarItem
    {
        public string Subject { get; set; } = "Meeting";
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
        public string Location { get; set; } = "";
        public string Organizer { get; set; } = "";
        public List<string> Attendees { get; set; } = new();
        public string BodySnippet { get; set; } = "";
        public string JoinUrl { get; set; } = "";
        public bool IsAllDay { get; set; }

        public string TimeDisplay => IsAllDay
            ? "All Day"
            : $"{Start:hh:mm tt} - {End:hh:mm tt}";
    }

    /// <summary>
    /// Late-binding COM helper for Microsoft Outlook desktop.
    /// Works with ANY installed Outlook version (Home M365, Office 2016-2024, DoD M365 Flank Speed / Army 365).
    /// Requires ZERO external NuGet dependencies and ZERO network Graph API approvals.
    /// Runs natively under the user's CAC / Smartcard desktop session.
    /// </summary>
    public static class OutlookInteropHelper
    {
        public static bool IsOutlookInstalled()
        {
            try
            {
                var type = Type.GetTypeFromProgID("Outlook.Application");
                return type != null;
            }
            catch
            {
                return false;
            }
        }

        public static List<OutlookCalendarItem> GetTodaysCalendarEvents()
        {
            DateTime today = DateTime.Today;
            return GetCalendarEvents(today, today.AddDays(1));
        }

        [DllImport("oleaut32.dll", PreserveSig = false)]
        private static extern void GetActiveObject(ref Guid rclsid, IntPtr pvReserved, [MarshalAs(UnmanagedType.IUnknown)] out object ppunk);

        private static object? GetOutlookApp(Type outlookType)
        {
            try
            {
                Guid clsid = outlookType.GUID;
                GetActiveObject(ref clsid, IntPtr.Zero, out object obj);
                return obj;
            }
            catch
            {
                return Activator.CreateInstance(outlookType);
            }
        }

        public static List<OutlookCalendarItem> GetCalendarEvents(DateTime startRange, DateTime endRange)
        {
            var results = new List<OutlookCalendarItem>();

            Type? outlookType = Type.GetTypeFromProgID("Outlook.Application");
            if (outlookType == null) return results;

            object? app = null;
            object? ns = null;
            object? calendarFolder = null;
            object? items = null;
            object? restrictedItems = null;

            try
            {
                app = GetOutlookApp(outlookType);

                if (app == null) return results;

                // Namespace MAPI
                ns = app.GetType().InvokeMember("GetNamespace", BindingFlags.InvokeMethod, null, app, new object[] { "MAPI" });
                if (ns == null) return results;

                // olFolderCalendar = 9
                calendarFolder = ns.GetType().InvokeMember("GetDefaultFolder", BindingFlags.InvokeMethod, null, ns, new object[] { 9 });
                if (calendarFolder == null) return results;

                items = calendarFolder.GetType().InvokeMember("Items", BindingFlags.GetProperty, null, calendarFolder, null);
                if (items == null) return results;

                // Include recurrences
                items.GetType().InvokeMember("IncludeRecurrences", BindingFlags.SetProperty, null, items, new object[] { true });
                items.GetType().InvokeMember("Sort", BindingFlags.InvokeMethod, null, items, new object[] { "[Start]", false });

                // Restrict query
                string filter = $"[Start] >= '{startRange:g}' AND [Start] < '{endRange:g}'";
                try
                {
                    restrictedItems = items.GetType().InvokeMember("Restrict", BindingFlags.InvokeMethod, null, items, new object[] { filter });
                }
                catch
                {
                    // Fallback to all items if restrict fails with local date format
                    restrictedItems = items;
                }

                if (restrictedItems == null) restrictedItems = items;

                int count = (int)restrictedItems.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, restrictedItems, null)!;

                for (int i = 1; i <= Math.Min(count, 50); i++)
                {
                    object? item = null;
                    try
                    {
                        item = restrictedItems.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, restrictedItems, new object[] { i });
                        if (item == null) continue;

                        string subject = item.GetType().InvokeMember("Subject", BindingFlags.GetProperty, null, item, null)?.ToString() ?? "Untitled Meeting";
                        DateTime start = (DateTime)item.GetType().InvokeMember("Start", BindingFlags.GetProperty, null, item, null)!;
                        DateTime end = (DateTime)item.GetType().InvokeMember("End", BindingFlags.GetProperty, null, item, null)!;
                        string location = item.GetType().InvokeMember("Location", BindingFlags.GetProperty, null, item, null)?.ToString() ?? "";
                        string organizer = item.GetType().InvokeMember("Organizer", BindingFlags.GetProperty, null, item, null)?.ToString() ?? "";
                        bool isAllDay = (bool)(item.GetType().InvokeMember("AllDayEvent", BindingFlags.GetProperty, null, item, null) ?? false);
                        string body = item.GetType().InvokeMember("Body", BindingFlags.GetProperty, null, item, null)?.ToString() ?? "";

                        // Filter check if fallback was used
                        if (start < startRange || start >= endRange)
                            continue;

                        // Find Teams or meeting link
                        string joinUrl = "";
                        var linkMatch = Regex.Match(location + " " + body, @"https?://(?:[a-zA-Z0-9.-]+\.)?teams\.microsoft\.(?:us|com)/[^\s\)\>]+|https?://teams\.apps\.mil/[^\s\)\>]+");
                        if (linkMatch.Success)
                        {
                            joinUrl = linkMatch.Value;
                        }

                        // Attendees
                        var attendees = new List<string>();
                        try
                        {
                            object? recipients = item.GetType().InvokeMember("Recipients", BindingFlags.GetProperty, null, item, null);
                            if (recipients != null)
                            {
                                int rCount = (int)recipients.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, recipients, null)!;
                                for (int r = 1; r <= Math.Min(rCount, 25); r++)
                                {
                                    object? rec = recipients.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, recipients, new object[] { r });
                                    if (rec != null)
                                    {
                                        string name = rec.GetType().InvokeMember("Name", BindingFlags.GetProperty, null, rec, null)?.ToString() ?? "";
                                        if (!string.IsNullOrEmpty(name) && !attendees.Contains(name))
                                            attendees.Add(name);
                                        Marshal.ReleaseComObject(rec);
                                    }
                                }
                                Marshal.ReleaseComObject(recipients);
                            }
                        }
                        catch { }

                        string snippet = body.Length > 250 ? body.Substring(0, 247) + "..." : body;

                        results.Add(new OutlookCalendarItem
                        {
                            Subject = subject,
                            Start = start,
                            End = end,
                            Location = location,
                            Organizer = organizer,
                            Attendees = attendees,
                            BodySnippet = snippet,
                            JoinUrl = joinUrl,
                            IsAllDay = isAllDay
                        });
                    }
                    catch { }
                    finally
                    {
                        if (item != null) Marshal.ReleaseComObject(item);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Outlook calendar fetch error: " + ex.Message);
            }
            finally
            {
                if (restrictedItems != null && !ReferenceEquals(restrictedItems, items)) Marshal.ReleaseComObject(restrictedItems);
                if (items != null) Marshal.ReleaseComObject(items);
                if (calendarFolder != null) Marshal.ReleaseComObject(calendarFolder);
                if (ns != null) Marshal.ReleaseComObject(ns);
                if (app != null) Marshal.ReleaseComObject(app);
            }

            results.Sort((a, b) => a.Start.CompareTo(b.Start));
            return results;
        }

        public static bool CreateDraftEmail(string subject, string bodyHtml, IEnumerable<string>? attachmentPaths = null, bool display = true)
        {
            Type? outlookType = Type.GetTypeFromProgID("Outlook.Application");
            if (outlookType == null) return false;

            object? app = null;
            object? mail = null;

            try
            {
                app = GetOutlookApp(outlookType);

                if (app == null) return false;

                // olMailItem = 0
                mail = app.GetType().InvokeMember("CreateItem", BindingFlags.InvokeMethod, null, app, new object[] { 0 });
                if (mail == null) return false;

                mail.GetType().InvokeMember("Subject", BindingFlags.SetProperty, null, mail, new object[] { subject });
                mail.GetType().InvokeMember("HTMLBody", BindingFlags.SetProperty, null, mail, new object[] { bodyHtml });

                if (attachmentPaths != null)
                {
                    object? attachments = mail.GetType().InvokeMember("Attachments", BindingFlags.GetProperty, null, mail, null);
                    if (attachments != null)
                    {
                        foreach (var path in attachmentPaths)
                        {
                            if (File.Exists(path))
                            {
                                attachments.GetType().InvokeMember("Add", BindingFlags.InvokeMethod, null, attachments, new object[] { path });
                            }
                        }
                        Marshal.ReleaseComObject(attachments);
                    }
                }

                if (display)
                {
                    mail.GetType().InvokeMember("Display", BindingFlags.InvokeMethod, null, mail, new object[] { false });
                }
                else
                {
                    mail.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, mail, null);
                }

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine("Outlook draft email creation failed: " + ex.Message);
                return false;
            }
            finally
            {
                if (mail != null) Marshal.ReleaseComObject(mail);
                if (app != null) Marshal.ReleaseComObject(app);
            }
        }

        public static bool CreateOutlookTask(string subject, string body, DateTime? dueDate = null)
        {
            Type? outlookType = Type.GetTypeFromProgID("Outlook.Application");
            if (outlookType == null) return false;

            object? app = null;
            object? task = null;

            try
            {
                app = GetOutlookApp(outlookType);

                if (app == null) return false;

                // olTaskItem = 3
                task = app.GetType().InvokeMember("CreateItem", BindingFlags.InvokeMethod, null, app, new object[] { 3 });
                if (task == null) return false;

                task.GetType().InvokeMember("Subject", BindingFlags.SetProperty, null, task, new object[] { subject });
                task.GetType().InvokeMember("Body", BindingFlags.SetProperty, null, task, new object[] { body });

                if (dueDate.HasValue)
                {
                    task.GetType().InvokeMember("DueDate", BindingFlags.SetProperty, null, task, new object[] { dueDate.Value });
                }

                task.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, task, null);
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine("Outlook task creation failed: " + ex.Message);
                return false;
            }
            finally
            {
                if (task != null) Marshal.ReleaseComObject(task);
                if (app != null) Marshal.ReleaseComObject(app);
            }
        }
    }
}
