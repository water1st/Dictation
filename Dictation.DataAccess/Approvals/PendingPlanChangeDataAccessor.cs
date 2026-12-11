using System.Data.Common;
using System.Text.Json;
using Dapper;
using Dictation.DataAccess.Learning;
using Dictation.DataAccess.Review;
using Dictation.DataAccess.Runtime;
using Microsoft.Data.Sqlite;

namespace Dictation.DataAccess.Approvals
{
    /// <summary>在同一个 SQLite 写事务内核对基线、应用计划并记录处理结果。</summary>
    public sealed class PendingPlanChangeDataAccessor
    {
        private const string Columns = """
            RequestId, Kind, Language, Source, Status, BaselineJson, ProposalJson, ChangesJson, RequestedAtUtc, DecidedAtUtc
            """;
        private readonly SqliteConnectionFactory connectionFactory;

        public PendingPlanChangeDataAccessor(SqliteConnectionFactory connectionFactory)
        {
            this.connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
        }

        /// <summary>同一基线和同一候选计划已有待审批记录时复用其标识。</summary>
        public async Task<PendingPlanChangePo> InsertAsync(PendingPlanChangePo request, CancellationToken cancellationToken)
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(cancellationToken);
            using var transaction = connection.BeginTransaction(deferred: false);
            var existing = await connection.QuerySingleOrDefaultAsync<PendingPlanChangePo>(new CommandDefinition(
                "SELECT " + Columns + """
                 FROM PendingPlanChanges
                 WHERE Kind=@Kind AND Language=@Language AND Status='Pending'
                   AND BaselineJson=@BaselineJson AND ProposalJson=@ProposalJson
                 ORDER BY RequestedAtUtc DESC, RequestId LIMIT 1;
                """, request, transaction, cancellationToken: cancellationToken));
            if (existing is not null)
            {
                return existing;
            }

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO PendingPlanChanges
                    (RequestId, Kind, Language, Source, Status, BaselineJson, ProposalJson, ChangesJson, RequestedAtUtc)
                VALUES (@RequestId, @Kind, @Language, @Source, 'Pending', @BaselineJson, @ProposalJson, @ChangesJson, @RequestedAtUtc);
                """, request, transaction, cancellationToken: cancellationToken));
            await transaction.CommitAsync(cancellationToken);
            return request;
        }

        /// <summary>按标识读取当前记录。</summary>
        public async Task<PendingPlanChangePo?> GetAsync(string requestId, CancellationToken cancellationToken)
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(cancellationToken);
            return await ReadAsync(connection, null, requestId, cancellationToken);
        }

        /// <summary>按提交时间倒序读取审批记录。</summary>
        public async Task<IReadOnlyList<PendingPlanChangePo>> ListAsync(CancellationToken cancellationToken)
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(cancellationToken);
            return (await connection.QueryAsync<PendingPlanChangePo>(new CommandDefinition(
                "SELECT " + Columns + " FROM PendingPlanChanges ORDER BY RequestedAtUtc DESC, RequestId;",
                cancellationToken: cancellationToken))).AsList();
        }

        /// <summary>仅把待审批请求标记为已拒绝。</summary>
        public async Task<PendingPlanChangePo?> RejectAsync(string requestId, string decidedAtUtc, CancellationToken cancellationToken)
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(cancellationToken);
            using var transaction = connection.BeginTransaction(deferred: false);
            var request = await ReadAsync(connection, transaction, requestId, cancellationToken);
            if (request?.Status != "Pending")
            {
                return request;
            }

            var rejected = await SetDecisionAsync(connection, transaction, request, "Rejected", decidedAtUtc, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return rejected;
        }

        /// <summary>通过学习计划的保存路径原子地应用请求。</summary>
        public Task<PendingPlanChangePo?> ApplyAsync(string id, LearningPlanPo plan, string decidedAtUtc, CancellationToken cancellationToken)
        {
            return ApplyAsync(id, "Learning", plan.Language, plan, decidedAtUtc,
                LearningPlanDataAccessor.ReadPlanAsync, LearningPlanDataAccessor.WritePlanAsync, cancellationToken);
        }

        /// <summary>通过复习计划的保存路径原子地应用请求。</summary>
        public Task<PendingPlanChangePo?> ApplyAsync(string id, ReviewPlanPo plan, string decidedAtUtc, CancellationToken cancellationToken)
        {
            return ApplyAsync(id, "Review", plan.Language, plan, decidedAtUtc,
                ReviewPlanDataAccessor.ReadPlanAsync, ReviewPlanDataAccessor.WritePlanAsync, cancellationToken);
        }

        private async Task<PendingPlanChangePo?> ApplyAsync<TPlan>(string requestId, string kind, string language,
            TPlan proposed, string decidedAtUtc,
            Func<SqliteConnection, DbTransaction, string, CancellationToken, Task<TPlan?>> readPlan,
            Func<SqliteConnection, DbTransaction, TPlan, CancellationToken, Task> writePlan,
            CancellationToken cancellationToken) where TPlan : class
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(cancellationToken);
            // 等待其他写操作结束后再读取请求及计划，避免审批期间覆盖用户刚保存的修改。
            using var transaction = connection.BeginTransaction(deferred: false);
            var request = await ReadAsync(connection, transaction, requestId, cancellationToken);
            if (request?.Status != "Pending")
            {
                return request;
            }
            if (request.Kind != kind || request.Language != language)
            {
                throw new InvalidOperationException("审批请求与候选计划不匹配。");
            }
            var current = await readPlan(connection, transaction, language, cancellationToken);
            var status = "Conflict";
            if (JsonSerializer.Serialize(current) == request.BaselineJson)
            {
                await writePlan(connection, transaction, proposed, cancellationToken);
                status = "Applied";
            }

            var decided = await SetDecisionAsync(connection, transaction, request, status, decidedAtUtc, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return decided;
        }

        private static Task<PendingPlanChangePo?> ReadAsync(SqliteConnection connection, DbTransaction? transaction,
            string requestId, CancellationToken cancellationToken)
        {
            return connection.QuerySingleOrDefaultAsync<PendingPlanChangePo>(new CommandDefinition(
                "SELECT " + Columns + " FROM PendingPlanChanges WHERE RequestId=@RequestId;",
                new { RequestId = requestId }, transaction, cancellationToken: cancellationToken));
        }

        private static async Task<PendingPlanChangePo> SetDecisionAsync(SqliteConnection connection, DbTransaction transaction,
            PendingPlanChangePo request, string status, string decidedAtUtc, CancellationToken cancellationToken)
        {
            var changed = await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE PendingPlanChanges SET Status=@Status, DecidedAtUtc=@DecidedAtUtc
                WHERE RequestId=@RequestId AND Status='Pending';
                """, new { request.RequestId, Status = status, DecidedAtUtc = decidedAtUtc }, transaction,
                cancellationToken: cancellationToken));
            if (changed != 1)
            {
                throw new InvalidOperationException("待审批记录未能保存处理结果。");
            }
            return request with { Status = status, DecidedAtUtc = decidedAtUtc };
        }
    }
}
