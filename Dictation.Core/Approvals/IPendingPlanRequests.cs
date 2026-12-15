using Dictation.Core.Learning;
using Dictation.Core.Review;

namespace Dictation.Core.Approvals
{
    /// <summary>提供计划变更的草案、提交和状态查询，不授予审批能力。</summary>
    public interface IPendingPlanRequests
    {
        Task<PendingPlanChangePreviewDto> PreviewAsync(SaveLearningPlanRequestDto request, CancellationToken cancellationToken = default);
        Task<PendingPlanChangePreviewDto> PreviewAsync(SaveReviewPlanRequestDto request, CancellationToken cancellationToken = default);
        Task<PendingPlanChangeDto> SubmitAsync(SaveLearningPlanRequestDto request, CancellationToken cancellationToken = default);
        Task<PendingPlanChangeDto> SubmitAsync(SaveReviewPlanRequestDto request, CancellationToken cancellationToken = default);
        Task<PendingPlanChangeDto?> GetAsync(Guid requestId, CancellationToken cancellationToken = default);
    }
}
