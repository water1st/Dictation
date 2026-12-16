using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Dictation.Presentation.Theme;
using Dictation.Presentation.ViewModels;
using Dictation.Presentation.Views;
using Dictation.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using static Dictation.Tests.Presentation.FormControlThemeTests;

namespace Dictation.Tests.Presentation
{
    /// <summary>在独立 STA 窗口中复现应用资源作用域，先验证首页，再挂载待测内容。</summary>
    internal static class DesktopVisualFixture
    {
        internal static Task RunAsync(ResolvedTheme theme, Func<Window, Task> inspect)
        {
            return ReviewPlanPageTests.RunStaAsync(async () =>
            {
                using var directory = new TemporaryDirectory();
                using var provider = await WorkspaceSettingsNavigationTests.CreateProviderAsync(directory.Path);
                var area = SystemParameters.WorkArea;
                var window = new Window
                {
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    ShowActivated = false,
                    ShowInTaskbar = false,
                    Opacity = 0,
                    Left = area.Left,
                    Top = area.Top,
                    Width = Math.Min(1024, area.Width),
                    Height = Math.Min(720, area.Height)
                };
                try
                {
                    foreach (var name in new[] { "Typography", "Layout", "FormControls", "NavigationCards", "Buttons", "ScrollBars" })
                    {
                        window.Resources.MergedDictionaries.Add(new ResourceDictionary
                        {
                            Source = new Uri($"/Dictation;component/Theme/{name}.xaml", UriKind.Relative)
                        });
                    }
                    ThemePalette.Apply(window.Resources, theme);
                    var home = new HomePage { DataContext = provider.GetRequiredService<LandingViewModel>() };
                    window.Content = home;
                    window.Show();
                    await SettleAsync(home);
                    var titles = Children<TextBlock>(home).Where(t => t.Text is "日语" or "英语").ToArray();
                    Assert.Equal(2, titles.Length);
                    foreach (var title in titles)
                    {
                        var dpi = VisualTreeHelper.GetDpi(title);
                        TestContext.Current.TestOutputHelper?.WriteLine(
                            $"{theme} {title.Text} {title.FontFamily.Source} {title.FontSize} DIP，DPI {dpi.PixelsPerInchX}×{dpi.PixelsPerInchY}，工作区 {area}，窗口 {window.RenderSize}");
                        Assert.Equal(65, title.FontSize);
                    }
                    Assert.IsType<SolidColorBrush>(window.FindResource("CardBackgroundBrush"));
                    Assert.False(Assert.IsAssignableFrom<Geometry>(window.FindResource("SearchIconGeometry")).IsEmpty());
                    await inspect(window);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        internal static async Task SettleAsync(FrameworkElement element)
        {
            await Dispatcher.Yield(DispatcherPriority.Loaded);
            element.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            element.UpdateLayout();
            Assert.True(element.IsLoaded && element.IsMeasureValid && element.IsArrangeValid);
        }
    }
}
