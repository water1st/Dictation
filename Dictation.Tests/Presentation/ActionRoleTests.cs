using System.Windows;
using System.Windows.Controls;
using Dictation.Presentation.Theme;

namespace Dictation.Tests.Presentation
{
    /// <summary>核对菜单、大操作、图标键和下拉选中标记。</summary>
    public sealed class ActionRoleTests
    {
        [Theory]
        [InlineData("LargeActionButtonStyle", 48, 17, 20)]
        [InlineData("MenuActionButtonStyle", 46, 16, 20)]
        [InlineData("IconActionButtonStyle", 36, 18, 18)]
        public Task ActionRole_ThemedButton_UsesDedicatedIconSize(string style, double height, double font, double iconSize)
        {
            return ReviewPlanPageTests.RunStaAsync(() =>
            {
                var button = new Button { ToolTip = "保存", VerticalAlignment = VerticalAlignment.Center };
                var host = ScrollBarThemeTests.CreateHost(button);
                button.Style = (Style)host.Resources[style];
                button.Tag = host.Resources["SaveIconGeometry"];
                if (style != "IconActionButtonStyle")
                {
                    button.Content = "保存";
                }
                foreach (var theme in new[] { ResolvedTheme.Light, ResolvedTheme.Dark })
                {
                    ThemePalette.Apply(host.Resources, theme);
                    ScrollBarThemeTests.Layout(host);
                    Assert.Equal(height, button.ActualHeight);
                    Assert.Equal(font, button.FontSize);
                    var icon = Assert.Single(FormControlThemeTests.Children<System.Windows.Shapes.Path>(button));
                    Assert.Same(button.Foreground, icon.Stroke);
                    Assert.Equal(iconSize, icon.ActualWidth);
                    Assert.Equal(iconSize, icon.ActualHeight);
                    if (button.Content is null)
                    {
                        Assert.Equal(36, button.ActualWidth);
                        Assert.Equal("保存", System.Windows.Automation.AutomationProperties.GetName(button));
                        Assert.Equal(new CornerRadius(10), FormControlThemeTests.Children<Border>(button).First().CornerRadius);
                        Assert.Equal(18, icon.TranslatePoint(new Point(9, 9), button).X, 1);
                    }
                }
                return Task.CompletedTask;
            });
        }

        [Fact]
        public Task ComboBoxItem_Selection_ShowsMarkAlongsideThemedBackground()
        {
            return ReviewPlanPageTests.RunStaAsync(() =>
            {
                var item = new ComboBoxItem { Content = "選択肢" };
                var host = ScrollBarThemeTests.CreateHost(item);
                ThemePalette.Apply(host.Resources, ResolvedTheme.Light);
                ScrollBarThemeTests.Layout(host);
                var mark = Assert.IsType<System.Windows.Shapes.Path>(item.Template.FindName("SelectionMark", item));
                Assert.Equal(Visibility.Hidden, mark.Visibility);
                item.IsSelected = true;
                Assert.Equal(Visibility.Visible, mark.Visibility);
                ThemePalette.Apply(host.Resources, ResolvedTheme.Dark);
                Assert.Same(host.Resources["AccentBrush"], mark.Stroke);
                return Task.CompletedTask;
            });
        }
    }
}
