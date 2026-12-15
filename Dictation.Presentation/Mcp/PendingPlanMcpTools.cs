using System.ComponentModel;
using Dictation.Core.Approvals;
using Dictation.Core.Learning;
using Dictation.Core.Review;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Dictation.Presentation.Mcp
{
    /// <summary>仅公开计划变更的预览、提交和查询能力。</summary>
    [McpServerToolType]
    internal sealed class PendingPlanMcpTools
    {
        private readonly IPendingPlanRequests requests;

        public PendingPlanMcpTools(IPendingPlanRequests requests)
        {
            this.requests = requests ?? throw new ArgumentNullException(nameof(requests));
        }

        [McpServerTool(Name = "dictation_learning_plan_draft", ReadOnly = true, Destructive = false, OpenWorld = false)]
        [Description("用完整的候选计划预览学习计划差异。可先用 dictation_plans 读取当前设置。草案不会保存。")]
        public Task<CallToolResult> DraftLearningAsync(SaveLearningPlanRequestDto plan, CancellationToken cancellationToken)
        {
            return ExecuteAsync(async () => await requests.PreviewAsync(plan, cancellationToken));
        }

        [McpServerTool(Name = "dictation_learning_plan_submit", ReadOnly = false, Destructive = false, OpenWorld = false)]
        [Description("提交完整的学习计划候选设置，返回待审批 requestId。用户在桌面应用确认应用后，正式计划才会变化。")]
        public Task<CallToolResult> SubmitLearningAsync(SaveLearningPlanRequestDto plan, CancellationToken cancellationToken)
        {
            return ExecuteAsync(async () => await requests.SubmitAsync(plan, cancellationToken));
        }

        [McpServerTool(Name = "dictation_review_plan_draft", ReadOnly = true, Destructive = false, OpenWorld = false)]
        [Description("用完整的候选计划预览复习计划差异。全部范围使用 All 和空的 wordGroupIds。草案不会保存。")]
        public Task<CallToolResult> DraftReviewAsync(SaveReviewPlanRequestDto plan, CancellationToken cancellationToken)
        {
            return ExecuteAsync(async () => await requests.PreviewAsync(plan, cancellationToken));
        }

        [McpServerTool(Name = "dictation_review_plan_submit", ReadOnly = false, Destructive = false, OpenWorld = false)]
        [Description("提交完整的复习计划候选设置，返回待审批 requestId。提交只保存候选请求，不改变正式计划或复习记忆。")]
        public Task<CallToolResult> SubmitReviewAsync(SaveReviewPlanRequestDto plan, CancellationToken cancellationToken)
        {
            return ExecuteAsync(async () => await requests.SubmitAsync(plan, cancellationToken));
        }

        [McpServerTool(Name = "dictation_plan_change_status", ReadOnly = true, Destructive = false, OpenWorld = false)]
        [Description("按 requestId 查询计划变更的 Pending、Applied、Rejected 或 Conflict 状态。")]
        public Task<CallToolResult> StatusAsync(Guid requestId, CancellationToken cancellationToken)
        {
            return ExecuteAsync(async () => await requests.GetAsync(requestId, cancellationToken));
        }

        private static async Task<CallToolResult> ExecuteAsync(Func<Task<object?>> action)
        {
            try
            {
                var result = await action();
                return result is null
                    ? McpToolResultMapper.Error("未找到此计划变更请求。")
                    : McpToolResultMapper.Success(result);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (ArgumentException)
            {
                return McpToolResultMapper.Error("invalid_parameters：请核对计划语言、范围、数量和词形选项。");
            }
            catch (Exception)
            {
                return McpToolResultMapper.Error("business_error：无法处理计划变更请求。请在桌面应用中检查后重试。");
            }
        }
    }
}
