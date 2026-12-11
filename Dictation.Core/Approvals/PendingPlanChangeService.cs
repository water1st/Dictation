using System.Globalization;
using System.Text.Json;
using Dictation.Core.Learning;
using Dictation.Core.Review;
using Dictation.DataAccess.Approvals;
using Dictation.DataAccess.Learning;
using Dictation.DataAccess.Review;

namespace Dictation.Core.Approvals
{
    /// <summary>协调计划草案、暂存和用户审批。</summary>
    internal sealed class PendingPlanChangeService : IPendingPlanRequests, IPendingPlanApprovals
    {
        private readonly PendingPlanChangeDataAccessor changes;
        private readonly LearningPlanService learningEditor;
        private readonly ReviewPlanService reviewEditor;
        private readonly LearningPlanDataAccessor learningPlans;
        private readonly ReviewPlanDataAccessor reviewPlans;
        private readonly TimeProvider clock;

        public PendingPlanChangeService(PendingPlanChangeDataAccessor changes, LearningPlanService learningEditor,
            ReviewPlanService reviewEditor, LearningPlanDataAccessor learningPlans, ReviewPlanDataAccessor reviewPlans, TimeProvider clock)
        {
            this.changes = changes;
            this.learningEditor = learningEditor;
            this.reviewEditor = reviewEditor;
            this.learningPlans = learningPlans;
            this.reviewPlans = reviewPlans;
            this.clock = clock;
        }

        public async Task<PendingPlanChangePreviewDto> PreviewAsync(SaveLearningPlanRequestDto request, CancellationToken cancellationToken = default)
        {
            var (preview, _, _) = await PrepareAsync(request, cancellationToken);
            return preview;
        }

        public async Task<PendingPlanChangePreviewDto> PreviewAsync(SaveReviewPlanRequestDto request, CancellationToken cancellationToken = default)
        {
            var (preview, _, _) = await PrepareAsync(request, cancellationToken);
            return preview;
        }

        public async Task<PendingPlanChangeDto> SubmitAsync(SaveLearningPlanRequestDto request, CancellationToken cancellationToken = default)
        {
            var (preview, baseline, proposal) = await PrepareAsync(request, cancellationToken);
            return await InsertAsync(preview, baseline, proposal, cancellationToken);
        }

        public async Task<PendingPlanChangeDto> SubmitAsync(SaveReviewPlanRequestDto request, CancellationToken cancellationToken = default)
        {
            var (preview, baseline, proposal) = await PrepareAsync(request, cancellationToken);
            return await InsertAsync(preview, baseline, proposal, cancellationToken);
        }

        public async Task<PendingPlanChangeDto?> GetAsync(Guid requestId, CancellationToken cancellationToken = default)
        {
            return Map(await changes.GetAsync(requestId.ToString("D"), cancellationToken));
        }

        public async Task<IReadOnlyList<PendingPlanChangeDto>> ListAsync(CancellationToken cancellationToken = default)
        {
            return (await changes.ListAsync(cancellationToken)).Select(PendingPlanChangeMapper.ToDto).ToArray();
        }

        public async Task<PendingPlanChangeDto?> ApplyAsync(Guid requestId, CancellationToken cancellationToken = default)
        {
            var request = await changes.GetAsync(requestId.ToString("D"), cancellationToken);
            if (request?.Status != nameof(PlanChangeStatus.Pending))
            {
                return Map(request);
            }

            var decidedAt = FormatDate(clock.GetUtcNow());
            switch (Enum.Parse<PlanChangeKind>(request.Kind))
            {
                case PlanChangeKind.Learning:
                    var (learningPlan, _) = await learningEditor.PrepareSaveAsync(
                        ReadProposal<SaveLearningPlanRequestDto>(request), cancellationToken);
                    return Map(await changes.ApplyAsync(request.RequestId, learningPlan, decidedAt, cancellationToken));
                case PlanChangeKind.Review:
                    var (reviewPlan, _) = await reviewEditor.PrepareSaveAsync(
                        ReadProposal<SaveReviewPlanRequestDto>(request), cancellationToken);
                    return Map(await changes.ApplyAsync(request.RequestId, reviewPlan, decidedAt, cancellationToken));
                default:
                    throw new InvalidOperationException("无法识别计划审批类型。");
            }
        }

