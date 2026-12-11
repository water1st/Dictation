using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Dictation.Core.Configuration;

namespace Dictation.Core.Statistics
{
    /// <summary>将固定的学习报告快照转换成用户选择的文件格式。</summary>
    public static class LearningReportFormatter
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            Converters = { new JsonStringEnumConverter<LearningLanguage>() }
        };

        /// <summary>从同一份快照生成 JSON 或 Markdown 文本。</summary>
        public static string Format(LearningReportSnapshot snapshot, LearningReportFormat format)
        {
            ArgumentNullException.ThrowIfNull(snapshot);

            return format switch
            {
                LearningReportFormat.Json => JsonSerializer.Serialize(snapshot, JsonOptions),
                LearningReportFormat.Markdown => ToMarkdown(snapshot),
                _ => throw new ArgumentOutOfRangeException(nameof(format))
            };
        }

        private static string ToMarkdown(LearningReportSnapshot report)
        {
            var text = new StringBuilder();
            var language = report.Language == LearningLanguage.Japanese ? "日语" : "英语";
            text.AppendLine("# 学习报告").AppendLine()
                .AppendLine($"- 语言：{language}")
                .AppendLine(Invariant, $"- 统计快照（AsOfUtc）：{report.AsOfUtc:O}")
                .AppendLine(Invariant, $"- 本地日期：{report.LocalDate:yyyy-MM-dd}（UTC{report.AsOfLocal:zzz}）")
                .AppendLine().AppendLine("## 词汇进度").AppendLine()
                .AppendLine("| 指标 | 词组数 |")
                .AppendLine("| --- | ---: |")
                .AppendLine(Invariant, $"| 累计已学 | {report.LearnedGroupCount} |")
                .AppendLine(Invariant, $"| 今日学习 | {report.TodayLearnedGroupCount} |")
                .AppendLine(Invariant, $"| 今日复习 | {report.TodayReviewedGroupCount} |")
                .AppendLine(Invariant, $"| 待初测 | {report.PendingTestGroupCount} |")
                .AppendLine(Invariant, $"| 已逾期 | {report.OverdueGroupCount} |")
                .AppendLine().AppendLine("## 累计易错词组").AppendLine();

            if (report.TopMistakes.Count == 0)
            {
                text.AppendLine("无记录。");
            }
            else
            {
                text.AppendLine("| 词头 | 释义 | 错误次数 |")
                    .AppendLine("| --- | --- | ---: |");
                foreach (var mistake in report.TopMistakes)
                {
                    text.AppendLine(Invariant, $"| {EscapeCell(mistake.Headword)} | {EscapeCell(mistake.Meanings)} | {mistake.ErrorCount} |");
                }
            }

            text.AppendLine().AppendLine("## 未来 30 日预计保持率").AppendLine()
                .AppendLine("FSRS 假定不再复习时的预测值，以百分比显示。该指标没有实测值。").AppendLine();
            AppendTrend(text, report.RetentionTrend, "预计保持率", value => (value * 100).ToString("0.##", Invariant) + "%");
            text.AppendLine().AppendLine("## 未来 14 日到期趋势").AppendLine()
                .AppendLine("按词组首次到期日期预计，待初测和已逾期词组单列。").AppendLine();
            AppendTrend(text, report.DueTrend, "预计到期词组数", value => value.ToString("0", Invariant));
            return text.ToString();
        }

        private static void AppendTrend(StringBuilder text, IReadOnlyList<LearningReportTrendPoint> trend,
            string heading, Func<double, string> format)
        {
            if (trend.Count == 0)
            {
                text.AppendLine("无记录。");
                return;
            }

            text.AppendLine($"| 本地日期 | {heading} |")
                .AppendLine("| --- | ---: |");
            foreach (var point in trend)
            {
                var value = point.Value is double number ? format(number) : "无记录";
                text.AppendLine(Invariant, $"| {point.Date:yyyy-MM-dd} | {value} |");
            }
        }

        private static string EscapeCell(string value)
        {
            var text = new StringBuilder(value.Length);
            foreach (var character in value.ReplaceLineEndings(" "))
            {
                text.Append(character switch
                {
                    '&' => "&amp;",
                    '<' => "&lt;",
                    '>' => "&gt;",
                    '\\' or '|' or '`' or '*' or '_' or '[' or ']' or '~' => "\\" + character,
                    _ => character.ToString()
                });
            }
            return text.ToString();
        }
    }
}
