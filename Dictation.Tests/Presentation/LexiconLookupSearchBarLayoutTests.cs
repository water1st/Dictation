using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Dictation.Core.Configuration;
using Dictation.Presentation;
using Dictation.Presentation.Navigation;
using Dictation.Presentation.Theme;
using Dictation.Presentation.ViewModels;
using Dictation.Presentation.Views;
using Dictation.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Dictation.Tests.Presentation
{
    /// <summary>使用完整应用资源验证查词搜索行的尺寸、字号和可用宽度。</summary>
    [Collection("DpiRendering")]
    public sealed class LexiconLookupSearchBarLayoutTests
    {
        public static IEnumerable<object[]> RenderingCases()
        {
            foreach (var language in new[] { LearningLanguage.Japanese, LearningLanguage.English })
            foreach (var theme in new[] { ResolvedTheme.Light, ResolvedTheme.Dark })
            foreach (var scale in new[] { 1d, 1.25d, 1.5d, 2d })
            foreach (var width in new[] { 620d, 860d, 1024d })
            {
                yield return new object[] { language, theme, scale, width };
            }
        }

        [Theory]
        [MemberData(nameof(RenderingCases))]
        public Task SearchBar_FullResourcesUsesAvailableWidthAndMatchesControlSizes(
            LearningLanguage language, ResolvedTheme theme, double scale, double width)
        {
            return ReviewPlanPageTests.RunStaAsync(async () =>
            {
                using var directory = new TemporaryDirectory();
                using var provider = await WorkspaceSettingsNavigationTests.CreateProviderAsync(directory.Path);
                var navigation = provider.GetRequiredService<NavigationService>();
                var landing = provider.GetRequiredService<LandingViewModel>();
                navigation.InitializeHome(landing);
                await landing.SelectLanguageAsync(language, TestContext.Current.CancellationToken);
                navigation.CompleteTransition();
                await navigation.OpenLexiconLookupAsync(language, TestContext.Current.CancellationToken);
                navigation.CompleteTransition();
                var viewModel = Assert.IsType<LexiconLookupViewModel>(navigation.CurrentPage);
                var page = new LexiconLookupPage { DataContext = viewModel };
                var window = provider.GetRequiredService<HomeWindow>();
                var resourceHost = ScrollBarThemeTests.CreateHost(new Border());
                foreach (var dictionary in resourceHost.Resources.MergedDictionaries)
                {
                    window.Resources.MergedDictionaries.Add(dictionary);
                }
                window.Width = width;
                window.Height = width == 1024 ? 720 : 620;
                window.ShowActivated = false;
                ThemePalette.Apply(window.Resources, theme);
                ((ContentControl)window.FindName("CurrentPagePresenter")).Content = page;
                try
                {
                    window.Show();
                    VisualTreeHelper.SetRootDpi(window, new DpiScale(scale, scale));
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    window.UpdateLayout();
                    var query = Descendants<TextBox>(page).Single();
                    Assert.Empty(Descendants<ComboBox>(page));
                    query.Text = language == LearningLanguage.Japanese ? "食べます" : "went";
                    Assert.Equal(query.Text, viewModel.Query);
                    await viewModel.SearchAsync(TestContext.Current.CancellationToken);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    window.UpdateLayout();
                    Assert.NotEmpty(viewModel.Results);
                    Export(window, $"{language}-{theme}-{scale:0.00}-w{width:0}", scale);
                    var inbox = Descendants<Button>(page).Single(button => Equals(button.Content, "导入收件箱"));
                    var stage = Descendants<Button>(page).Single(button => button.Command == viewModel.StageSelectedCommand);
                    Assert.Equal(17, query.FontSize);
                    Assert.Equal(15, inbox.FontSize);
                    var field = Ancestor<Border>(query);
                    Assert.Equal(new CornerRadius(14), field.CornerRadius);
                    Assert.InRange(field.ActualHeight, 49, 51);
                    Assert.InRange(inbox.ActualHeight, 39, 41);
                    Assert.InRange(Math.Abs(inbox.ActualWidth - stage.ActualWidth), 0, 1);
                    Assert.True(field.ActualWidth > inbox.ActualWidth);
                    var end = field.TranslatePoint(new Point(field.ActualWidth, 0), page);
                    Assert.InRange(inbox.TranslatePoint(new Point(), page).X - end.X, 7, 10);
                    Assert.InRange(inbox.TranslatePoint(new Point(inbox.ActualWidth, 0), page).X, 0, page.ActualWidth + 1);
                    Assert.True(inbox.IsEnabled && stage.IsEnabled);
                    var list = Descendants<ListBox>(page).Single();
                    var item = Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromIndex(0));
                    Assert.Null(item.FocusVisualStyle);
                    Assert.Contains(Descendants<Border>(item), border => border.CornerRadius == new CornerRadius(14));
                    var listBounds = list.TransformToAncestor(page).TransformBounds(new Rect(list.RenderSize));
                    var stageBounds = stage.TransformToAncestor(page).TransformBounds(new Rect(stage.RenderSize));
                    Assert.True(width <= 690 ? listBounds.Bottom <= stageBounds.Top : listBounds.Right <= stageBounds.Left);
                    foreach (var scroll in Descendants<ScrollViewer>(page).Where(control => control.IsVisible))
                    {
                        Assert.True(scroll.ExtentWidth <= scroll.ViewportWidth + 1);
                        scroll.ScrollToBottom();
                        window.UpdateLayout();
                        Assert.InRange(Math.Abs(scroll.VerticalOffset - scroll.ScrollableHeight), 0, 1);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        private static T Ancestor<T>(DependencyObject child) where T : DependencyObject
        {
            var parent = VisualTreeHelper.GetParent(child);
            while (parent is not T)
            {
                Assert.NotNull(parent);
                parent = VisualTreeHelper.GetParent(parent);
            }
            return (T)parent;
        }

        private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            if (root is T item)
            {
                yield return item;
            }
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            {
                foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(root, index)))
                {
                    yield return child;
                }
            }
        }

        private static void Export(HomeWindow window, string name, double scale)
        {
            var output = Environment.GetEnvironmentVariable("DICTATION_SCREENSHOT_DIRECTORY");
            if (string.IsNullOrWhiteSpace(output))
            {
                return;
            }
            Directory.CreateDirectory(output);
            var content = (FrameworkElement)window.Content;
            var bitmap = new RenderTargetBitmap((int)(content.ActualWidth * scale), (int)(content.ActualHeight * scale),
                96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(output, $"lookup-search-{name}.png"));
            encoder.Save(stream);
        }
    }
}
