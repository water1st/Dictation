using System.Text.Json.Serialization;
using Dictation.Core.Configuration;
using Dictation.Core.Learning;

namespace Dictation.Core.Review
{
    /// <summary>提交独立复习计划及整组范围；范围选择不会删除未选词组。</summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record SaveReviewPlanRequestDto(
        [property: JsonRequired] LearningLanguage Language,
        [property: JsonRequired] int DailyReviewTarget,
        [property: JsonRequired] int SessionWordLimit,
        [property: JsonRequired] ReviewRangeMode RangeMode,
        [property: JsonRequired] IReadOnlyList<string> WordGroupIds,
        [property: JsonRequired] IReadOnlyList<string> FormCodes,
        [property: JsonRequired] IReadOnlyList<LearningChannel> Channels,
        [property: JsonRequired] IReadOnlyList<LearningOutputMode> OutputModes,
        [property: JsonRequired] EnglishFormLabelMode EnglishFormLabelMode,
        string? EnglishExampleSourceSenseId);
}
