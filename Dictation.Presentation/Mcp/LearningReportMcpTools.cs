using System.ComponentModel;
using System.Text;
using System.Text.Json;
using Dictation.Core.Configuration;
using Dictation.Core.Statistics;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Dictation.Presentation.Mcp
{
    /// <summary>通过已有 MCP 监听器提供只读学习报告。</summary>
    [McpServerToolType]
    internal sealed class LearningReportMcpTools(LearningReportService reports)
    {
        private const int MaxReportBytes = 128 * 1024;
        private const string OversizeMessage = "report_too_large：报告超过 MCP 响应上限。请在学习足迹页面导出完整文件。";

        [McpServerTool(Name = "dictation_learning_report", ReadOnly = true, Destructive = false, OpenWorld = false)]
        [Description("读取指定 Japanese 或 English 语言的学习报告。format 为 json（默认）或 markdown。保持率为 FSRS 预计值，数量按词组统计。")]
        public async Task<CallToolResult> GetAsync(LearningLanguage language, string format = "json",
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (language is not (LearningLanguage.English or LearningLanguage.Japanese))
            {
                return McpToolResultMapper.Error("invalid_parameters：language 须为 Japanese 或 English。");
            }

            var reportFormat = format?.ToLowerInvariant() switch
            {
                "json" => (LearningReportFormat?)LearningReportFormat.Json,
                "markdown" => LearningReportFormat.Markdown,
                _ => null
            };
            if (reportFormat is null)
            {
                return McpToolResultMapper.Error("invalid_parameters：format 须为 json 或 markdown。");
            }

            try
            {
                var snapshot = await reports.LoadAsync(language, cancellationToken);
                var text = LearningReportFormatter.Format(snapshot, reportFormat.Value);
                cancellationToken.ThrowIfCancellationRequested();
                if (Encoding.UTF8.GetByteCount(text) > MaxReportBytes)
                {
                    return McpToolResultMapper.Error(OversizeMessage);
                }

                var result = new CallToolResult { Content = [new TextContentBlock { Text = text }] };
                if (reportFormat == LearningReportFormat.Json)
                {
                    using var document = JsonDocument.Parse(text);
                    result.StructuredContent = document.RootElement.Clone();
                }
                return JsonSerializer.SerializeToUtf8Bytes(result).Length <= MaxReportBytes
                    ? result
                    : McpToolResultMapper.Error(OversizeMessage);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception)
            {
                return McpToolResultMapper.Error("business_error：无法生成学习报告，请在应用中检查统计后重试。");
            }
        }
    }
}
