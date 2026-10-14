using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace StickyNotes__
{
    public static class SearchHighlightHelper
    {
        public static readonly DependencyProperty SourceTextProperty =
            DependencyProperty.RegisterAttached(
                "SourceText",
                typeof(string),
                typeof(SearchHighlightHelper),
                new PropertyMetadata(string.Empty, OnTextChanged));

        public static readonly DependencyProperty HighlightTextProperty =
            DependencyProperty.RegisterAttached(
                "HighlightText",
                typeof(string),
                typeof(SearchHighlightHelper),
                new PropertyMetadata(string.Empty, OnTextChanged));

        public static string GetSourceText(DependencyObject obj) => (string)obj.GetValue(SourceTextProperty);
        public static void SetSourceText(DependencyObject obj, string value) => obj.SetValue(SourceTextProperty, value);

        public static string GetHighlightText(DependencyObject obj) => (string)obj.GetValue(HighlightTextProperty);
        public static void SetHighlightText(DependencyObject obj, string value) => obj.SetValue(HighlightTextProperty, value);

        private static readonly Brush HighlightBackground = new SolidColorBrush(Color.FromArgb(140, 255, 193, 7)); // Amber glow
        private static readonly Brush HighlightForeground = Brushes.White;

        static SearchHighlightHelper()
        {
            HighlightBackground.Freeze();
        }

        private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not TextBlock textBlock) return;

            string source = GetSourceText(textBlock) ?? "";
            string query = GetHighlightText(textBlock) ?? "";

            textBlock.Inlines.Clear();

            if (string.IsNullOrEmpty(source))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(query))
            {
                textBlock.Text = source;
                return;
            }

            // Extract tokens (letters & digits)
            var tokens = Regex.Matches(query, @"[\w\d]+");
            if (tokens.Count == 0)
            {
                textBlock.Text = source;
                return;
            }

            var pattern = string.Join("|", System.Linq.Enumerable.Select(tokens, t => Regex.Escape(t.Value)));
            var regex = new Regex($"({pattern})", RegexOptions.IgnoreCase);

            int lastIndex = 0;
            foreach (Match match in regex.Matches(source))
            {
                if (match.Index > lastIndex)
                {
                    textBlock.Inlines.Add(new Run(source.Substring(lastIndex, match.Index - lastIndex)));
                }

                var matchRun = new Run(match.Value)
                {
                    FontWeight = FontWeights.Bold,
                    Background = HighlightBackground,
                    Foreground = HighlightForeground
                };
                textBlock.Inlines.Add(matchRun);

                lastIndex = match.Index + match.Length;
            }

            if (lastIndex < source.Length)
            {
                textBlock.Inlines.Add(new Run(source.Substring(lastIndex)));
            }
        }
    }
}
