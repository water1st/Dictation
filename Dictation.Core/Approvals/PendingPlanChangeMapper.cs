using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dictation.Core.Configuration;
using Dictation.Core.Learning;
using Dictation.Core.Review;
using Dictation.DataAccess.Approvals;

namespace Dictation.Core.Approvals
{
    /// <summary>在已校验的计划选项、可读差异和持久化审批记录之间转换。</summary>
    internal static class PendingPlanChangeMapper
    {
        internal static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() }
        };

        internal static SaveLearningPlanRequestDto ToRequest(LearningPlanDto plan)
        {
            return new SaveLearningPlanRequestDto(plan.Language, plan.DailyNewTarget, plan.SessionWordLimit,
                plan.SelectionMode, plan.EnglishFormLabelMode, plan.EnglishExampleSourceSenseId, plan.FormCodes,
                plan.Channels, plan.OutputModes);
        }

        internal static SaveReviewPlanRequestDto ToRequest(ReviewPlanDto plan)
        {
            return new SaveReviewPlanRequestDto(plan.Language, plan.DailyReviewTarget, plan.SessionWordLimit,
                plan.RangeMode, plan.WordGroupIds, plan.FormCodes, plan.Channels, plan.OutputModes,
                plan.EnglishFormLabelMode, plan.EnglishExampleSourceSenseId);
        }

        internal static PendingPlanChangePreviewDto CreatePreview<TRequest>(PlanChangeKind kind, LearningLanguage language,
            TRequest baseline, TRequest candidate)
        {
            var oldOptions = JsonSerializer.SerializeToElement(baseline, Options);
            var newOptions = JsonSerializer.SerializeToElement(candidate, Options);
            var differences = new List<PlanFieldChangeDto>();
            foreach (var field in newOptions.EnumerateObject())
            {
                var oldValue = oldOptions.GetProperty(field.Name);
                if (!JsonElement.DeepEquals(oldValue, field.Value))
                {
                    differences.Add(new PlanFieldChangeDto(field.Name, DisplayValue(oldValue), DisplayValue(field.Value)));
                }
            }
            return new PendingPlanChangePreviewDto(kind, language, differences.AsReadOnly());
        }

        internal static PendingPlanChangeDto ToDto(PendingPlanChangePo request)
        {
            return new PendingPlanChangeDto(Guid.Parse(request.RequestId), Enum.Parse<PlanChangeStatus>(request.Status),
                request.Source, ParseDate(request.RequestedAtUtc),
                request.DecidedAtUtc is null ? null : ParseDate(request.DecidedAtUtc),
                new PendingPlanChangePreviewDto(Enum.Parse<PlanChangeKind>(request.Kind),
                    Enum.Parse<LearningLanguage>(request.Language),
                    JsonSerializer.Deserialize<PlanFieldChangeDto[]>(request.ChangesJson, Options)
                    ?? throw new InvalidOperationException("审批记录缺少字段差异。")));
        }

        private static string DisplayValue(JsonElement value)
        {
            return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString()!,
                JsonValueKind.Null => "—",
                JsonValueKind.Array => string.Join("、", value.EnumerateArray().Select(DisplayValue)),
                _ => value.GetRawText()
            };
        }

        private static DateTimeOffset ParseDate(string value)
        {
            return DateTimeOffset.ParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        }
    }
}
