namespace Dictation.Core.Approvals
{
    /// <summary>计划变更的请求标识、审批状态及提交时的差异。</summary>
    public sealed record PendingPlanChangeDto(
        Guid RequestId,
        PlanChangeStatus Status,
        string Source,
        DateTimeOffset RequestedAtUtc,
        DateTimeOffset? DecidedAtUtc,
        PendingPlanChangePreviewDto Preview);
}
