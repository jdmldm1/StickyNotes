using System.Windows;

namespace StickyNotes__
{
    /// <summary>
    /// Attached properties the global Button template (App.xaml) binds to, so individual buttons can
    /// change their corner radius. A <c>Style TargetType="Border"</c> in Button.Resources cannot do this:
    /// the template sets CornerRadius directly, which outranks an implicit style.
    /// </summary>
    public static class ButtonAssist
    {
        public static readonly DependencyProperty CornerRadiusProperty =
            DependencyProperty.RegisterAttached(
                "CornerRadius", typeof(CornerRadius), typeof(ButtonAssist),
                new FrameworkPropertyMetadata(new CornerRadius(6)));

        public static CornerRadius GetCornerRadius(DependencyObject obj) => (CornerRadius)obj.GetValue(CornerRadiusProperty);
        public static void SetCornerRadius(DependencyObject obj, CornerRadius value) => obj.SetValue(CornerRadiusProperty, value);
    }
}
