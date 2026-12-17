using Dapper;
using Microsoft.Data.Sqlite;

namespace Dictation.DataAccess.Lexicon
{
    /// <summary>
    /// 提供词库 LIKE 转义、结构版本检查和查询异常包装。
    /// </summary>
    internal static class LexiconSqliteQuerySupport
    {
        /// <summary>
        /// SQLite 的 LIKE 默认只折叠 ASCII 大小写，发行库的词形索引使用二进制排序。
        /// 展开前三个 ASCII 字母的大小写，最多八段，其余部分仍由原谓词核对。
        /// </summary>
        public static string GetPrefixes(string query)
        {
            var positions = new List<int>(3);
            var length = query.Length;
            for (var i = 0; i < query.Length; i++)
            {
                if (!char.IsAsciiLetter(query[i]))
                {
                    continue;
                }

                if (positions.Count == 3)
                {
                    length = i;
                    break;
                }

                positions.Add(i);
            }

            var prefixes = new string[1 << positions.Count];
            var buffer = query[..length].ToCharArray();
            for (var mask = 0; mask < prefixes.Length; mask++)
            {
                for (var bit = 0; bit < positions.Count; bit++)
                {
                    var index = positions[bit];
                    buffer[index] = (mask & (1 << bit)) == 0
                        ? char.ToLowerInvariant(query[index])
                        : char.ToUpperInvariant(query[index]);
                }

                prefixes[mask] = new string(buffer);
            }

            return System.Text.Json.JsonSerializer.Serialize(prefixes);
        }

        // UTF-8 的合法后续字节均小于 FF，因此上界覆盖该前缀的全部写法。
        public const string PrefixFilter = """
            Surface >= Prefixes.value AND Surface < CAST(Prefixes.value || x'FF' AS TEXT)
            """;

        /// <summary>
        /// 转义 LIKE 模式的反斜杠、百分号和下划线，按字面检索用户输入。
        /// </summary>
        /// <param name="value">需要按字面匹配的原始文本。</param>
        /// <returns>可配合反斜杠 ESCAPE 子句使用的字面模式。</returns>
        public static string EscapeLikePattern(string value)
        {
            ArgumentNullException.ThrowIfNull(value);
            return value
                .Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("%", "\\%", StringComparison.Ordinal)
                .Replace("_", "\\_", StringComparison.Ordinal);
        }

        /// <summary>
        /// 读取词库元数据，拒绝缺失或不受支持的结构版本。
        /// </summary>
        /// <param name="connection">调用方已打开且负责释放的连接。</param>
        /// <param name="languageName">错误说明中使用的语言名称。</param>
        /// <param name="cancellationToken">取消数据库操作的令牌；取消异常保持原样传播。</param>
        public static async Task EnsureSchemaVersionAsync(
            SqliteConnection connection,
            string languageName,
            CancellationToken cancellationToken)
        {
            var schemaVersion = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT Value FROM BuildMetadata WHERE Key = 'schema_version' LIMIT 1;",
                cancellationToken: cancellationToken));
            if (!string.Equals(schemaVersion, "2", StringComparison.Ordinal))
            {
                var reason = new InvalidOperationException(
                    $"schema_version={schemaVersion ?? "(缺失)"}，要求为 2。");
                throw new LexiconDataAccessException(
                    $"{languageName}词库 schema_version 必须为 2。",
                    reason);
            }
        }

        /// <summary>
        /// 包装查询异常，保留语言上下文及原始原因。
        /// </summary>
        /// <param name="languageName">错误说明中使用的语言名称。</param>
        /// <param name="exception">需要保留的原始查询异常。</param>
        /// <returns>包含原始异常的词库访问异常。</returns>
        public static LexiconDataAccessException WrapQueryFailure(
            string languageName,
            Exception exception)
        {
            return new LexiconDataAccessException(
                $"读取{languageName}词库失败。",
                exception);
        }
    }
}
