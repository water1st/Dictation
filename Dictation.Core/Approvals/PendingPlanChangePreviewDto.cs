using Dictation.Core.Configuration;

namespace Dictation.Core.Approvals
{
    /// <summary>未入库的计划变更预览。</summary>
    public sealed record PendingPlanChangePreviewDto(
        PlanChangeKind Kind,
        LearningLanguage Language,
        IReadOnlyList<PlanFieldChangeDto> Changes);
}
