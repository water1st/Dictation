using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Dictation.Core.Configuration;
using Dictation.Core.Statistics;
using Dictation.Presentation.Statistics;
using Dictation.Presentation.ViewModels;
using Microsoft.Win32;

namespace Dictation.Presentation.Views
{
    /// <summary>展示月历和统计绑定，不创建窗口或直接查询数据库。</summary>
    public sealed partial class StatisticsPage : UserControl
    {
        /// <summary>由单窗口数据模板创建页面。</summary>
        public StatisticsPage() => InitializeComponent();

        private async void OnExportReportClick(object sender, RoutedEventArgs e)
        {
            if (DataContext is not StatisticsViewModel { CanExportReport: true } report) return;

            var dialog = new SaveFileDialog
            {
                Title = "导出学习报告",
                Filter = "Markdown 报告 (*.md)|*.md|JSON 报告 (*.json)|*.json",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = report.Language == LearningLanguage.Japanese ? "日语学习报告" : "英语学习报告"
            };
            dialog.FileOk += (_, args) =>
            {
                if (LearningReportFileWriter.HasExpectedExtension(dialog.FileName, SelectedFormat(dialog))) return;
                args.Cancel = true;
                MessageBox.Show("请选择与文件类型一致的 .md 或 .json 扩展名。", "导出学习报告", MessageBoxButton.OK, MessageBoxImage.Information);
            };

            bool? confirmed;
            try
            {
                confirmed = Window.GetWindow(this) is Window owner ? dialog.ShowDialog(owner) : dialog.ShowDialog();
            }
            catch (Exception exception) when (exception is InvalidOperationException or COMException or IOException)
            {
                report.ReportExportDialogFailure();
                return;
            }
            await report.ExportReportAsync(confirmed == true ? dialog.FileName : null, SelectedFormat(dialog));
        }

        private static LearningReportFormat SelectedFormat(SaveFileDialog dialog) =>
            dialog.FilterIndex == 2 ? LearningReportFormat.Json : LearningReportFormat.Markdown;
    }
}
