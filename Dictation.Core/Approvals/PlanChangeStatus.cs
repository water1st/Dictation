namespace Dictation.Core.Approvals
{
    /// <summary>记录请求待审批或完成审批后的持久状态。</summary>
    public enum PlanChangeStatus
    {
        Pending,
        Applied,
        Rejected,
        Conflict
    }
}
