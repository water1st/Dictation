using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Dictation.Presentation.Theme;
using Dictation.Presentation.Views;

namespace Dictation.Tests.Presentation
{
    /// <summary>验证全应用信息层级、同级控件文字和共享样式传播。</summary>
    public sealed class TypographyPageTests
    {
        [Theory]
        [InlineData(typeof(HomePage), "今天想练什么？", 40)]
        [InlineData(typeof(KanaPlanPage), "假名小练习", 30)]
        [InlineData(typeof(KanaSessionPage), "五十音听写", 30)]
        [InlineData(typeof(McpSettingsPage), "MCP 服务", 20)]
        [InlineData(typeof(SettingsPage), "外观与主题", 20)]
        [InlineData(typeof(TextImportPage), "词表内容", 20)]
        [InlineData(typeof(LearningPlanPage), "", 30)]
        [InlineData(typeof(ReviewPlanPage), "", 30)]
        [InlineData(typeof(ReviewLibraryPage), "", 30)]
        [InlineData(typeof(ImportInboxListPage), "待确认批次", 20)]
        [InlineData(typeof(ImportInboxDetailPage), "", 30)]
        [InlineData(typeof(LexiconLookupPage), "", 30)]
        [InlineData(typeof(WrongAnswerListPage), "", 30)]
        [InlineData(typeof(PracticeSessionPage), "", 30)]
        [InlineData(typeof(StatisticsPage), "", 30)]
        [InlineData(typeof(LanguageWorkspacePage), "今日任务", 30)]
        public Task Page_TextRoles_PreserveOriginalHeadingHierarchy(Type pageType, string title, double titleSize) => ReviewPlanPageTests.RunStaAsync(() =>
        {
            var page = (UserControl)Activator.CreateInstance(pageType)!;
            var host = FormControlThemeTests.CreateHost(page);
            FormControlThemeTests.Layout(host);
            Assert.Equal(15d, page.FontSize);
            if (page is LexiconLookupPage)
            {
                Assert.DoesNotContain(FormControlThemeTests.Children<TextBlock>(page), text =>
                    text.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding.Path?.Path == "WindowTitle");
            }
            else
            {
                var heading = Assert.Single(FormControlThemeTests.Children<TextBlock>(page), text =>
                    title.Length > 0
                        ? text.Text == title && text.TemplatedParent is not ContentPresenter
                        : text.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding.Path?.Path ==
                            (pageType == typeof(ImportInboxDetailPage) ? "SourceText" :
                                pageType == typeof(LanguageWorkspacePage) ? "CurrentLanguageLabel" : "WindowTitle"));
                Assert.Equal(titleSize, heading.FontSize);
                Assert.Equal(FontWeights.Bold, heading.FontWeight);
            }
            foreach (var button in FormControlThemeTests.Children<Button>(page))
            {
                if (button.Content is string label)
                {
                    var isLargeSettingsAction = pageType == typeof(SettingsPage)
                        && label is "批量导入" or "导入收件箱" or "学习计划" or "复习计划";
                    var expectedSize = isLargeSettingsAction ? 18d : label is "外观与主题" or "语言管理" or "计划审批" or "MCP 服务" ? 16d : 15d;
                    Assert.Equal(expectedSize, button.FontSize);
                    if (isLargeSettingsAction)
                    {
                        // 未选中的设置分区不会参与布局，单独渲染同一按钮样式以核验尺寸。
                        var preview = new Button { Content = label, Style = button.Style, Tag = button.Tag };
                        host.Children.Add(preview);
                        FormControlThemeTests.Layout(host);
                        Assert.True(preview.ActualHeight >= 80);
                        var icon = Assert.Single(FormControlThemeTests.Children<System.Windows.Shapes.Path>(preview), path => path.Data is not null);
                        Assert.Equal(expectedSize, Math.Max(icon.ActualWidth, icon.ActualHeight), 3);
                        host.Children.Remove(preview);
                    }
                }
            }
            return Task.CompletedTask;
        });

