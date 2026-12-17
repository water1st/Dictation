using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Dictation.Presentation.Views
{
    /// <summary>保留原进度文案和无障碍文本，分别强调完成数和目标数。</summary>
    internal static class ProgressLabel
    {
        public static readonly DependencyProperty ValueProperty = DependencyProperty.RegisterAttached(
            "Value", typeof(string), typeof(ProgressLabel), new PropertyMetadata(null, UpdateText));

        public static string? GetValue(DependencyObject element) => (string?)element.GetValue(ValueProperty);
        public static void SetValue(DependencyObject element, string? value) => element.SetValue(ValueProperty, value);

        private static void UpdateText(DependencyObject element, DependencyPropertyChangedEventArgs args)
        {
            var text = (TextBlock)element;
            var label = args.NewValue as string ?? string.Empty;
            var start = label.IndexOf(' ') + 1;
            var slash = label.IndexOf('/');
            if (start == 0 || slash <= start)
            {
                text.Text = label;
                return;
            }
            text.Inlines.Clear();
            text.Inlines.Add(new Run(label[..start]) { FontSize = 14 });
            text.Inlines.Add(new Run(label[start..slash]) { FontSize = 21, FontWeight = FontWeights.Bold });
            text.Inlines.Add(new Run(label[slash..]) { FontSize = 16 });
        }
    }
}