        public async Task<PendingPlanChangeDto?> RejectAsync(Guid requestId, CancellationToken cancellationToken = default)
        {
            return Map(await changes.RejectAsync(requestId.ToString("D"), FormatDate(clock.GetUtcNow()), cancellationToken));
        }

        private async Task<(PendingPlanChangePreviewDto, string, SaveLearningPlanRequestDto)> PrepareAsync(
            SaveLearningPlanRequestDto request, CancellationToken cancellationToken)
        {
            var (candidate, _) = await learningEditor.PrepareSaveAsync(request, cancellationToken);
            var stored = await learningPlans.GetPlanAsync(candidate.Language, cancellationToken);
            var current = stored is null ? learningEditor.CreateDefault(request.Language) : LearningPlanMapper.ToDto(stored, null);
            var proposal = PendingPlanChangeMapper.ToRequest(LearningPlanMapper.ToDto(candidate, null));
            var preview = PendingPlanChangeMapper.CreatePreview(PlanChangeKind.Learning, request.Language,
                PendingPlanChangeMapper.ToRequest(current), proposal);
            return (preview, JsonSerializer.Serialize(stored), proposal);
        }

        private async Task<(PendingPlanChangePreviewDto, string, SaveReviewPlanRequestDto)> PrepareAsync(
            SaveReviewPlanRequestDto request, CancellationToken cancellationToken)
        {
            var (candidate, _) = await reviewEditor.PrepareSaveAsync(request, cancellationToken);
            await reviewPlans.ValidateScopeAsync(candidate, cancellationToken);
            var stored = await reviewPlans.GetPlanAsync(candidate.Language, cancellationToken);
            var current = stored is null ? reviewEditor.CreateDefault(request.Language) : ReviewPlanMapper.ToDto(stored, null);
            var proposal = PendingPlanChangeMapper.ToRequest(ReviewPlanMapper.ToDto(candidate, null));
            var preview = PendingPlanChangeMapper.CreatePreview(PlanChangeKind.Review, request.Language,
                PendingPlanChangeMapper.ToRequest(current), proposal);
            return (preview, JsonSerializer.Serialize(stored), proposal);
        }

        private async Task<PendingPlanChangeDto> InsertAsync<TRequest>(PendingPlanChangePreviewDto preview, string baseline,
            TRequest proposal, CancellationToken cancellationToken)
        {
            var record = new PendingPlanChangePo(Guid.NewGuid().ToString("D"), preview.Kind.ToString(),
                preview.Language.ToString(), "MCP", nameof(PlanChangeStatus.Pending), baseline,
                JsonSerializer.Serialize(proposal, PendingPlanChangeMapper.Options),
                JsonSerializer.Serialize(preview.Changes, PendingPlanChangeMapper.Options), FormatDate(clock.GetUtcNow()), null);
            return PendingPlanChangeMapper.ToDto(await changes.InsertAsync(record, cancellationToken));
        }

        private static TRequest ReadProposal<TRequest>(PendingPlanChangePo request) where TRequest : class
        {
            return JsonSerializer.Deserialize<TRequest>(request.ProposalJson, PendingPlanChangeMapper.Options)
                ?? throw new InvalidOperationException("审批记录缺少候选计划。");
        }

        private static PendingPlanChangeDto? Map(PendingPlanChangePo? request)
        {
            return request is null ? null : PendingPlanChangeMapper.ToDto(request);
        }

        private static string FormatDate(DateTimeOffset value)
        {
            return value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        }
    }
}