        [Theory]
        [InlineData(typeof(KanaPlanPage))]
        [InlineData(typeof(McpSettingsPage))]
        [InlineData(typeof(ReviewPlanPage))]
        public Task SharedControlSize_ChangesOnce_UpdatesPeerControlsWithoutFlatteningHeadings(Type pageType) => ReviewPlanPageTests.RunStaAsync(() =>
        {
            var page = (UserControl)Activator.CreateInstance(pageType)!;
            var host = FormControlThemeTests.CreateHost(page);
            FormControlThemeTests.Layout(host);
            host.Resources["ControlFontSize"] = 17d;
            host.Resources["ActionFontSize"] = 18d;
            FormControlThemeTests.Layout(host);
            Assert.Equal(15d, page.FontSize);
            var choices = FormControlThemeTests.Children<Control>(page)
                .Where(control => control is CheckBox or RadioButton).ToArray();
            Assert.NotEmpty(choices);
            Assert.All(choices, control => Assert.Equal(17d, control.FontSize));
            Assert.All(FormControlThemeTests.Children<Button>(page), button => Assert.Equal(18d, button.FontSize));
            return Task.CompletedTask;
        });

        [Theory]
        [InlineData(typeof(KanaPlanPage))]
        [InlineData(typeof(KanaSessionPage))]
        [InlineData(typeof(McpSettingsPage))]
        [InlineData(typeof(LearningPlanPage))]
        [InlineData(typeof(ReviewPlanPage))]
        [InlineData(typeof(ReviewLibraryPage))]
        [InlineData(typeof(PracticeSessionPage))]
        [InlineData(typeof(TextImportPage))]
        [InlineData(typeof(LexiconLookupPage))]
        [InlineData(typeof(WrongAnswerListPage))]
        [InlineData(typeof(StatisticsPage))]
        public Task Page_OrdinaryActions_ReuseSharedRoundedTemplate(Type pageType) => ReviewPlanPageTests.RunStaAsync(() =>
        {
            var page = (UserControl)Activator.CreateInstance(pageType)!;
            var host = FormControlThemeTests.CreateHost(page);
            FormControlThemeTests.Layout(host);
            var buttons = FormControlThemeTests.Children<Button>(page).ToArray();
            Assert.NotEmpty(buttons);
            foreach (var button in buttons)
            {
                button.ApplyTemplate();
                var border = FormControlThemeTests.Children<Border>(button).FirstOrDefault();
                Assert.NotNull(border);
                Assert.Equal(new CornerRadius(button.Name == "ClearQuery" ? 10 : 12), border.CornerRadius);
            }
            return Task.CompletedTask;
        });

        [Fact]
        public Task IconAction_FixedButtonSize_PreservesRoomForGlyph() => ReviewPlanPageTests.RunStaAsync(() =>
        {
            var icon = new Button { Width = 40, Height = 40, Content = "🔊" };
            var host = FormControlThemeTests.CreateHost(icon);
            icon.Style = (Style)host.Resources["IconActionButtonStyle"];
            FormControlThemeTests.Layout(host);
            var presenter = Assert.Single(FormControlThemeTests.Children<ContentPresenter>(icon));
            Assert.True(presenter.ActualWidth >= 24, $"图标可用宽度仅 {presenter.ActualWidth} DIP。");
            Assert.True(presenter.ActualHeight >= 24, $"图标可用高度仅 {presenter.ActualHeight} DIP。");
            return Task.CompletedTask;
        });

