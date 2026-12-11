using System.Text;
using Dictation.Core.Statistics;

namespace Dictation.Presentation.Statistics
{
    /// <summary>完整写入同目录的临时文件后再替换目标，写入失败时保留旧报告。</summary>
    internal static class LearningReportFileWriter
    {
        private static readonly UTF8Encoding Utf8 = new(false, true);

        internal static bool HasExpectedExtension(string path, LearningReportFormat format) =>
            string.Equals(Path.GetExtension(path), format == LearningReportFormat.Json ? ".json" : ".md", StringComparison.OrdinalIgnoreCase);

        internal static async Task WriteAsync(string path, string content, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destination = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(destination) ?? throw new IOException("报告缺少有效的保存目录。");
            var temporary = Path.Combine(directory, $".dictation-report-{Guid.NewGuid():N}.tmp");
            var ownsTemporary = false;
            try
            {
                var bytes = Utf8.GetBytes(content);
                await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write,
                    FileShare.None, bufferSize: 4096, useAsync: true))
                {
                    ownsTemporary = true;
                    await stream.WriteAsync(bytes, cancellationToken);
                    await stream.FlushAsync(cancellationToken);
                }
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(temporary, destination, overwrite: true);
                ownsTemporary = false;
            }
            finally
            {
                if (ownsTemporary)
                {
                    try { File.Delete(temporary); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }
    }
}
