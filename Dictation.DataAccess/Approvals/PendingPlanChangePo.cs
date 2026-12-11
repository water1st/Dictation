namespace Dictation.DataAccess.Approvals
{
    /// <summary>持久化审批请求、候选计划与提交时的基线。</summary>
    public sealed record PendingPlanChangePo(
        string RequestId,
        string Kind,
        string Language,
        string Source,
        string Status,
        string BaselineJson,
        string ProposalJson,
        string ChangesJson,
        string RequestedAtUtc,
        string? DecidedAtUtc);
}
