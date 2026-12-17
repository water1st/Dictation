using Dictation.Core.Lexicon;

namespace Dictation.Tests.Presentation
{
    /// <summary>记录每批请求，允许测试控制返回次序和异常。</summary>
    internal sealed class LookupSearchProbe : ILexiconSearch
    {
        public List<LexiconSearchRequestDto> Requests { get; } = new();

        public TaskCompletionSource? Gate { get; set; }

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Fail { get; set; }

        public async Task<IReadOnlyList<LexiconLookupResultDto>> SearchAsync(
            LexiconSearchRequestDto request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            var fail = Fail;
            var gate = Gate;
            Started.TrySetResult();
            if (gate is not null)
            {
                await gate.Task;
            }

            if (fail)
            {
                throw new InvalidOperationException("模拟读取失败");
            }

            return Enumerable.Range(request.Offset, request.Limit)
                .TakeWhile(index => index < 31)
                .Select(index => new LexiconLookupResultDto(
                    request.Language, index.ToString(), "source", request.Query, null, "名词", "名词",
                    false, new[] { "义项" }, Array.Empty<LexiconLookupFormDto>()))
                .ToArray();
        }
    }
}
