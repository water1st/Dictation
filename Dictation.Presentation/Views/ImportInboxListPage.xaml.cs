using System.Windows;
using System.Windows.Controls;
using Dictation.Presentation.ViewModels;

namespace Dictation.Presentation.Views
{
    /// <summary>
    /// 显示导入批次列表和批量处理操作。
    /// </summary>
    public sealed partial class ImportInboxListPage : UserControl
    {
        /// <summary>
        /// 显示导入批次列表和批量处理操作。
        /// </summary>
        public ImportInboxListPage()
        {
            InitializeComponent();
            SizeChanged += ArrangeColumns;
            Loaded += RestoreOffset;
            PageScroller.ScrollChanged += RememberOffset;
        }

        private void ArrangeColumns(object sender, SizeChangedEventArgs e)
        {
            Body.SetResourceReference(MarginProperty,
                Window.GetWindow(this)?.ActualWidth <= 690 ? "CompactPageContentMargin" : "PageContentMargin");
            var compact = ActualWidth <= 690;
            Columns.ColumnDefinitions[1].Width = compact ? new GridLength(0) : new GridLength(2, GridUnitType.Star);
            BatchList.Margin = compact ? new Thickness(0, 0, 0, 18) : new Thickness(0, 0, 18, 0);
            Grid.SetRow(ItemsPanel, compact ? 1 : 0);
            Grid.SetColumn(ItemsPanel, compact ? 0 : 1);
        }

        private void RestoreOffset(object sender, RoutedEventArgs e)
        {
            if (DataContext is ImportInboxListViewModel model)
            {
                PageScroller.ScrollToVerticalOffset(model.ScrollOffset);
            }
        }

        private void RememberOffset(object sender, ScrollChangedEventArgs e)
        {
            if (e.OriginalSource == PageScroller && e.VerticalChange != 0 && IsLoaded &&
                DataContext is ImportInboxListViewModel model)
            {
                model.ScrollOffset = e.VerticalOffset;
            }
        }

        private void ClearFilter(object sender, RoutedEventArgs e)
        {
            if (DataContext is ImportInboxListViewModel model)
            {
                model.FilterText = string.Empty;
            }
        }

        // WPF 先触发 Click，再执行命令。只改变详情目标，不触碰勾选状态。
        private void SelectDetailRow(object sender, RoutedEventArgs e)
        {
            if (sender is Button { DataContext: ImportInboxItemViewModel row } &&
                DataContext is ImportInboxListViewModel model)
            {
                model.SelectedItem = row;
            }
        }
    }
}
