using Dictation.DataAccess.Mistakes;
using Dictation.DataAccess.Review;

namespace Dictation.DataAccess.Statistics
{
    /// <summary>一个用户库读事务中的学习完成事实、复习词库和错误观察。</summary>
    public sealed record LanguageStatisticsSnapshotPo(DateTimeOffset AsOfUtc, DateOnly LocalDate,
        LearningStatisticsCountsPo Learning, DailyCompletionCountsPo Daily, ReviewLibrarySnapshotPo Library,
        IReadOnlyList<WrongAnswerObservationPo> Mistakes);
}
