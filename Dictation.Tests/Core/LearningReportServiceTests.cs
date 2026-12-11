using System.Text.Json;
using Dictation.Core.Configuration;
using Dictation.Core.Statistics;

namespace Dictation.Tests.Core
{
    public sealed class LearningReportServiceTests
    {
        private static readonly DateTimeOffset AsOfUtc = new(2026, 12, 13, 16, 30, 0, TimeSpan.Zero);
        private static readonly DateOnly LocalDate = new(2026, 12, 14);

        [Theory]
        [InlineData(LearningLanguage.English, "English", "英语")]
        [InlineData(LearningLanguage.Japanese, "Japanese", "日语")]
        public async Task Report_NewDataAfterCapture_KeepsBothFormatsOnTheSameLocalSnapshot(
            LearningLanguage language, string jsonLanguage, string markdownLanguage)
        {
            var mistakes = new List<FrequentMistakeDto> { new("group", "読む|read", "阅读\n<示例>", 3) };
            var retention = new List<StatisticsTrendPointDto> { new(LocalDate, 0.625) };
            var due = new List<StatisticsTrendPointDto> { new(LocalDate, 4) };
            var reader = new StatisticsReader(new(language, AsOfUtc, 20, 2, 7, 1, 5, mistakes, retention, due));
            var service = new LearningReportService(reader, new ReportClock());

            var snapshot = await service.LoadAsync(language, TestContext.Current.CancellationToken);
            mistakes.Clear();
            retention.Clear();
            due.Clear();
            reader.Statistics = reader.Statistics with { LearnedGroupCount = 99 };

            var json = LearningReportFormatter.Format(snapshot, LearningReportFormat.Json);
            using var document = JsonDocument.Parse(json);
            var report = document.RootElement;
            Assert.Equal(1, reader.ReadCount);
            Assert.Equal(1, report.GetProperty("schemaVersion").GetInt32());
            Assert.Equal(jsonLanguage, report.GetProperty("language").GetString());
            Assert.Equal(AsOfUtc, report.GetProperty("asOfUtc").GetDateTimeOffset());
            Assert.Equal(TimeSpan.Zero, report.GetProperty("asOfUtc").GetDateTimeOffset().Offset);
            Assert.Equal("2026-12-14", report.GetProperty("localDate").GetString());
            Assert.Equal(20, report.GetProperty("learnedGroupCount").GetInt64());
            Assert.Equal(2, report.GetProperty("todayLearnedGroupCount").GetInt64());
            Assert.Equal(7, report.GetProperty("todayReviewedGroupCount").GetInt64());
            Assert.Equal(1, report.GetProperty("pendingTestGroupCount").GetInt64());
            Assert.Equal(5, report.GetProperty("overdueGroupCount").GetInt64());
            Assert.Equal("阅读\n<示例>", report.GetProperty("topMistakes")[0].GetProperty("meanings").GetString());
            Assert.Equal(0.625, report.GetProperty("retentionTrend")[0].GetProperty("value").GetDouble());
            Assert.Equal(4, report.GetProperty("dueTrend")[0].GetProperty("value").GetInt64());

            var markdown = LearningReportFormatter.Format(snapshot, LearningReportFormat.Markdown);
            Assert.Contains($"语言：{markdownLanguage}", markdown);
            Assert.Contains("2026-12-14", markdown);
            Assert.Contains("| 累计已学 | 20 |", markdown);
            Assert.Contains("読む\\|read", markdown);
            Assert.Contains("阅读 &lt;示例&gt;", markdown);
            Assert.Contains("| 2026-12-14 | 62.5% |", markdown);
            Assert.Contains("| 2026-12-14 | 4 |", markdown);
            Assert.Contains("预计保持率", markdown);
        }

        [Fact]
        public async Task Report_EmptyStatistics_UsesZeroAndEmptyArrays()
        {
            var reader = new StatisticsReader(new(LearningLanguage.English, AsOfUtc, 0, 0, 0, 0, 0, [], [], []));
            var snapshot = await new LearningReportService(reader, new ReportClock())
                .LoadAsync(LearningLanguage.English, TestContext.Current.CancellationToken);

            using var json = JsonDocument.Parse(LearningReportFormatter.Format(snapshot, LearningReportFormat.Json));
            Assert.True(json.RootElement.TryGetProperty("learnedGroupCount", out var learnedGroups));
            Assert.Equal(0, learnedGroups.GetInt64());
            Assert.Empty(json.RootElement.GetProperty("topMistakes").EnumerateArray());
            Assert.Empty(json.RootElement.GetProperty("retentionTrend").EnumerateArray());
            Assert.Empty(json.RootElement.GetProperty("dueTrend").EnumerateArray());
            var markdown = LearningReportFormatter.Format(snapshot, LearningReportFormat.Markdown);
            Assert.Contains("| 累计已学 | 0 |", markdown);
            Assert.Contains("无记录", markdown);
        }

        [Fact]
        public async Task Report_NonFiniteProjection_UsesNullAndDoesNotFabricateMeasurements()
        {
            var points = new StatisticsTrendPointDto[] { new(LocalDate, double.NaN), new(LocalDate.AddDays(1), double.PositiveInfinity) };
            var reader = new StatisticsReader(new(LearningLanguage.English, AsOfUtc, 0, 0, 0, 0, 0, [], points, points));
            var snapshot = await new LearningReportService(reader, new ReportClock())
                .LoadAsync(LearningLanguage.English, TestContext.Current.CancellationToken);

            using var json = JsonDocument.Parse(LearningReportFormatter.Format(snapshot, LearningReportFormat.Json));
            Assert.True(json.RootElement.TryGetProperty("retentionTrend", out var retention));
            Assert.True(json.RootElement.TryGetProperty("dueTrend", out var due));
            Assert.Equal(2, retention.GetArrayLength());
            Assert.Equal(2, due.GetArrayLength());
            Assert.All(retention.EnumerateArray(), p =>
                Assert.Equal(JsonValueKind.Null, p.GetProperty("value").ValueKind));
            Assert.All(due.EnumerateArray(), p =>
                Assert.Equal(JsonValueKind.Null, p.GetProperty("value").ValueKind));
            Assert.Contains("| 2026-12-14 | 无记录 |", LearningReportFormatter.Format(snapshot, LearningReportFormat.Markdown));
        }

        [Fact]
        public async Task Report_InvalidLanguage_RejectsBeforeReadingStatistics()
        {
            var reader = new StatisticsReader(new(LearningLanguage.English, AsOfUtc, 0, 0, 0, 0, 0, [], [], []));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                new LearningReportService(reader, new ReportClock()).LoadAsync((LearningLanguage)999, TestContext.Current.CancellationToken));
            Assert.Equal(0, reader.ReadCount);
        }

        private sealed class StatisticsReader(LanguageStatisticsDto statistics) : ILanguageStatisticsReader
        {
            public int ReadCount { get; private set; }
            public LanguageStatisticsDto Statistics { get; set; } = statistics;

            public Task<LanguageStatisticsDto> LoadAsync(LearningLanguage language, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Assert.Equal(Statistics.Language, language);
                ReadCount++;
                return Task.FromResult(Statistics);
            }
        }

        private sealed class ReportClock : TimeProvider
        {
            public override TimeZoneInfo LocalTimeZone { get; } =
                TimeZoneInfo.CreateCustomTimeZone("ReportTest", TimeSpan.FromHours(8), "Test", "Test");
        }
    }
}
