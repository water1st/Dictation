namespace Dictation.Core.Statistics
{
    /// <summary>表示本地日期的预测值，缺少有效数据时为空。</summary>
    public sealed record LearningReportTrendPoint(DateOnly Date, double? Value);
}
