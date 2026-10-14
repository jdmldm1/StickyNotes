using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace StickyNotes__
{
    public static class IcsCalendarHelper
    {
        public static List<TeamsMeetingData> ParseIcsContent(string icsContent)
        {
            var meetings = new List<TeamsMeetingData>();
            if (string.IsNullOrWhiteSpace(icsContent)) return meetings;

            // Unfold RFC 5545 lines (lines starting with space or tab are continuation of previous line)
            string unfolded = Regex.Replace(icsContent, @"\r?\n[ \t]", "");
            string[] lines = unfolded.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

            TeamsMeetingData? current = null;
            var descriptionBuilder = new StringBuilder();

            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (string.IsNullOrEmpty(line)) continue;

                if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
                {
                    current = new TeamsMeetingData
                    {
                        Title = "Calendar Meeting",
                        StartTime = DateTime.Now,
                        EndTime = DateTime.Now.AddMinutes(30)
                    };
                    descriptionBuilder.Clear();
                    continue;
                }

                if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase))
                {
                    if (current != null)
                    {
                        string desc = descriptionBuilder.ToString();
                        current.NotesSummary = desc;

                        var joinMatch = Regex.Match(desc, @"https?://(?:[a-zA-Z0-9.-]+\.)?teams\.microsoft\.(?:us|com)/[^\s\)\>""\<\;]+|https?://teams\.apps\.mil/[^\s\)\>""\<\;]+", RegexOptions.IgnoreCase);
                        if (joinMatch.Success)
                        {
                            current.JoinUrl = joinMatch.Value;
                        }

                        if (current.JoinUrl.Contains("dod.teams.microsoft.us", StringComparison.OrdinalIgnoreCase) ||
                            current.JoinUrl.Contains(".mil", StringComparison.OrdinalIgnoreCase) ||
                            current.Organizer.Contains(".mil", StringComparison.OrdinalIgnoreCase))
                        {
                            current.IsDoD = true;
                        }

                        meetings.Add(current);
                        current = null;
                    }
                    continue;
                }

                if (current == null) continue;

                int colonIdx = line.IndexOf(':');
                if (colonIdx <= 0) continue;

                string propPart = line.Substring(0, colonIdx);
                string valPart = line.Substring(colonIdx + 1);

                string propName = propPart;
                int semiIdx = propPart.IndexOf(';');
                if (semiIdx > 0)
                {
                    propName = propPart.Substring(0, semiIdx);
                }
                propName = propName.Trim().ToUpperInvariant();

                switch (propName)
                {
                    case "SUMMARY":
                        current.Title = UnescapeIcsText(valPart);
                        break;

                    case "DTSTART":
                        if (TryParseIcsDateTime(valPart, out DateTime dtStart))
                        {
                            current.StartTime = dtStart;
                        }
                        break;

                    case "DTEND":
                        if (TryParseIcsDateTime(valPart, out DateTime dtEnd))
                        {
                            current.EndTime = dtEnd;
                        }
                        break;

                    case "ORGANIZER":
                        string org = ExtractDisplayNameOrEmail(propPart, valPart);
                        if (!string.IsNullOrEmpty(org)) current.Organizer = org;
                        break;

                    case "ATTENDEE":
                        string attendee = ExtractDisplayNameOrEmail(propPart, valPart);
                        if (!string.IsNullOrEmpty(attendee) && !current.Attendees.Contains(attendee))
                        {
                            current.Attendees.Add(attendee);
                        }
                        break;

                    case "LOCATION":
                        string loc = UnescapeIcsText(valPart);
                        if (string.IsNullOrEmpty(current.JoinUrl))
                        {
                            var locJoin = Regex.Match(loc, @"https?://[^\s\)\>""\<\;]+", RegexOptions.IgnoreCase);
                            if (locJoin.Success) current.JoinUrl = locJoin.Value;
                        }
                        break;

                    case "DESCRIPTION":
                        descriptionBuilder.AppendLine(UnescapeIcsText(valPart));
                        break;
                }
            }

            return meetings;
        }

        private static string ExtractDisplayNameOrEmail(string propPart, string valPart)
        {
            var cnMatch = Regex.Match(propPart, @"CN=(?:""([^""]+)""|([^;:]+))", RegexOptions.IgnoreCase);
            if (cnMatch.Success)
            {
                string name = cnMatch.Groups[1].Success ? cnMatch.Groups[1].Value : cnMatch.Groups[2].Value;
                if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
            }

            string cleanVal = valPart.Replace("mailto:", "", StringComparison.OrdinalIgnoreCase).Trim();
            return cleanVal;
        }

        private static bool TryParseIcsDateTime(string raw, out DateTime result)
        {
            result = DateTime.Now;
            string clean = raw.Trim();

            string[] formats = new[]
            {
                "yyyyMMdd'T'HHmmss'Z'",
                "yyyyMMdd'T'HHmmss",
                "yyyyMMdd"
            };

            foreach (var fmt in formats)
            {
                if (DateTime.TryParseExact(clean, fmt, CultureInfo.InvariantCulture,
                    clean.EndsWith("Z") ? DateTimeStyles.AssumeUniversal : DateTimeStyles.AssumeLocal,
                    out DateTime dt))
                {
                    result = dt.ToLocalTime();
                    return true;
                }
            }

            return DateTime.TryParse(clean, out result);
        }

        private static string UnescapeIcsText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text
                .Replace(@"\\", @"\")
                .Replace(@"\,", ",")
                .Replace(@"\;", ";")
                .Replace(@"\n", "\n")
                .Replace(@"\N", "\n");
        }
    }
}
