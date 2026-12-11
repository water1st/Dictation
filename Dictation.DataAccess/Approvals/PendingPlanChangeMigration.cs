using Dictation.DataAccess.Runtime;

namespace Dictation.DataAccess.Approvals
{
    /// <summary>为学习与复习计划增加独立的审批记录。</summary>
    internal static class PendingPlanChangeMigration
    {
        internal static SchemaMigration Definition { get; } = new(16, "保存计划待审批请求",
            """
            CREATE TABLE PendingPlanChanges (
                RequestId TEXT NOT NULL PRIMARY KEY,
                Kind TEXT NOT NULL CHECK (Kind IN ('Learning', 'Review')),
                Language TEXT NOT NULL CHECK (Language IN ('Japanese', 'English')),
                Source TEXT NOT NULL CHECK (Source = 'MCP'),
                Status TEXT NOT NULL CHECK (Status IN ('Pending', 'Applied', 'Rejected', 'Conflict')),
                BaselineJson TEXT NOT NULL CHECK (json_valid(BaselineJson)),
                ProposalJson TEXT NOT NULL CHECK (json_valid(ProposalJson)),
                ChangesJson TEXT NOT NULL CHECK (json_valid(ChangesJson)),
                RequestedAtUtc TEXT NOT NULL,
                DecidedAtUtc TEXT NULL,
                CHECK ((Status = 'Pending') = (DecidedAtUtc IS NULL))
            );
            CREATE INDEX IX_PendingPlanChanges_RequestedAt ON PendingPlanChanges (RequestedAtUtc DESC, RequestId);
            CREATE INDEX IX_PendingPlanChanges_PendingTarget ON PendingPlanChanges (Kind, Language) WHERE Status = 'Pending';
            """);
    }
}
