using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Dictation.Core.Configuration;
using Dictation.Presentation;
using Dictation.Presentation.Navigation;
using Dictation.Presentation.Shell;
using Dictation.Presentation.Theme;
using Dictation.Presentation.ViewModels;
using Dictation.Presentation.Views;
using Dictation.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Dictation.Tests.Presentation
{
    /// <summary>在实际 WPF 视口内验证首页、工作页和设置宿主。</summary>
    public sealed class DesktopLayoutTests
    {
        [Theory]
        [InlineData(ResolvedTheme.Light)]
        [InlineData(ResolvedTheme.Dark)]
        public Task Home_FixedViewport_ShowsOnlyLanguageEntriesWithoutScrolling(ResolvedTheme theme) => ReviewPlanPageTests.RunStaAsync(async () =>
        {
            using var directory = new TemporaryDirectory();
            using var provider = await WorkspaceSettingsNavigationTests.CreateProviderAsync(directory.Path);
            var root = provider.GetRequiredService<LandingViewModel>();
            var page = new HomePage { DataContext = root };
            Arrange(page, theme);
            var buttons = Children<Button>(page).ToArray();
            Assert.Equal(2, buttons.Length);
            Assert.Contains(buttons, b => ReferenceEquals(b.Command, root.SelectJapaneseCommand));
            Assert.Contains(buttons, b => ReferenceEquals(b.Command, root.SelectEnglishCommand));
            Assert.Empty(Children<ScrollViewer>(page));
            Assert.Equal(2, Children<LanguageBadge>(page).Count());
            Assert.All(Children<LanguageBadge>(page), badge => Assert.Equal(104, badge.ActualWidth));
            Assert.All(buttons, button => Assert.Equal(220, button.ActualHeight));
        });

        [Theory]
        [InlineData(LearningLanguage.Japanese)]
        [InlineData(LearningLanguage.English)]
        public Task Workspace_ActionsAndProgress_KeepsSettingsEntrySeparate(LearningLanguage language) => ReviewPlanPageTests.RunStaAsync(async () =>
        {
            using var directory = new TemporaryDirectory();
            using var provider = await WorkspaceSettingsNavigationTests.CreateProviderAsync(directory.Path);
            var home = provider.GetRequiredService<HomeViewModel>();
            await home.SelectLanguageAsync(language, TestContext.Current.CancellationToken);
            var page = new LanguageWorkspacePage { DataContext = home };
            Arrange(page, ResolvedTheme.Dark);
            var buttons = Children<Button>(page).ToArray();
            Assert.Contains(buttons, b => ReferenceEquals(b.Command, home.OpenLearningCommand));
            Assert.Contains(buttons, b => ReferenceEquals(b.Command, home.OpenReviewSessionCommand));
            Assert.Contains(buttons, b => ReferenceEquals(b.Command, home.OpenReviewLibraryCommand));
            Assert.Contains(buttons, b => ReferenceEquals(b.Command, home.OpenWrongAnswersCommand));
            Assert.Contains(buttons, b => ReferenceEquals(b.Command, home.OpenLexiconLookupCommand));
            Assert.Contains(buttons, b => ReferenceEquals(b.Command, home.OpenTextImportCommand));
            Assert.Contains(buttons, b => ReferenceEquals(b.Command, home.OpenImportInboxCommand));
            foreach (var (action, plan) in new[] { (home.OpenLearningCommand, home.OpenLearningPlanCommand),
                (home.OpenReviewSessionCommand, home.OpenReviewPlanCommand) })
            {
                var main = Assert.Single(buttons, b => ReferenceEquals(b.Command, action));
                var footer = Assert.Single(buttons, b => ReferenceEquals(b.Command, plan));
                Assert.True(main.TranslatePoint(new Point(0, main.ActualHeight), page).Y <= footer.TranslatePoint(new Point(), page).Y);
                Assert.Equal(main.ActualWidth, footer.ActualWidth, 1);
                foreach (var button in new[] { main, footer })
                {
                    var center = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), page);
                    var hit = Assert.IsAssignableFrom<DependencyObject>(VisualTreeHelper.HitTest(page, center)?.VisualHit);
                    Assert.True(hit == button || button.IsAncestorOf(hit));
                }
            }
            Assert.Equal(home.LearningProgressLabel, Assert.IsType<TextBlock>(page.FindName("LearningProgressText")).Text);
            Assert.Equal(home.ReviewProgressLabel, Assert.IsType<TextBlock>(page.FindName("ReviewDailyProgress")).Text);
            var kana = Assert.Single(buttons, b => ReferenceEquals(b.Command, home.OpenKanaCommand));
            Assert.Equal(language == LearningLanguage.Japanese ? Visibility.Visible : Visibility.Collapsed, kana.Visibility);
        });

        [Fact]
        public Task Settings_SwitchSections_UsesSingleRightScrollAndExplicitTargetLanguage() => ReviewPlanPageTests.RunStaAsync(async () =>
        {
            using var directory = new TemporaryDirectory();
            using var provider = await WorkspaceSettingsNavigationTests.CreateProviderAsync(directory.Path);
            using var scope = provider.CreateScope();
            var settings = scope.ServiceProvider.GetRequiredService<SettingsViewModel>();
            Assert.Same(scope.ServiceProvider.GetRequiredService<McpSettingsViewModel>(), settings.Mcp);
            var page = new SettingsPage { DataContext = settings };
            Arrange(page, ResolvedTheme.Light);
            await settings.SelectSectionAsync(SettingsSection.Mcp, TestContext.Current.CancellationToken);
            Arrange(page, ResolvedTheme.Light);
            Assert.Single(Children<ScrollViewer>(page), s => s.TemplatedParent is not TextBox);
            Assert.Same(settings.Mcp, Assert.Single(Children<McpSettingsPage>(page)).DataContext);
            await settings.SelectSectionAsync(SettingsSection.Import, TestContext.Current.CancellationToken);
            await settings.SelectTargetLanguageAsync(LearningLanguage.English);
            Arrange(page, ResolvedTheme.Light);
            var import = Assert.Single(Children<Button>(page), b => ReferenceEquals(b.Command, settings.OpenTextImportCommand));
            Assert.True(import.ActualWidth > 0);
            Assert.Contains(Children<Button>(page), b => b.Command == settings.OpenLearningPlanCommand && b.ActualWidth > 0);
            Assert.Contains(Children<Button>(page), b => Equals(b.Content, "计划审批"));
            Assert.InRange(Assert.IsType<Border>(page.FindName("Sidebar")).TranslatePoint(new Point(), page).X, 15, 17);
            Assert.Contains(Children<TextBlock>(page), t => t.Text.Contains("目标语言"));
        });

        [Theory]
        [InlineData(1024, 720, 1.0)]
        [InlineData(860, 620, 1.25)]
        [InlineData(840, 600, 1.5)]
        [InlineData(690, 540, 1.0)]
        [InlineData(570, 460, 1.5)]
        public Task Navigation_ViewportChanges_ReflowsMenuAndTools(int width, int height, double scale) =>
            ReviewPlanPageTests.RunStaAsync(async () =>
        {
            using var directory = new TemporaryDirectory();
            using var provider = await WorkspaceSettingsNavigationTests.CreateProviderAsync(directory.Path);
            using var scope = provider.CreateScope();
            var settings = scope.ServiceProvider.GetRequiredService<SettingsViewModel>();
            var page = new SettingsPage { DataContext = settings };
            var workspace = new LanguageWorkspacePage { DataContext = settings.Home };
            var host = ScrollBarThemeTests.CreateHost(page);
            host.Width = width;
            host.Height = height - 62;
            VisualTreeHelper.SetRootDpi(host, new DpiScale(scale, scale));
            foreach (var theme in new[] { ResolvedTheme.Light, ResolvedTheme.Dark })
            {
                ThemePalette.Apply(host.Resources, theme);
                ScrollBarThemeTests.Layout(host);
                var sidebar = Assert.IsType<Border>(page.FindName("Sidebar"));
                var menu = Assert.IsType<System.Windows.Controls.Primitives.UniformGrid>(sidebar.Child);
                Assert.Equal(width <= 690 ? 2 : 1, menu.Columns);
                Assert.Equal(4, menu.Children.Count);
                if (width > 690) Assert.InRange(Math.Abs(sidebar.ActualWidth - (width <= 840 ? 158 : 176)), 0, 1);
                await settings.SelectSectionAsync(SettingsSection.LearningReview, TestContext.Current.CancellationToken);
                ScrollBarThemeTests.Layout(host);
                var approvals = Assert.Single(Children<PendingPlanChangesPage>(page));
                Assert.True(approvals.ActualWidth > 0);
                Assert.True(Assert.IsType<PendingPlanChangesViewModel>(approvals.DataContext).HasNoRequests);
                Assert.False(settings.Mcp.Enabled);
            }
            var toolsHost = ScrollBarThemeTests.CreateHost(workspace);
            toolsHost.Width = width;
            toolsHost.Height = height - 62;
            VisualTreeHelper.SetRootDpi(toolsHost, new DpiScale(scale, scale));
            foreach (var language in new[] { LearningLanguage.Japanese, LearningLanguage.English })
            {
                await settings.Home.SelectLanguageAsync(language, TestContext.Current.CancellationToken);
                ScrollBarThemeTests.Layout(toolsHost);
                var practice = Assert.IsType<System.Windows.Controls.Primitives.UniformGrid>(workspace.FindName("PracticeTools"));
                var viewer = Assert.Single(Children<ScrollViewer>(workspace));
                Assert.True(viewer.ExtentWidth <= viewer.ViewportWidth + 1);
                if (width <= 570) Assert.Equal(1, practice.Columns);
                if (width >= 860) Assert.True(practice.TranslatePoint(new Point(0, practice.ActualHeight), viewer).Y <= viewer.ViewportHeight + 1);
                viewer.ScrollToBottom();
                ScrollBarThemeTests.Layout(toolsHost);
                Assert.InRange(practice.TranslatePoint(new Point(0, practice.ActualHeight), viewer).Y, 1, viewer.ViewportHeight + 1);
            }
        });

        [Fact]
        public async Task ShellNavigation_BackDisabledDuringTransition_VisibilityFollowsPageHierarchy()
        {
            using var directory = new TemporaryDirectory();
            using var provider = await WorkspaceSettingsNavigationTests.CreateProviderAsync(directory.Path);
            var nav = provider.GetRequiredService<NavigationService>();
            var root = provider.GetRequiredService<LandingViewModel>();
            var shell = provider.GetRequiredService<ShellViewModel>();
            var changes = new List<string?>();
            shell.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
            nav.InitializeHome(root);
            Assert.False(shell.IsBackButtonVisible);
            Assert.True(shell.IsSettingsButtonVisible);
            await root.SelectLanguageAsync(LearningLanguage.Japanese, TestContext.Current.CancellationToken);
            Assert.True(shell.IsBackButtonVisible);
            Assert.False(shell.CanGoBack);
            Assert.True(shell.IsSettingsButtonVisible);
            nav.CompleteTransition();
            await nav.OpenSettingsAsync(TestContext.Current.CancellationToken);
            Assert.True(shell.IsBackButtonVisible);
            Assert.True(shell.IsSettingsButtonVisible);
            Assert.Contains(nameof(ShellViewModel.IsBackButtonVisible), changes);
            Assert.Contains(nameof(ShellViewModel.IsSettingsButtonVisible), changes);
        }

        [Fact]
        public Task WindowTransition_OutgoingAndIncomingPages_BlockClicksDuringAnimation() => ReviewPlanPageTests.RunStaAsync(async () =>
        {
            using var directory = new TemporaryDirectory();
            using var provider = await WorkspaceSettingsNavigationTests.CreateProviderAsync(directory.Path);
            var nav = provider.GetRequiredService<NavigationService>();
            var root = provider.GetRequiredService<LandingViewModel>();
            nav.InitializeHome(root);
            var window = provider.GetRequiredService<HomeWindow>();
            try
            {
                await root.SelectLanguageAsync(LearningLanguage.Japanese, TestContext.Current.CancellationToken);
                Assert.False(Assert.IsAssignableFrom<ContentControl>(window.FindName("PreviousPagePresenter")).IsHitTestVisible);
                Assert.False(Assert.IsAssignableFrom<ContentControl>(window.FindName("CurrentPagePresenter")).IsHitTestVisible);
            }
            finally { window.Close(); }
        });

        private static void Arrange(FrameworkElement page, ResolvedTheme theme)
        {
            ThemePalette.Apply(page.Resources, theme);
            page.Measure(new Size(860, 560));
            page.Arrange(new Rect(0, 0, 860, 560));
            page.UpdateLayout();
            Export(page, theme);
        }

        [Theory]
        [InlineData(ResolvedTheme.Light)]
        [InlineData(ResolvedTheme.Dark)]
        public Task WindowLayout_FixedSizeAndTheme_RendersTitleBarAndRootContent(ResolvedTheme theme) => ReviewPlanPageTests.RunStaAsync(async () =>
        {
            using var directory = new TemporaryDirectory();
            using var provider = await WorkspaceSettingsNavigationTests.CreateProviderAsync(directory.Path);
            var nav = provider.GetRequiredService<NavigationService>();
            var root = provider.GetRequiredService<LandingViewModel>();
            nav.InitializeHome(root);
            var window = provider.GetRequiredService<HomeWindow>();
            try
            {
                Assert.Equal(1024, window.Width);
                Assert.Equal(720, window.Height);
                Assert.Equal(ResizeMode.NoResize, window.ResizeMode);
                Assert.Equal(WindowStyle.None, window.WindowStyle);
                Assert.Equal(new Thickness(0), WindowChrome.GetWindowChrome(window).ResizeBorderThickness);
                Assert.IsAssignableFrom<ContentControl>(window.FindName("CurrentPagePresenter")).Content = new HomePage { DataContext = root };
                var content = Assert.IsAssignableFrom<FrameworkElement>(window.Content);
                ThemePalette.Apply(window.Resources, theme);
                content.Measure(new Size(860, 620)); content.Arrange(new Rect(0, 0, 860, 620)); content.UpdateLayout();
                Assert.Equal(Visibility.Collapsed, Assert.IsType<Button>(window.FindName("BackButton")).Visibility);
                Assert.Equal(Visibility.Visible, Assert.IsType<Button>(window.FindName("SettingsButton")).Visibility);
                Assert.Contains(Children<Button>(content), b => AutomationProperties.GetName(b) == "最小化");
                Export(content, theme, "window");
            }
            finally { window.Close(); }
        });

        private static void Export(FrameworkElement page, ResolvedTheme theme, string? name = null)
        {
            var output = Environment.GetEnvironmentVariable("DICTATION_SCREENSHOT_DIRECTORY");
            if (string.IsNullOrWhiteSpace(output)) return;
            Directory.CreateDirectory(output);
            name ??= page.GetType().Name + (page.DataContext switch
            {
                HomeViewModel home => "-" + home.SelectedLanguage,
                SettingsViewModel settings => "-" + settings.SelectedSection,
                _ => string.Empty
            });
            var bitmap = new RenderTargetBitmap((int)page.ActualWidth, (int)page.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            var background = new DrawingVisual();
            using (var drawing = background.RenderOpen())
                drawing.DrawRectangle((Brush)page.FindResource("WindowBackgroundBrush"), null, new Rect(0, 0, page.ActualWidth, page.ActualHeight));
            bitmap.Render(background);
            bitmap.Render(page);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(output, $"after-{name}-{theme}.png"));
            encoder.Save(stream);
        }

        private static IEnumerable<T> Children<T>(DependencyObject root) where T : DependencyObject
        {
            if (root is T item) yield return item;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var child in Children<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
        }
    }
}
