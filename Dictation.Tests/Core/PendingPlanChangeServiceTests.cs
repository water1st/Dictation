using Dapper;
using Dictation.Core.Approvals;
using Dictation.Core.Configuration;
using Dictation.Core.Learning;
using Dictation.Core.Review;
using Dictation.DataAccess;
using Dictation.DataAccess.Runtime;
using Dictation.Tests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.Sqlite;

namespace Dictation.Tests.Core
{
    public sealed class PendingPlanChangeServiceTests
    {
        private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

        [Fact]
        public async Task Preview_ValidLearningChange_ReturnsFieldDiffWithoutCreatingRequest()
        {
            using var environment = await MemorySeedTestEnvironment.CreateAsync();
            var requests = environment.Provider.GetRequiredService<IPendingPlanRequests>();
            var approvals = environment.Provider.GetRequiredService<IPendingPlanApprovals>();

            var preview = await requests.PreviewAsync(LearningRequest(31), CancellationToken);

            Assert.Contains(new PlanFieldChangeDto("dailyNewTarget", "20", "31"), preview.Changes);
            Assert.Empty(await approvals.ListAsync(CancellationToken));
        }

        [Fact]
        public async Task Apply_AfterRestart_PersistsPlanAndDecisionOnlyOnce()
        {
            using var directory = new TemporaryDirectory();
            Guid id;
            await using (var host = await CreateHostAsync(directory.Path))
            {
                var requests = host.GetRequiredService<IPendingPlanRequests>();
                var editor = host.GetRequiredService<ILearningPlanEditor>();
                var pending = await requests.SubmitAsync(LearningRequest(31), CancellationToken);
                Assert.NotEqual(Guid.Empty, pending.RequestId);
                id = pending.RequestId;
                Assert.Equal(PlanChangeStatus.Pending, pending.Status);
                Assert.Equal(id, (await requests.SubmitAsync(LearningRequest(31), CancellationToken)).RequestId);
                Assert.Equal(20, (await editor.LoadAsync(LearningLanguage.Japanese, CancellationToken)).DailyNewTarget);
                var connections = host.GetRequiredService<SqliteConnectionFactory>();
                await using var connection = connections.CreateConnection();
                Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM LearningPlans;"));
            }

            await using var restarted = await CreateHostAsync(directory.Path);
            var approvals = restarted.GetRequiredService<IPendingPlanApprovals>();
            var learner = restarted.GetRequiredService<ILearningPlanEditor>();
            Assert.Equal(id, Assert.Single(await approvals.ListAsync(CancellationToken)).RequestId);
            var applied = await approvals.ApplyAsync(id, CancellationToken);
            Assert.NotNull(applied);
            Assert.Equal(PlanChangeStatus.Applied, applied.Status);
            Assert.NotNull(applied.DecidedAtUtc);
            Assert.Equal(31, (await learner.LoadAsync(LearningLanguage.Japanese, CancellationToken)).DailyNewTarget);
            await learner.SaveAsync(LearningRequest(44), CancellationToken);
            Assert.Equal(PlanChangeStatus.Applied, (await approvals.ApplyAsync(id, CancellationToken))?.Status);
            Assert.Equal(PlanChangeStatus.Applied, (await approvals.RejectAsync(id, CancellationToken))?.Status);
            Assert.Equal(44, (await learner.LoadAsync(LearningLanguage.Japanese, CancellationToken)).DailyNewTarget);
        }

        [Fact]
        public async Task Apply_LearningPlanChangedAtSameTimestamp_RecordsConflictAndKeepsUsersPlan()
        {
            using var environment = await MemorySeedTestEnvironment.CreateAsync();
            var requests = environment.Provider.GetRequiredService<IPendingPlanRequests>();
            var approvals = environment.Provider.GetRequiredService<IPendingPlanApprovals>();
            var editor = environment.Provider.GetRequiredService<ILearningPlanEditor>();
            await editor.SaveAsync(LearningRequest(20), CancellationToken);
            var pending = await requests.SubmitAsync(LearningRequest(31), CancellationToken);
            await editor.SaveAsync(LearningRequest(20) with { SessionWordLimit = 82 }, CancellationToken);

            var decision = await approvals.ApplyAsync(pending.RequestId, CancellationToken);

            Assert.Equal(PlanChangeStatus.Conflict, decision?.Status);
            Assert.Equal(PlanChangeStatus.Conflict, (await requests.GetAsync(pending.RequestId, CancellationToken))?.Status);
            var current = await editor.LoadAsync(LearningLanguage.Japanese, CancellationToken);
            Assert.Equal(20, current.DailyNewTarget);
            Assert.Equal(82, current.SessionWordLimit);
        }

        [Fact]
        public async Task Reject_EnglishReviewChange_LeavesBothLanguagesUnchanged()
        {
            using var environment = await MemorySeedTestEnvironment.CreateAsync();
            var requests = environment.Provider.GetRequiredService<IPendingPlanRequests>();
            var approvals = environment.Provider.GetRequiredService<IPendingPlanApprovals>();
            var editor = environment.Provider.GetRequiredService<IReviewPlanReader>();
            var pending = await requests.SubmitAsync(ReviewRequest(39), CancellationToken);
            Assert.NotEqual(Guid.Empty, pending.RequestId);

            Assert.Equal(PlanChangeStatus.Rejected, (await approvals.RejectAsync(pending.RequestId, CancellationToken))?.Status);
            Assert.Equal(PlanChangeStatus.Rejected, (await approvals.RejectAsync(pending.RequestId, CancellationToken))?.Status);
            Assert.Equal(PlanChangeStatus.Rejected, (await approvals.ApplyAsync(pending.RequestId, CancellationToken))?.Status);
            Assert.Equal(20, (await editor.LoadAsync(LearningLanguage.English, CancellationToken)).DailyReviewTarget);
            Assert.Equal(20, (await editor.LoadAsync(LearningLanguage.Japanese, CancellationToken)).DailyReviewTarget);
        }

