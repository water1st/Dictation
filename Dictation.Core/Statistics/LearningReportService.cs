using Dictation.Core.Configuration;

namespace Dictation.Core.Statistics
{
    /// <summary>从单次语言统计读取生成供界面与 MCP 共用的学习报告。</summary>
    public sealed class LearningReportService(ILanguageStatisticsReader statistics, TimeProvider clock)
    {
        private readonly ILanguageStatisticsReader statistics = statistics ?? throw new ArgumentNullException(nameof(statistics));
        private readonly TimeProvider clock = clock ?? throw new ArgumentNullException(nameof(clock));

        /// <summary>固定本次读取的统计结果及其本地日期口径。</summary>
        public async Task<LearningReportSnapshot> LoadAsync(LearningLanguage language, CancellationToken cancellationToken = default)
        {
            if (language is not (LearningLanguage.English or LearningLanguage.Japanese))
            {
                throw new ArgumentOutOfRangeException(nameof(language));
            }

            cancellationToken.ThrowIfCancellationRequested();
            var result = await statistics.LoadAsync(language, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (result.Language != language)
            {
                throw new InvalidDataException("报告语言与统计请求不符。");
            }

            return new LearningReportSnapshot(result, TimeZoneInfo.ConvertTime(result.AsOfUtc, clock.LocalTimeZone));
        }
    }
}
