using System.Globalization;
using Dapper;
using Dictation.DataAccess.Mistakes;
using Dictation.DataAccess.Review;
using Dictation.DataAccess.Runtime;

namespace Dictation.DataAccess.Statistics
{
    /// <summary>在同一 SQLite 只读快照中读取学习报告需要的事实。</summary>
    public sealed class LanguageStatisticsSnapshotDataAccessor(SqliteConnectionFactory connections, ReviewLibraryDataAccessor library)
    {
        /// <summary>固定数据库快照和本地日期，物化全部查询结果后释放事务。</summary>
        public async Task<LanguageStatisticsSnapshotPo> LoadAsync(string language, TimeProvider clock,
            CancellationToken cancellationToken = default)
        {
            if (language is not ("Japanese" or "English")) throw new ArgumentOutOfRangeException(nameof(language));
            ArgumentNullException.ThrowIfNull(clock);
            cancellationToken.ThrowIfCancellationRequested();

            await using var connection = connections.CreateConnection();
            await connection.OpenAsync(cancellationToken);
            await using var transaction = connection.BeginTransaction(deferred: true);
            // SQLite 在第一次实际读取时固定延迟事务的快照。先固定快照，再记录时间并换算查询日期。
            await connection.ExecuteScalarAsync<long>(new CommandDefinition("SELECT COUNT(*) FROM sqlite_schema;",
                transaction: transaction, cancellationToken: cancellationToken));
            var asOfUtc = clock.GetUtcNow().ToUniversalTime();
            var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(asOfUtc, clock.LocalTimeZone).DateTime);
            var dateKey = localDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            var reviewed = await library.ReadAsync(connection, transaction, language, cancellationToken);
            var learned = await LearningStatisticsDataAccessor.ReadAsync(connection, transaction, language, dateKey, cancellationToken);
            var daily = await DailyCheckInDataAccessor.ReadCompletionCountsAsync(connection, transaction, language, dateKey, cancellationToken);
            var mistakes = await WrongAnswerDataAccessor.ReadAsync(connection, transaction, language, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(asOfUtc, localDate, learned, daily, reviewed, mistakes);
        }
    }
}
