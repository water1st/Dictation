using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Dictation.Presentation.Theme;

namespace Dictation.Tests.Presentation
{
    /// <summary>用单一变量样本验证布局诊断能指出违规控件及原因。</summary>
    public sealed class DesktopLayoutAuditTests
    {
        [Theory]
        [InlineData(ResolvedTheme.Light)]
        [InlineData(ResolvedTheme.Dark)]
        public Task Inspect_WrappedTextAndSeparateActionLevels_AcceptsLayout(ResolvedTheme theme)
        {
            return DesktopVisualFixture.RunAsync(theme, async window =>
            {
                var text = new TextBlock { Name = "Description", Text = new string('語', 80), TextWrapping = TextWrapping.Wrap };
                var actions = new StackPanel { Children = { Action("Save"), Action("Cancel") } };
                var tools = new StackPanel { Children = { Action("Tool", 180) } };
                var root = new StackPanel { Width = 240, Children = { text, actions, tools } };
                window.Content = root;
                await DesktopVisualFixture.SettleAsync(root);
                Assert.True(text.ActualHeight > text.FontSize * 2);
                Assert.Empty(DesktopLayoutAudit.Inspect(root, actions, tools));
            });
        }

        [Theory]
        [InlineData("Overflow", "ViewportWidth")]
        [InlineData("DefaultStyle", "模板")]
        [InlineData("MissingIcon", "图标")]
        [InlineData("UnequalWidth", "宽度")]
        [InlineData("UnequalHeight", "高度")]
        [InlineData("UnequalFont", "字号")]
        [InlineData("LostTheme", "CardBackgroundBrush")]
        [InlineData("ClippedText", "末尾")]
        [InlineData("Outside", "边界")]
        [InlineData("BlockedHit", "命中")]
        public Task Inspect_InvalidLayout_IdentifiesOffendingControl(string scenario, string reason)
        {
            return DesktopVisualFixture.RunAsync(ResolvedTheme.Dark, async window =>
            {
                var target = Action("Target");
                var actions = new StackPanel { Children = { Action("Reference"), target } };
                var root = new StackPanel { Name = "Sample", Width = 240, Children = { actions } };
                FrameworkElement offender = target;
                switch (scenario)
                {
                    case "Overflow":
                        offender = new ScrollViewer
                        {
                            Name = "HiddenScroll",
                            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                            Content = new Border { Width = 500, Height = 24 }
                        };
                        root.Children.Add(offender);
                        break;
                    case "DefaultStyle":
                        target.Style = null;
                        break;
                    case "MissingIcon":
                        target.Tag = null;
                        break;
                    case "UnequalWidth":
                        target.Width += 2;
                        break;
                    case "UnequalHeight":
                        target.Height += 2;
                        break;
                    case "UnequalFont":
                        target.FontSize += 2;
                        break;
                    case "LostTheme":
                        window.Resources.Remove("CardBackgroundBrush");
                        offender = root;
                        break;
                    case "ClippedText":
                        offender = new TextBlock { Name = "LongWord", Text = new string('W', 80), Height = 20, TextWrapping = TextWrapping.Wrap };
                        root.Children.Add(offender);
                        break;
                    case "Outside":
                        target.RenderTransform = new TranslateTransform(120, 0);
                        break;
                    case "BlockedHit":
                        target.IsHitTestVisible = false;
                        break;
                }
                window.Content = root;
                await DesktopVisualFixture.SettleAsync(root);
                var issues = DesktopLayoutAudit.Inspect(root, actions);
                TestContext.Current.TestOutputHelper?.WriteLine(string.Join(Environment.NewLine, issues));
                Assert.Contains(issues, issue => issue.Contains(offender.Name) && issue.Contains(reason));
            });
        }

        private static Button Action(string name, double width = 140)
        {
            var button = new Button { Name = name, Width = width, Height = 48, FontSize = 15, Content = "保存" };
            button.SetResourceReference(FrameworkElement.TagProperty, "SaveIconGeometry");
            return button;
        }
    }
}
