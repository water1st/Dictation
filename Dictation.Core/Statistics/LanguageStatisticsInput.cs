using Dictation.Core.Mistakes;
using Dictation.Core.Review;

namespace Dictation.Core.Statistics
{
    /// <summary>统计计算使用的复习快照、完成事实和错题记录。</summary>
    internal sealed record LanguageStatisticsInput(ReviewLibraryDto Library, DateOnly LocalDate, long LearnedGroupCount,
        long TodayLearnedGroupCount, long TodayReviewedGroupCount, IReadOnlyList<WrongAnswerItemDto> Mistakes);
}
