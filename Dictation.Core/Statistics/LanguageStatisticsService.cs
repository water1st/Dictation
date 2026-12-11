using Dictation.Core.Configuration;
using Dictation.Core.Mistakes;
using Dictation.Core.Review;
using Dictation.DataAccess.Statistics;

namespace Dictation.Core.Statistics
{
    /// <summary>组合完成事实、原错题和复习快照，复用 FSRS 预测而不改变学习状态。</summary>
    internal sealed class LanguageStatisticsService : ILanguageStatisticsReader
    {
        private readonly Func<LearningLanguage, CancellationToken, Task<LanguageStatisticsInput>> load;
        private readonly FsrsScheduler scheduler;
        private readonly TimeProvider clock;

        /// <summary>组合用户库只读快照和纯记忆算法，不依赖 UI 或答题服务。</summary>
        /// <param name="data">从同一个数据库读事务取得原完成事实、复习快照和错题。</param>
        /// <param name="scheduler">复用既有 FSRS 算法。</param>
        /// <param name="clock">提供统一时间与本地时区。</param>
        public LanguageStatisticsService(LanguageStatisticsSnapshotDataAccessor data, FsrsScheduler scheduler, TimeProvider clock)
            : this((language, token) => ReadAsync(data, scheduler, clock, language, token), scheduler, clock)
        {
            ArgumentNullException.ThrowIfNull(data);
        }

        internal LanguageStatisticsService(Func<LearningLanguage, CancellationToken, Task<LanguageStatisticsInput>> load,
            FsrsScheduler scheduler, TimeProvider clock)
        {
            this.load = load ?? throw new ArgumentNullException(nameof(load));
            this.scheduler = scheduler ?? throw new ArgumentNullException(nameof(scheduler));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        /// <inheritdoc />
        public async Task<LanguageStatisticsDto> LoadAsync(LearningLanguage language, CancellationToken cancellationToken = default)
        {
            if (language is not (LearningLanguage.Japanese or LearningLanguage.English)) throw new ArgumentOutOfRangeException(nameof(language));
            cancellationToken.ThrowIfCancellationRequested();
            var input = await load(language, cancellationToken);
            var snapshot = input.Library;
            if (snapshot.Language != language) throw new InvalidDataException("复习快照语言与统计请求不符。");
            var now = snapshot.AsOfUtc.ToUniversalTime();
            var localDate = input.LocalDate;

            // 每组只使用已有客观状态；普通形、过去式等保持独立记忆，但报表计数仍是一个词组。
            var assessed = snapshot.Groups.Select(group => group.Forms.Where(form => form.HasMemory)
                .Select(LanguageStatisticsMapper.ToState).ToArray()).ToArray();
            foreach (var states in assessed)
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var state in states) _ = scheduler.GetRetrievability(state, now);
            }
            var knownGroups = assessed.Where(states => states.Length > 0).ToArray();
            var earliestDue = knownGroups.Select(states => states.Min(state => state.DueAtUtc)).ToArray();
            var retention = new List<StatisticsTrendPointDto>();
            var due = new List<StatisticsTrendPointDto>();
            var remainingDays = DateOnly.MaxValue.DayNumber - localDate.DayNumber + 1;
            for (var offset = 0; offset < Math.Min(30, remainingDays); offset++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var date = localDate.AddDays(offset);
                // 固定假设不再复习，按最弱已测形式取组值，再让各组等权平均。
                if (knownGroups.Length > 0)
                {
                    var forecast = now.AddDays(Math.Min(offset, Math.Floor((DateTimeOffset.MaxValue - now).TotalDays)));
                    retention.Add(new(date, knownGroups.Average(states => states.Min(state => scheduler.GetRetrievability(state, forecast)))));
                }
                if (offset < 14)
                {
                    due.Add(new(date, earliestDue.Count(time => time >= now &&
                        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, clock.LocalTimeZone).DateTime) == date)));
                }
            }
            return new(language, now, input.LearnedGroupCount, input.TodayLearnedGroupCount, input.TodayReviewedGroupCount,
                assessed.LongCount(states => states.Length == 0), earliestDue.LongCount(time => time < now),
                LanguageStatisticsMapper.ToTopMistakes(input.Mistakes), retention, due);
        }

        private static async Task<LanguageStatisticsInput> ReadAsync(LanguageStatisticsSnapshotDataAccessor data, FsrsScheduler scheduler,
            TimeProvider clock, LearningLanguage language, CancellationToken cancellationToken)
        {
            var snapshot = await data.LoadAsync(language.ToString(), clock, cancellationToken);
            var library = ReviewLibraryService.Project(snapshot.Library, language, snapshot.AsOfUtc, scheduler, cancellationToken);
            return new(library, snapshot.LocalDate, snapshot.Learning.LearnedGroupCount, snapshot.Learning.TodayLearnedGroupCount,
                snapshot.Daily.ReviewCompleted, WrongAnswerMapper.ToDtos(snapshot.Mistakes));
        }
    }
}
