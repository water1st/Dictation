using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IconPath = System.Windows.Shapes.Path;
using static Dictation.Tests.Presentation.FormControlThemeTests;

namespace Dictation.Tests.Presentation
{
    /// <summary>检查可见内容及调用方按操作层级划分的按钮组。</summary>
    internal static class DesktopLayoutAudit
    {
        private const double Tolerance = 1;

        internal static List<string> Inspect(FrameworkElement root, params Panel[] groups)
        {
            var issues = new List<string>();
            string[] brushKeys =
            [
                "WindowBackgroundBrush", "CardBackgroundBrush", "ForegroundBrush", "SecondaryForegroundBrush",
                "BorderBrush", "AccentBrush", "AccentForegroundBrush", "AccentSoftBrush", "ErrorBrush",
                "ControlBorderBrush", "ControlHoverBrush", "ControlPressedBrush", "PrimaryActionBrush",
                "PrimaryActionHoverBrush", "PrimaryActionPressedBrush"
            ];
            foreach (var key in brushKeys)
            {
                if (root.TryFindResource(key) is not SolidColorBrush)
                {
                    issues.Add($"{Identify(root)} 缺少主题资源 {key}");
                }
            }

            foreach (var element in Children<FrameworkElement>(root).Where(e => e.IsVisible))
            {
                var bounds = element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
                if (bounds.Left < -Tolerance || bounds.Right > root.ActualWidth + Tolerance)
                {
                    issues.Add($"{Identify(element)} 超出水平边界 {bounds}，容器宽 {root.ActualWidth}");
                }
                if (element is ScrollViewer viewer && viewer.ExtentWidth > viewer.ViewportWidth + Tolerance)
                {
                    issues.Add($"{Identify(viewer)} ExtentWidth {viewer.ExtentWidth} 超过 ViewportWidth {viewer.ViewportWidth}");
                }
                if (element is TextBlock text && !string.IsNullOrEmpty(text.Text))
                {
                    var required = MeasureFullText(text);
                    var visible = new Rect(text.RenderSize);
                    if (VisualTreeHelper.GetClip(text) is Geometry clip)
                    {
                        visible.Intersect(clip.Bounds);
                    }
                    if (required.Height > visible.Height + Tolerance || required.Width > visible.Width + Tolerance)
                    {
                        issues.Add($"{Identify(text)} 文字末尾不可达，完整内容需 {required}，可见 {visible}");
                    }
                }
            }

            foreach (var group in groups)
            {
                Button? reference = null;
                IconPath? referenceIcon = null;
                foreach (var button in Children<Button>(group).Where(b => b.IsVisible))
                {
                    reference ??= button;
                    Compare(issues, button, reference, "宽度", button.ActualWidth, reference.ActualWidth);
                    Compare(issues, button, reference, "高度", button.ActualHeight, reference.ActualHeight);
                    Compare(issues, button, reference, "字号", button.FontSize, reference.FontSize);
                    if (DependencyPropertyHelper.GetValueSource(button, Control.TemplateProperty).BaseValueSource
                        is BaseValueSource.DefaultStyle or BaseValueSource.Default or BaseValueSource.DefaultStyleTrigger)
                    {
                        issues.Add($"{Identify(button)} 使用系统默认模板");
                    }
                    var icon = Children<IconPath>(button).FirstOrDefault(p => p.IsVisible && p.Opacity > 0
                        && p.Data != null && !p.Data.IsEmpty() && p.ActualWidth > 0 && p.ActualHeight > 0
                        && (p.Stroke != null || p.Fill != null));
                    if (icon == null)
                    {
                        issues.Add($"{Identify(button)} 缺少可见矢量图标");
                    }
                    else
                    {
                        referenceIcon ??= icon;
                        Compare(issues, button, reference, "图标宽度", icon.ActualWidth, referenceIcon.ActualWidth);
                        Compare(issues, button, reference, "图标高度", icon.ActualHeight, referenceIcon.ActualHeight);
                    }
                    var center = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), root);
                    if (button.IsEnabled && !HitsButton(root, center, button))
                    {
                        issues.Add($"{Identify(button)} 中心 {center} 无法命中");
                    }
                }
            }
            return issues;
        }

        private static Size MeasureFullText(TextBlock text)
        {
            // 独立测量完整文本，避免原控件的固定高度和省略号掩盖被裁切的行。
            var probe = new TextBlock
            {
                Text = text.Text,
                FontFamily = text.FontFamily,
                FontSize = text.FontSize,
                FontStyle = text.FontStyle,
                FontStretch = text.FontStretch,
                FontWeight = text.FontWeight,
                LineHeight = text.LineHeight,
                LineStackingStrategy = text.LineStackingStrategy,
                TextWrapping = text.TextWrapping,
                Padding = text.Padding,
                Language = text.Language
            };
            VisualTreeHelper.SetRootDpi(probe, VisualTreeHelper.GetDpi(text));
            TextOptions.SetTextFormattingMode(probe, TextOptions.GetTextFormattingMode(text));
            var width = text.TextWrapping == TextWrapping.NoWrap ? double.PositiveInfinity : text.ActualWidth;
            probe.Measure(new Size(width, double.PositiveInfinity));
            return probe.DesiredSize;
        }

        private static bool HitsButton(FrameworkElement root, Point point, Button button)
        {
            // 文字命中可能返回行内 Run，先沿内容树找到承载它的可视元素。
            var hit = root.InputHitTest(point) as DependencyObject;
            while (hit is FrameworkContentElement content)
            {
                hit = content.Parent;
            }
            return hit is Visual visual && (visual == button || button.IsAncestorOf(visual));
        }

        private static void Compare(List<string> issues, Button button, Button reference, string property, double value, double expected)
        {
            if (Math.Abs(value - expected) > Tolerance)
            {
                issues.Add($"{Identify(button)} {property} {value} 与 {Identify(reference)} 的 {expected} 不一致");
            }
        }

        private static string Identify(FrameworkElement element)
        {
            if (element.Name.Length > 0)
            {
                return element.Name;
            }
            return element switch
            {
                Button button => $"按钮「{button.Content}」",
                TextBlock text => $"文本「{text.Text[..Math.Min(24, text.Text.Length)]}」",
                _ => $"{element.GetType().Name} {VisualTreeHelper.GetOffset(element)}"
            };
        }
    }
}
