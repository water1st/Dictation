using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Dictation.Presentation.Controls;
using Dictation.Presentation.Theme;
using Dictation.Presentation.Views;

namespace Dictation.Tests.Presentation
{
    /// <summary>用应用实际合并的样式核对窄窗语言入口和同级操作。</summary>
    [Collection("DpiRendering")]
    public sealed class SharedLayoutTests
    {
        [Fact]
        public Task ActionGroup_MixedScriptLabel_PreservesSingleLineHeight()
        {
            return ReviewPlanPageTests.RunStaAsync(() =>
            {
                var group = new ActionGroup();
                var host = ScrollBarThemeTests.CreateHost(group);
                host.Width = 620;
                ThemePalette.Apply(host.Resources, ResolvedTheme.Light);
                foreach (var content in new[] { "操作", "English 保存", "移除" })
                {
                    group.Children.Add(new Button
                    {
                        Content = content,
                        Tag = host.FindResource("SaveIconGeometry"),
                        Style = (Style)host.FindResource("PrimaryActionButtonStyle")
                    });
                }
                ScrollBarThemeTests.Layout(host);
                Assert.All(group.Children.OfType<Button>(), button => Assert.Equal(40, button.ActualHeight));
                return Task.CompletedTask;
            });
        }

        [Fact]
        public Task TextBox_SingleLine_AppliesPaddingOnce()
        {
            return ReviewPlanPageTests.RunStaAsync(() =>
            {
                var input = new TextBox { Text = "書き取り English", VerticalAlignment = VerticalAlignment.Top };
                var host = ScrollBarThemeTests.CreateHost(input);
                ThemePalette.Apply(host.Resources, ResolvedTheme.Dark);
                ScrollBarThemeTests.Layout(host);
                var inset = input.Padding.Top + input.Padding.Bottom + input.BorderThickness.Top + input.BorderThickness.Bottom;
                Assert.InRange(input.ActualHeight - inset, 25, 27);
                return Task.CompletedTask;
            });
        }

        [Theory]
        [InlineData(1)]
        [InlineData(1.25)]
        [InlineData(1.5)]
        public Task LanguageCards_NarrowWindow_KeepBadgesInsideAndLastEntryReachable(double scale)
        {
            return ReviewPlanPageTests.RunStaAsync(() =>
            {
                var page = new HomePage();
                var host = ScrollBarThemeTests.CreateHost(page);
                ThemePalette.Apply(host.Resources, ResolvedTheme.Dark);
                VisualTreeHelper.SetRootDpi(host, new DpiScale(scale, scale));
                host.Width = 620;
                host.Height = 414;
                ScrollBarThemeTests.Layout(host);
                var buttons = FormControlThemeTests.Children<Button>(page).ToArray();
                Assert.Equal(2, buttons.Length);
                foreach (var button in buttons)
                {
                    var badge = Assert.Single(FormControlThemeTests.Children<LanguageBadge>(button));
                    var right = badge.TranslatePoint(new Point(badge.ActualWidth, 0), button).X;
                    Assert.InRange(right, badge.ActualWidth, button.ActualWidth + 1);
                }
                var viewer = Assert.Single(FormControlThemeTests.Children<ScrollViewer>(page));
                Assert.True(viewer.ExtentWidth <= viewer.ViewportWidth + 1);
                viewer.ScrollToBottom();
                ScrollBarThemeTests.Layout(host);
                Assert.InRange(buttons[1].TranslatePoint(new Point(0, buttons[1].ActualHeight), viewer).Y, 1, viewer.ViewportHeight + 1);
                return Task.CompletedTask;
            });
        }

        [Theory]
        [InlineData(typeof(McpSettingsPage), 2)]
        [InlineData(typeof(LearningPlanPage), 1)]
        [InlineData(typeof(ReviewPlanPage), 1)]
        [InlineData(typeof(KanaPlanPage), 1)]
        public Task FormActions_DefaultLayout_UseEqualButtonBounds(Type pageType, int groupCount)
        {
            return ReviewPlanPageTests.RunStaAsync(() =>
            {
                var page = (UserControl)Activator.CreateInstance(pageType)!;
                var host = ScrollBarThemeTests.CreateHost(page);
                ThemePalette.Apply(host.Resources, ResolvedTheme.Light);
                host.Width = 860;
                host.Height = 556;
                ScrollBarThemeTests.Layout(host);
                var groups = FormControlThemeTests.Children<ActionGroup>(page).ToArray();
                Assert.Equal(groupCount, groups.Length);
                foreach (var group in groups)
                {
                    var buttons = group.Children.OfType<Button>().ToArray();
                    Assert.True(buttons.Length >= 2);
                    Assert.All(buttons, button =>
                    {
                        Assert.InRange(button.ActualWidth, 124, group.ActualWidth);
                        Assert.Equal(buttons[0].ActualWidth, button.ActualWidth, 1);
                        Assert.Equal(40, button.ActualHeight, 1);
                        Assert.Equal(15, button.FontSize);
                    });
                }
                return Task.CompletedTask;
            });
        }
    }
}