        [Fact]
        public Task ReviewPlan_GroupTemplate_UsesSharedListHeadingSize() => ReviewPlanPageTests.RunStaAsync(() =>
        {
            var page = new ReviewPlanPage();
            var host = FormControlThemeTests.CreateHost(page);
            FormControlThemeTests.Layout(host);
            var groups = Assert.Single(FormControlThemeTests.Children<ListBox>(page),
                list => list.GetBindingExpression(ItemsControl.ItemsSourceProperty)?.ParentBinding.Path?.Path == "Groups");
            var row = (FrameworkElement)groups.ItemTemplate.LoadContent();
            host.Children.Add(row);
            FormControlThemeTests.Layout(host);
            var heading = Assert.Single(FormControlThemeTests.Children<TextBlock>(row),
                text => text.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding.Path?.Path == "Details.HeadwordLabel");
            Assert.Equal(20d, heading.FontSize);
            return Task.CompletedTask;
        });

        [Fact]
        public Task Navigation_TextLevels_KeepLanguageEntriesLargerThanFeatureEntries() => ReviewPlanPageTests.RunStaAsync(() =>
        {
            var home = new HomePage();
            var workspace = new LanguageWorkspacePage();
            var host = FormControlThemeTests.CreateHost(home);
            host.Children.Add(workspace);
            FormControlThemeTests.Layout(host);
            var languageTitles = FormControlThemeTests.Children<TextBlock>(home)
                .Where(text => text.Text is "英语" or "日语").ToArray();
            Assert.Equal(2, languageTitles.Length);
            Assert.All(languageTitles, text =>
            {
                Assert.Equal(65d, text.FontSize);
                Assert.Equal(FontWeights.Bold, text.FontWeight);
            });
            var feature = Assert.Single(FormControlThemeTests.Children<TextBlock>(workspace), text => text.Text == "开始学习");
            Assert.Equal(28d, feature.FontSize);
            host.Resources["LanguageEntryTitleFontSize"] = 27d;
            FormControlThemeTests.Layout(host);
            Assert.All(languageTitles, text => Assert.Equal(27d, text.FontSize));
            Assert.Equal(28d, feature.FontSize);
            Assert.Equal(15d, home.FontSize);
            return Task.CompletedTask;
        });

        [Theory]
        [InlineData(typeof(KanaPlanPage))]
        [InlineData(typeof(LearningPlanPage))]
        [InlineData(typeof(ReviewPlanPage))]
        [InlineData(typeof(McpSettingsPage))]
        [InlineData(typeof(LexiconLookupPage))]
        [InlineData(typeof(ImportInboxListPage))]
        public Task Form_PeerControlTypes_UseOneReadableTextSize(Type pageType) => ReviewPlanPageTests.RunStaAsync(() =>
        {
            var page = (UserControl)Activator.CreateInstance(pageType)!;
            var host = FormControlThemeTests.CreateHost(page);
            FormControlThemeTests.Layout(host);
            var peers = FormControlThemeTests.Children<Control>(page)
                .Where(control => control is CheckBox or RadioButton or TextBox or ComboBox or Button)
                .Where(control => control.TemplatedParent is null).ToArray();
            Assert.NotEmpty(peers);
            Assert.All(peers, control =>
            {
                var expected = control is Button ? 15d : 16d;
                if (page is LexiconLookupPage && control is TextBox)
                {
                    expected = 17;
                }

                Assert.Equal(expected, control.FontSize);
            });
            return Task.CompletedTask;
        });

        [Theory]
        [InlineData(typeof(KanaSessionPage))]
        [InlineData(typeof(PracticeSessionPage))]
        public Task Practice_AnswerInput_IsLargerThanOrdinaryFormControls(Type pageType) => ReviewPlanPageTests.RunStaAsync(() =>
        {
            var page = (UserControl)Activator.CreateInstance(pageType)!;
            var host = FormControlThemeTests.CreateHost(page);
            FormControlThemeTests.Layout(host);
            var answer = Assert.Single(FormControlThemeTests.Children<TextBox>(page), input =>
                input.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path?.Path == "AnswerText");
            Assert.Equal(28d, answer.FontSize);
            var button = FormControlThemeTests.Children<Button>(page).First(action => action.Content is string label && label != "🔊");
            Assert.Equal(15d, button.FontSize);
            return Task.CompletedTask;
        });

