using Dapper;
using Dictation.Core.Configuration;
using Dictation.Core.Statistics;
using Dictation.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Dictation.Tests.Core
{
    public sealed class LearningReportSnapshotConsistencyTests
    {
        [Fact]
        public async Task Report_LearningCommitsDuringCapture_DoesNotMixCountsAcrossDatabaseSnapshots()
        {
            var clock = new SnapshotClock();
            using var host = await StatisticsTestHost.CreateAsync(clock);
            await using var writer = host.Connections.CreateConnection();
            var token = TestContext.Current.CancellationToken;
            await writer.OpenAsync(token);
            Assert.Equal("wal", writer.ExecuteScalar<string>("PRAGMA journal_mode=WAL;"));
            await host.ExecuteAsync("""
                INSERT INTO WordGroups VALUES('word','Japanese','sense','Learning','2026-10-01T00:00:00Z');
                """);
            clock.AtCapture = () =>
            {
                using var transaction = writer.BeginTransaction();
                writer.Execute("""
                    UPDATE WordGroups SET Placement='Review' WHERE WordGroupId='word';
                    INSERT INTO LearningGroupProgress VALUES('word','Japanese','2026-10-12','2026-10-12');
                    """, transaction: transaction);
                transaction.Commit();
            };

            var reports = host.Services.GetRequiredService<LearningReportService>();
            var duringCommit = await reports.LoadAsync(LearningLanguage.Japanese, token);
            var afterCommit = await reports.LoadAsync(LearningLanguage.Japanese, token);

            Assert.Equal(0, duringCommit.TodayLearnedGroupCount);
            Assert.Equal(0, duringCommit.PendingTestGroupCount);
            Assert.Equal(1, afterCommit.TodayLearnedGroupCount);
            Assert.Equal(1, afterCommit.PendingTestGroupCount);
        }

        private sealed class SnapshotClock : TimeProvider
        {
            public Action? AtCapture { get; set; }
            public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

            public override DateTimeOffset GetUtcNow()
            {
                var callback = AtCapture;
                AtCapture = null;
                callback?.Invoke();
                return new DateTimeOffset(2026, 10, 12, 12, 0, 0, TimeSpan.Zero);
            }
        }
    }
}
