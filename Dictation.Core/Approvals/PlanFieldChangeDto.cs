namespace Dictation.Core.Approvals
{
    /// <summary>审批预览中一个字段的原值和候选值。</summary>
    public sealed record PlanFieldChangeDto(string Field, string OldValue, string NewValue);
}
