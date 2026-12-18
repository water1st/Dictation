using System.Globalization;
using System.Windows.Data;
using Dictation.Core.Importing;

namespace Dictation.Presentation.Views
{
    /// <summary>批次快照还包含已处理项目，列表仅统计待确认项。</summary>
    public sealed class ImportBatchSummaryConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is not ImportBatchDto batch)
            {
                return string.Empty;
            }

            var source = batch.SourceKind switch
            {
                ImportSourceKind.Text => "文本导入",
                ImportSourceKind.Manual => "查词",
                _ => "MCP"
            };
            return $"{source} · 待确认 {batch.Items.Count(item => item.Decision == ImportItemDecision.Pending)} 项";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
