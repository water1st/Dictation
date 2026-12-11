using Dictation.Core.Configuration;

namespace Dictation.Core.Statistics
{
    /// <summary>保存一次读取的学习统计及统一的报告字段口径。</summary>
    public sealed class LearningReportSnapshot
    {
        internal LearningReportSnapshot(LanguageStatisticsDto statistics, DateTimeOffset asOfLocal)
        {
            Language = statistics.Language;
            AsOfUtc = statistics.AsOfUtc.ToUniversalTime();
            AsOfLocal = asOfLocal;
            LearnedGroupCount = statistics.LearnedGroupCount;
            TodayLearnedGroupCount = statistics.TodayLearnedGroupCount;
            TodayReviewedGroupCount = statistics.TodayReviewedGroupCount;
            PendingTestGroupCount = statistics.PendingTestGroupCount;
            OverdueGroupCount = statistics.OverdueGroupCount;
            TopMistakes = Array.AsReadOnly(statistics.TopMistakes.ToArray());
            RetentionTrend = Array.AsReadOnly(statistics.RetentionTrend.Select(point =>
                new LearningReportTrendPoint(point.Date, point.Value is >= 0 and <= 1 ? point.Value : null)).ToArray());
            DueTrend = Array.AsReadOnly(statistics.DueTrend.Select(point => new LearningReportTrendPoint(point.Date,
                point.Value is >= 0 and <= int.MaxValue && Math.Truncate(point.Value) == point.Value ? point.Value : null)).ToArray());
        }

        public int SchemaVersion => 1;
        public LearningLanguage Language { get; }
        public DateTimeOffset AsOfUtc { get; }
        public DateTimeOffset AsOfLocal { get; }
        public DateOnly LocalDate => DateOnly.FromDateTime(AsOfLocal.DateTime);
        public string GroupCountUnit => "wordGroup";
        public string MistakeCountUnit => "attempt";
        public string RetentionValueUnit => "probability";
        public bool RetentionIsPrediction => true;
        public long LearnedGroupCount { get; }
        public long TodayLearnedGroupCount { get; }
        public long TodayReviewedGroupCount { get; }
        public long PendingTestGroupCount { get; }
        public long OverdueGroupCount { get; }
        public IReadOnlyList<FrequentMistakeDto> TopMistakes { get; }
        public IReadOnlyList<LearningReportTrendPoint> RetentionTrend { get; }
        public IReadOnlyList<LearningReportTrendPoint> DueTrend { get; }
    }
}
