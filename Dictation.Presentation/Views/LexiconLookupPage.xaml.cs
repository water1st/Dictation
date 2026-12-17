using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Dictation.Presentation.ViewModels;

namespace Dictation.Presentation.Views
{
    /// <summary>协调输入法提交、响应式分栏与列表按需加载。</summary>
    public sealed partial class LexiconLookupPage : UserControl
    {
        private bool composing;

        public LexiconLookupPage()
        {
            InitializeComponent();
            Editor.AddHandler(TextCompositionManager.PreviewTextInputStartEvent,
                new TextCompositionEventHandler(CompositionStarted), true);
            Editor.AddHandler(TextCompositionManager.TextInputEvent,
                new TextCompositionEventHandler(CompositionEnded), true);
            Loaded += PageLoaded;
            Unloaded += PageUnloaded;
        }

        private void PageLoaded(object sender, RoutedEventArgs e)
        {
            (DataContext as LexiconLookupViewModel)?.Activate();
            ArrangeColumns();
        }

        private void PageUnloaded(object sender, RoutedEventArgs e)
        {
            composing = false;
            (DataContext as LexiconLookupViewModel)?.Deactivate();
        }

        private void CompositionStarted(object sender, TextCompositionEventArgs e)
        {
            composing = true;
        }

        private void CompositionEnded(object sender, TextCompositionEventArgs e)
        {
            composing = false;
            UpdateQuery();
        }

        private void EditorLostFocus(object sender, RoutedEventArgs e)
        {
            composing = false;
            UpdateQuery();
        }

        private void EditorTextChanged(object sender, TextChangedEventArgs e)
        {
            if (!composing)
            {
                UpdateQuery();
            }
        }

        private void UpdateQuery()
        {
            Editor.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        }

        private async void EditorKeyDown(object sender, KeyEventArgs e)
        {
            if (composing || e.Key != Key.Enter || DataContext is not LexiconLookupViewModel model)
            {
                return;
            }

            e.Handled = true;
            UpdateQuery();
            await model.SearchAsync();
        }

        private void ClearClicked(object sender, RoutedEventArgs e)
        {
            composing = false;
            Editor.Clear();
            Editor.Focus();
        }

        private void LookupPageSizeChanged(object sender, SizeChangedEventArgs e)
        {
            ArrangeColumns();
        }

        private void ArrangeColumns()
        {
            var compact = ActualWidth <= 690;
            // 页边距与宿主窗口对齐，列表分栏则以页面的实际可用宽度为准。
            Body.SetResourceReference(MarginProperty, Window.GetWindow(this)?.ActualWidth <= 690
                ? "CompactPageContentMargin" : "PageContentMargin");
            ListColumn.Width = new GridLength(compact ? 1 : 35, GridUnitType.Star);
            DetailColumn.Width = compact ? new GridLength(0) : new GridLength(65, GridUnitType.Star);
            ListRow.Height = compact ? new GridLength(Math.Clamp((ActualHeight - 120) * 0.48, 60, 254))
                : new GridLength(1, GridUnitType.Star);
            DetailRow.Height = compact ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            Grid.SetRow(DetailPanel, compact ? 1 : 0);
            Grid.SetColumn(DetailPanel, compact ? 0 : 1);
            DetailPanel.Margin = compact ? new Thickness(0, 12, 0, 0) : new Thickness(20, 0, 0, 0);
        }

        private async void ListScrolled(object sender, ScrollChangedEventArgs e)
        {
            if (e.OriginalSource is not ScrollViewer scroll ||
                DataContext is not LexiconLookupViewModel model || !model.HasMore || model.ErrorMessage != null)
            {
                return;
            }

            if (e.VerticalChange > 0 && scroll.ScrollableHeight - e.VerticalOffset < 150)
            {
                await model.LoadMoreAsync();
            }
            else if (e.ExtentHeightChange > 0 && model.Results.Count == 10)
            {
                var first = model.Results[0];
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (IsLoaded && model.Results.Count == 10 && ReferenceEquals(first, model.Results[0])
                    && model.ErrorMessage is null)
                {
                    await model.LoadMoreAsync();
                }
            }
        }
    }
}
