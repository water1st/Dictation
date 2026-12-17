using System.Globalization;
using Dictation.Core.Configuration;
using Dictation.Core.Learning;
using Dictation.DataAccess.Statistics;

namespace Dictation.Core.Statistics
{
    /// <summary>按冻结目标和现存完成事实判定打卡，不补造历史或修改记忆。</summary>
    internal sealed class DailyCheckInService : IDailyCheckInReader
    {
        private readonly DailyCheckInDataAccessor data;
        private readonly TimeProvider clock;
        private readonly DailyPlanSnapshotService targets;

        /// <summary>组合事实查询和统一时钟。</summary>
        /// <param name="data">用户数据库统计访问。</param>
        /// <param name="clock">提供实际本地日期。</param>
        /// <param name="targets">无冻结目标时提供只读预览。</param>
        public DailyCheckInService(DailyCheckInDataAccessor data, TimeProvider clock, DailyPlanSnapshotService targets)
        {
            this.targets = targets ?? throw new ArgumentNullException(nameof(targets));
            this.data = data ?? throw new ArgumentNullException(nameof(data));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        /// <inheritdoc />
        public async Task<DailyCheckInDto> GetTodayAsync(LearningLanguage language, CancellationToken cancellationToken = default)
        {
            PracticePlanOptionValidator.ValidateLanguage(language);
            cancellationToken.ThrowIfCancellationRequested();
            var date = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
            var key = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var snapshot = await data.GetSnapshotAsync(language.ToString(), key, cancellationToken);
            var counts = await data.GetCompletionCountsAsync(language.ToString(), key, cancellationToken);
            var result = DailyCheckInMapper.ToDto(language, date, snapshot, counts, DailyCheckInPolicy.IsCheckedIn(snapshot, counts));
            if (snapshot is not null) return result;

            var preview = await targets.PreviewAsync(language, key, cancellationToken);
            return result with { LearningTarget = preview.LearningTarget, ReviewTarget = preview.ReviewTarget };
        }
    }
}
