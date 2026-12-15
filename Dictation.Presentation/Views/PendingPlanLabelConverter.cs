using System.Globalization;
using System.Windows.Data;
using Dictation.Core.Approvals;
using Dictation.Core.Configuration;

namespace Dictation.Presentation.Views
{
    /// <summary>将审批状态和计划字段转换为界面名称。</summary>
    public sealed class PendingPlanLabelConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value switch
            {
                PlanChangeKind.Learning => "学习计划",
                PlanChangeKind.Review => "复习计划",
                LearningLanguage.Japanese => "日语",
                LearningLanguage.English => "英语",
                PlanChangeStatus.Pending => "待审批",
                PlanChangeStatus.Applied => "已应用",
                PlanChangeStatus.Rejected => "已拒绝",
                PlanChangeStatus.Conflict => "有冲突",
                "dailyNewTarget" => "每日新词目标",
                "dailyReviewTarget" => "每日复习目标",
                "sessionWordLimit" => "每次词组上限",
                "selectionMode" => "选词方式",
                "rangeMode" => "复习范围",
                "wordGroupIds" => "所选词组标识",
                "englishFormLabelMode" => "英语词形标签",
                "englishExampleSourceSenseId" => "英语示例义项",
                "formCodes" => "启用词形",
                "channels" => "练习方式",
                "outputModes" => "答案书写形式",
                _ => value.ToString() ?? string.Empty
            };
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
