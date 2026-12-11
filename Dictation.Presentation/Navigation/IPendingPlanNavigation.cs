using Dictation.Core.Approvals;
using Dictation.Core.Configuration;

namespace Dictation.Presentation.Navigation
{
    /// <summary>从设置打开计划和导入请求的审核入口。</summary>
    public interface IPendingPlanNavigation
    {
        Task OpenPendingPlansAsync(LearningLanguage importLanguage, CancellationToken cancellationToken = default);
        void NotifyPlanApplied(PlanChangeKind kind, LearningLanguage language);
    }
}
