namespace Dictation.Core.Approvals
{
    /// <summary>供桌面审批界面读取和决定计划变更。</summary>
    public interface IPendingPlanApprovals
    {
        Task<IReadOnlyList<PendingPlanChangeDto>> ListAsync(CancellationToken cancellationToken = default);
        Task<PendingPlanChangeDto?> ApplyAsync(Guid requestId, CancellationToken cancellationToken = default);
        Task<PendingPlanChangeDto?> RejectAsync(Guid requestId, CancellationToken cancellationToken = default);
    }
}
