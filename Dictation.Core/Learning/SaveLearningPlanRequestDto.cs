using System.Text.Json.Serialization;
using Dictation.Core.Configuration;

namespace Dictation.Core.Learning
{
    /// <summary>
    /// 表示保存学习计划时提交的全部选项。
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record SaveLearningPlanRequestDto(
        [property: JsonRequired] LearningLanguage Language,
        [property: JsonRequired] int DailyNewTarget,
        [property: JsonRequired] int SessionWordLimit,
        [property: JsonRequired] LearningSelectionMode SelectionMode,
        [property: JsonRequired] EnglishFormLabelMode EnglishFormLabelMode,
        string? EnglishExampleSourceSenseId,
        [property: JsonRequired] IReadOnlyList<string> FormCodes,
        [property: JsonRequired] IReadOnlyList<LearningChannel> Channels,
        [property: JsonRequired] IReadOnlyList<LearningOutputMode> OutputModes);
}