        [Theory]
        [InlineData(typeof(TextImportPage), "SenseTemplate", "Headword", 18)]
        [InlineData(typeof(LexiconLookupPage), "LookupResultTemplate", "Headword", 18)]
        [InlineData(typeof(ImportInboxDetailPage), "MemberTemplate", "Headword", 32)]
        public Task ItemTemplate_HeadingAndSupportingText_PreserveDistinctRoles(Type pageType, string templateKey, string bindingPath, double headingSize) => ReviewPlanPageTests.RunStaAsync(() =>
        {
            var page = (UserControl)Activator.CreateInstance(pageType)!;
            var row = (FrameworkElement)((DataTemplate)page.Resources[templateKey]).LoadContent();
            var host = FormControlThemeTests.CreateHost(row);
            FormControlThemeTests.Layout(host);
            var heading = Assert.Single(FormControlThemeTests.Children<TextBlock>(row), text =>
                text.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding.Path?.Path == bindingPath);
            Assert.Equal(headingSize, heading.FontSize);
            Assert.Equal(pageType == typeof(ImportInboxDetailPage) ? FontWeights.Bold : FontWeights.SemiBold, heading.FontWeight);
            Assert.Contains(FormControlThemeTests.Children<TextBlock>(row), text => text.FontSize < heading.FontSize);
            return Task.CompletedTask;
        });

        [Fact]
        public Task BodyRole_ChangesOnce_UpdatesDescriptionsAndEmphasisWithoutChangingNavigation() => ReviewPlanPageTests.RunStaAsync(() =>
        {
            var page = new LanguageWorkspacePage();
            var host = FormControlThemeTests.CreateHost(page);
            FormControlThemeTests.Layout(host);
            host.Resources["BodyFontSize"] = 16d;
            FormControlThemeTests.Layout(host);
            var description = Assert.Single(FormControlThemeTests.Children<TextBlock>(page), text => text.Text == "今日已学");
            var progress = (TextBlock)page.FindName("LearningProgressText");
            Assert.Equal(16d, description.FontSize);
            Assert.Equal(16d, progress.FontSize);
            Assert.Equal(FontWeights.Normal, description.FontWeight);
            Assert.Equal(FontWeights.SemiBold, progress.FontWeight);
            Assert.Equal(28d, Assert.Single(FormControlThemeTests.Children<TextBlock>(page), text => text.Text == "开始学习").FontSize);
            return Task.CompletedTask;
        });

        [Theory]
        [InlineData(typeof(LearningPlanPage), "LearningGroupTemplate", "PrimaryMember.Headword")]
        [InlineData(typeof(LexiconLookupPage), "LookupResultTemplate", "Headword")]
        public Task ListTemplate_DarkTheme_UsesReadableSharedHeadingColor(Type pageType, string templateKey, string bindingPath) => ReviewPlanPageTests.RunStaAsync(() =>
        {
            var page = (UserControl)Activator.CreateInstance(pageType)!;
            var list = new ListBox
            {
                ItemTemplate = (DataTemplate)page.Resources[templateKey],
                ItemsSource = new[] { new { Headword = "勉強する", PrimaryMember = new { Headword = "勉強する" } } }
            };
            var host = FormControlThemeTests.CreateHost(list);
            ThemePalette.Apply(host.Resources, ResolvedTheme.Dark);
            FormControlThemeTests.Layout(host);
            var heading = Assert.Single(FormControlThemeTests.Children<TextBlock>(list), text =>
                text.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding.Path?.Path == bindingPath);
            Assert.Equal(((SolidColorBrush)host.Resources["ForegroundBrush"]).Color, ((SolidColorBrush)heading.Foreground).Color);
            return Task.CompletedTask;
        });
    }
}
