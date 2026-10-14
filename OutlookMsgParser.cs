using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace StickyNotes__
{
    public class ParsedEmailMessage
    {
        public string Subject { get; set; } = "Imported Email";
        public string From { get; set; } = "";
        public string To { get; set; } = "";
        public DateTime? Date { get; set; }
        public string Body { get; set; } = "";
        public List<string> AttachmentFilePaths { get; set; } = new();
    }

    public static class OutlookMsgParser
    {
        public static bool CanParse(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return false;
            string ext = Path.GetExtension(filePath);
            return ext.Equals(".msg", StringComparison.OrdinalIgnoreCase) ||
                   ext.Equals(".eml", StringComparison.OrdinalIgnoreCase);
        }

        public static ParsedEmailMessage Parse(string filePath)
        {
            string ext = Path.GetExtension(filePath);
            if (ext.Equals(".eml", StringComparison.OrdinalIgnoreCase))
            {
                return ParseEml(filePath);
            }

            return ParseMsg(filePath);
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

        public static ParsedEmailMessage ParseMsg(string msgPath)
        {
            Type? outlookType = Type.GetTypeFromProgID("Outlook.Application");
            if (outlookType != null)
            {
                object? app = null;
                object? ns = null;
                object? item = null;
                try
                {
                    app = GetOutlookApp(outlookType);

                    if (app != null)
                    {
                        ns = app.GetType().InvokeMember("GetNamespace", BindingFlags.InvokeMethod, null, app, new object[] { "MAPI" });
                        if (ns != null)
                        {
                            item = ns.GetType().InvokeMember("OpenSharedItem", BindingFlags.InvokeMethod, null, ns, new object[] { msgPath });
                            if (item != null)
                            {
                                string subject = item.GetType().InvokeMember("Subject", BindingFlags.GetProperty, null, item, null)?.ToString() ?? "";
                                string senderName = item.GetType().InvokeMember("SenderName", BindingFlags.GetProperty, null, item, null)?.ToString() ?? "";
                                string senderEmail = item.GetType().InvokeMember("SenderEmailAddress", BindingFlags.GetProperty, null, item, null)?.ToString() ?? "";
                                string body = item.GetType().InvokeMember("Body", BindingFlags.GetProperty, null, item, null)?.ToString() ?? "";
                                DateTime? received = null;
                                try
                                {
                                    received = (DateTime?)item.GetType().InvokeMember("ReceivedTime", BindingFlags.GetProperty, null, item, null);
                                }
                                catch { }

                                var attachmentsList = new List<string>();
                                try
                                {
                                    object? attachments = item.GetType().InvokeMember("Attachments", BindingFlags.GetProperty, null, item, null);
                                    if (attachments != null)
                                    {
                                        int count = (int)attachments.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, attachments, null)!;
                                        string tempAttachDir = Path.Combine(AppConfig.AttachmentsDir, "email_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                                        Directory.CreateDirectory(tempAttachDir);

                                        for (int i = 1; i <= count; i++)
                                        {
                                            object? att = attachments.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, attachments, new object[] { i });
                                            if (att != null)
                                            {
                                                string fName = att.GetType().InvokeMember("FileName", BindingFlags.GetProperty, null, att, null)?.ToString() ?? $"attach_{i}";
                                                string targetPath = Path.Combine(tempAttachDir, fName);
                                                att.GetType().InvokeMember("SaveAsFile", BindingFlags.InvokeMethod, null, att, new object[] { targetPath });
                                                attachmentsList.Add(targetPath);
                                                Marshal.ReleaseComObject(att);
                                            }
                                        }
                                        Marshal.ReleaseComObject(attachments);
                                    }
                                }
                                catch { }

                                return new ParsedEmailMessage
                                {
                                    Subject = string.IsNullOrWhiteSpace(subject) ? Path.GetFileNameWithoutExtension(msgPath) : subject,
                                    From = string.IsNullOrEmpty(senderEmail) ? senderName : $"{senderName} <{senderEmail}>",
                                    Date = received,
                                    Body = body,
                                    AttachmentFilePaths = attachmentsList
                                };
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Outlook COM .msg parse fallback: " + ex.Message);
                }
                finally
                {
                    if (item != null) Marshal.ReleaseComObject(item);
                    if (ns != null) Marshal.ReleaseComObject(ns);
                    if (app != null) Marshal.ReleaseComObject(app);
                }
            }

            // Fallback text extraction if Outlook is not installed
            string fallbackText = File.ReadAllText(msgPath, Encoding.Default);
            return new ParsedEmailMessage
            {
                Subject = Path.GetFileNameWithoutExtension(msgPath),
                Body = CleanAsciiText(fallbackText)
            };
        }

        public static ParsedEmailMessage ParseEml(string emlPath)
        {
            var msg = new ParsedEmailMessage
            {
                Subject = Path.GetFileNameWithoutExtension(emlPath)
            };

            var lines = File.ReadAllLines(emlPath);
            bool inHeaders = true;
            var bodySb = new StringBuilder();

            foreach (var line in lines)
            {
                if (inHeaders)
                {
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        inHeaders = false;
                        continue;
                    }

                    if (line.StartsWith("Subject:", StringComparison.OrdinalIgnoreCase))
                    {
                        msg.Subject = line.Substring(8).Trim();
                    }
                    else if (line.StartsWith("From:", StringComparison.OrdinalIgnoreCase))
                    {
                        msg.From = line.Substring(5).Trim();
                    }
                    else if (line.StartsWith("To:", StringComparison.OrdinalIgnoreCase))
                    {
                        msg.To = line.Substring(3).Trim();
                    }
                    else if (line.StartsWith("Date:", StringComparison.OrdinalIgnoreCase))
                    {
                        if (DateTime.TryParse(line.Substring(5).Trim(), out var dt))
                            msg.Date = dt;
                    }
                }
                else
                {
                    bodySb.AppendLine(line);
                }
            }

            msg.Body = bodySb.ToString().Trim();
            return msg;
        }

        private static string CleanAsciiText(string raw)
        {
            var sb = new StringBuilder();
            foreach (char c in raw)
            {
                if (c >= 32 && c <= 126 || c == '\n' || c == '\r' || c == '\t')
                    sb.Append(c);
            }
            string text = sb.ToString();
            return text.Length > 2000 ? text.Substring(0, 2000) + "..." : text;
        }
    }
}