        [Fact]
        public async Task Apply_CompetingRequests_OnlyOneCommits()
        {
            using var environment = await MemorySeedTestEnvironment.CreateAsync();
            var requests = environment.Provider.GetRequiredService<IPendingPlanRequests>();
            var approvals = environment.Provider.GetRequiredService<IPendingPlanApprovals>();
            var first = await requests.SubmitAsync(ReviewRequest(38), CancellationToken);
            var second = await requests.SubmitAsync(ReviewRequest(39), CancellationToken);
            Assert.NotEqual(first.RequestId, second.RequestId);

            var results = await Task.WhenAll(
                Task.Run(() => approvals.ApplyAsync(first.RequestId, CancellationToken), CancellationToken),
                Task.Run(() => approvals.ApplyAsync(second.RequestId, CancellationToken), CancellationToken));

            Assert.Single(results, result => result?.Status == PlanChangeStatus.Applied);
            Assert.Single(results, result => result?.Status == PlanChangeStatus.Conflict);
            var editor = environment.Provider.GetRequiredService<IReviewPlanReader>();
            var winner = results[0]?.Status == PlanChangeStatus.Applied ? 38 : 39;
            Assert.Equal(winner, (await editor.LoadAsync(LearningLanguage.English, CancellationToken)).DailyReviewTarget);
            Assert.Equal(20, (await editor.LoadAsync(LearningLanguage.Japanese, CancellationToken)).DailyReviewTarget);
        }

        [Fact]
        public async Task Apply_WhenDecisionWriteFails_RollsBackPlanAndCanRetry()
        {
            using var environment = await MemorySeedTestEnvironment.CreateAsync();
            var requests = environment.Provider.GetRequiredService<IPendingPlanRequests>();
            var approvals = environment.Provider.GetRequiredService<IPendingPlanApprovals>();
            var editor = environment.Provider.GetRequiredService<ILearningPlanEditor>();
            var pending = await requests.SubmitAsync(LearningRequest(31), CancellationToken);
            Assert.NotEqual(Guid.Empty, pending.RequestId);
            await using var connection = environment.Connections.CreateConnection();
            await connection.OpenAsync(CancellationToken);
            await connection.ExecuteAsync("""
                CREATE TRIGGER TestFailDecision BEFORE UPDATE ON PendingPlanChanges
                WHEN NEW.Status = 'Applied' BEGIN SELECT RAISE(ABORT, '测试审批写入失败'); END;
                """);

            await Assert.ThrowsAsync<SqliteException>(() => approvals.ApplyAsync(pending.RequestId, CancellationToken));
            Assert.Equal(20, (await editor.LoadAsync(LearningLanguage.Japanese, CancellationToken)).DailyNewTarget);
            Assert.Equal(PlanChangeStatus.Pending, (await requests.GetAsync(pending.RequestId, CancellationToken))?.Status);
            await connection.ExecuteAsync("DROP TRIGGER TestFailDecision;");
            Assert.Equal(PlanChangeStatus.Applied, (await approvals.ApplyAsync(pending.RequestId, CancellationToken))?.Status);
        }

        [Fact]
        public async Task Submit_InvalidCountOrForeignForm_CreatesNoRequests()
        {
            using var environment = await MemorySeedTestEnvironment.CreateAsync();
            var requests = environment.Provider.GetRequiredService<IPendingPlanRequests>();
            var approvals = environment.Provider.GetRequiredService<IPendingPlanApprovals>();

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => requests.SubmitAsync(LearningRequest(501), CancellationToken));
            await Assert.ThrowsAnyAsync<ArgumentException>(() =>
                requests.SubmitAsync(ReviewRequest(39) with { FormCodes = ["Dictionary"] }, CancellationToken));
            await Assert.ThrowsAnyAsync<ArgumentException>(() =>
                requests.SubmitAsync(ReviewRequest(39) with { RangeMode = ReviewRangeMode.Selected, WordGroupIds = ["missing"] }, CancellationToken));
            Assert.Empty(await approvals.ListAsync(CancellationToken));
        }

        private static SaveLearningPlanRequestDto LearningRequest(int target)
        {
            return new SaveLearningPlanRequestDto(LearningLanguage.Japanese, target, 20,
                LearningSelectionMode.Random, EnglishFormLabelMode.GrammarName, null,
                ["Dictionary"], [LearningChannel.MeaningWriting], [LearningOutputMode.Kana]);
        }

        private static SaveReviewPlanRequestDto ReviewRequest(int target)
        {
            return new SaveReviewPlanRequestDto(LearningLanguage.English, target, 20,
                ReviewRangeMode.All, [], ["Base"], [LearningChannel.MeaningWriting],
                [LearningOutputMode.Latin], EnglishFormLabelMode.GrammarName, null);
        }

        private static async Task<ServiceProvider> CreateHostAsync(string path)
        {
            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
            services.AddDictationDataAccess(path).AddDictationCore();
            var provider = services.BuildServiceProvider();
            try
            {
                provider.GetRequiredService<ApplicationPaths>().EnsureRuntimeDirectories();
                await provider.GetRequiredService<SchemaMigrationRunner>().MigrateAsync(CancellationToken);
                return provider;
            }
            catch
            {
                await provider.DisposeAsync();
                throw;
            }
        }
    }
}
