using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Dictation.Presentation.Navigation;
using Dictation.Core.Configuration;
using Dictation.Core.Importing;
using Dictation.Core.Lexicon;

namespace Dictation.Presentation.ViewModels
{
    /// <summary>
    /// 管理查词页面的语言初始化、词库检索结果，以及所选义项进入导入收件箱的交互状态。
    /// </summary>
    public sealed class LexiconLookupViewModel : INotifyPropertyChanged
    {
        private const string QueryPrompt = "请输入要查询的词语。";
        private readonly ILexiconSearch lexiconSearch;
        private LearningLanguage selectedLanguage;
        private string query = string.Empty;
        private LexiconLookupResultDto? selectedResult;
        private string? errorMessage;
        private string emptyStateText = QueryPrompt;
        private readonly SemaphoreSlim searchGate = new(1, 1);
        private readonly HashSet<string> sourceIds = new(StringComparer.Ordinal);
        private CancellationTokenSource? debounce;
        private CancellationTokenSource? pending;
        private Task currentSearch = Task.CompletedTask;
        private int nextOffset;
        private bool retryInbox;
        private bool active = true;
        private int searchRevision;
        private bool isResultDropDownOpen;
        private bool isInitialized;
        private readonly IImportStaging importStaging;
        private readonly IBackNavigation backNavigation;
        private double scrollOffset;
        private string? lastSuccessfulSourceText;
        private string? importStatusMessage;
        private string? importErrorMessage;

        /// <summary>
        /// 初始化查词页面视图模型并创建页面命令。
        /// </summary>
        /// <param name="lexiconSearch">用于按当前语言执行词库检索的能力。</param>
        /// <param name="importStaging">用于将所选义项的完整词组暂存到导入收件箱的能力。</param>
        /// <param name="backNavigation">用于返回上一页面的导航能力。</param>
        public LexiconLookupViewModel(
            ILexiconSearch lexiconSearch,
            IImportStaging importStaging,
            IBackNavigation backNavigation)
        {
            this.lexiconSearch = lexiconSearch
                ?? throw new ArgumentNullException(nameof(lexiconSearch));
            this.importStaging = importStaging
                ?? throw new ArgumentNullException(nameof(importStaging));
            this.backNavigation = backNavigation
                ?? throw new ArgumentNullException(nameof(backNavigation));
            Results = new ObservableCollection<LexiconLookupResultDto>();
            SearchCommand = new AsyncCommand(() => SearchAsync());
            RetryCommand = new AsyncCommand(() => retryInbox ? OpenInboxAsync() : SearchAsync());
            OpenInboxCommand = new AsyncCommand(OpenInboxAsync, () => this.backNavigation is IHomeNavigation);
            BackCommand = new AsyncCommand(() => this.backNavigation.GoBackAsync());
            StageSelectedCommand = new AsyncCommand(async () =>
            {
                await StageSelectedAsync();
            });
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public LearningLanguage SelectedLanguage
        {
            get
            {
                EnsureInitialized();
                return selectedLanguage;
            }
            private set
            {
                if (selectedLanguage == value)
                {
                    return;
                }

                selectedLanguage = value;
                OnPropertyChanged();
            }
        }

        public string WindowTitle => isInitialized
            ? selectedLanguage == LearningLanguage.Japanese ? "日语查词" : "英语查词"
            : "查词";

        public string Query
        {
            get => query;
            set
            {
                var nextValue = value ?? string.Empty;
                if (query == nextValue)
                {
                    return;
                }

                query = nextValue;
                ResetSearchState();
                OnPropertyChanged();
                ScheduleSearch();
            }
        }

        public ObservableCollection<LexiconLookupResultDto> Results { get; }

        public LexiconLookupResultDto? SelectedResult
        {
            get => selectedResult;
            set
            {
                if (ReferenceEquals(selectedResult, value))
                {
                    return;
                }

                selectedResult = value;
                ScrollOffset = 0;
                ImportStatusMessage = null;
                ImportErrorMessage = null;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanStageSelected));
                OnPropertyChanged(nameof(FormRows));
                OnPropertyChanged(nameof(Attributes));
                if (value is not null)
                {
                    IsResultDropDownOpen = false;
                }
            }
        }

        public ICommand SearchCommand { get; }

        public string SurfaceHeading => selectedLanguage == LearningLanguage.Japanese ? "汉字写法" : "拼写";

        public string DetailHeading => selectedLanguage == LearningLanguage.Japanese ? "假名" : "来源";

        public IReadOnlyList<LookupFormRow> FormRows => LookupFormRow.Create(selectedResult);

        public IEnumerable<string> Attributes => selectedResult is null
            ? Array.Empty<string>()
            : selectedResult.AttributeLabel.Split('；').Prepend(selectedResult.PartOfSpeechLabel).Distinct();

        public ICommand RetryCommand { get; }

        public ICommand OpenInboxCommand { get; }

        private async Task OpenInboxAsync()
        {
            if (backNavigation is IHomeNavigation navigation)
            {
                try
                {
                    retryInbox = false;
                    ErrorMessage = null;
                    await navigation.OpenImportInboxAsync(SelectedLanguage);
                }
                catch (Exception exception)
                {
                    retryInbox = true;
                    ErrorMessage = $"打开收件箱失败：{exception.Message}";
                }
            }
        }

        public ICommand BackCommand { get; }

        public ICommand StageSelectedCommand { get; }

        public double ScrollOffset
        {
            get => scrollOffset;
            set
            {
                if (scrollOffset == value)
                {
                    return;
                }

                scrollOffset = value;
                OnPropertyChanged();
            }
        }

        public bool CanStageSelected => isInitialized
            && selectedResult is not null
            && Results.Contains(selectedResult)
            && !string.IsNullOrWhiteSpace(lastSuccessfulSourceText);

        public string? ImportStatusMessage
        {
            get => importStatusMessage;
            private set
            {
                if (importStatusMessage == value)
                {
                    return;
                }

                importStatusMessage = value;
                OnPropertyChanged();
            }
        }

        public string? ImportErrorMessage
        {
            get => importErrorMessage;
            private set
            {
                if (importErrorMessage == value)
                {
                    return;
                }

                importErrorMessage = value;
                OnPropertyChanged();
            }
        }

        public string? ErrorMessage
        {
            get => errorMessage;
            private set
            {
                if (errorMessage == value)
                {
                    return;
                }

                errorMessage = value;
                OnPropertyChanged();
            }
        }

        public string EmptyStateText
        {
            get => emptyStateText;
            private set
            {
                if (emptyStateText == value)
                {
                    return;
                }

                emptyStateText = value;
                OnPropertyChanged();
            }
        }

        public bool IsResultDropDownOpen
        {
            get => isResultDropDownOpen;
            set
            {
                var shouldOpen = value && Results.Count > 0;
                if (isResultDropDownOpen == shouldOpen)
                {
                    return;
                }

                isResultDropDownOpen = shouldOpen;
                OnPropertyChanged();
            }
        }

        /// <summary>
        /// 为查词页面绑定唯一的学习语言；初始化后不允许切换语言。
        /// </summary>
        /// <param name="language">本页面要查询的学习语言。</param>
        public void Initialize(LearningLanguage language)
        {
            ValidateLanguage(language);
            if (isInitialized)
            {
                throw new InvalidOperationException("查词窗口已经初始化，不能重复初始化语言。");
            }

            selectedLanguage = language;
            isInitialized = true;
            OnPropertyChanged(nameof(SurfaceHeading));
            OnPropertyChanged(nameof(DetailHeading));
            OnPropertyChanged(nameof(SelectedLanguage));
            OnPropertyChanged(nameof(WindowTitle));
            OnPropertyChanged(nameof(CanStageSelected));
            ScheduleSearch();
        }

        /// <summary>
        /// 回车和自动检索共享同一批请求，回车只跳过尚未结束的等待。
        /// </summary>
        public Task SearchAsync(CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            cancellationToken.ThrowIfCancellationRequested();
            debounce?.Cancel();
            if (!active || string.IsNullOrWhiteSpace(Query))
            {
                return Task.CompletedTask;
            }

            if (!currentSearch.IsCompleted)
            {
                return currentSearch;
            }

            if (nextOffset > 0)
            {
                return ErrorMessage is null ? Task.CompletedTask : LoadMoreAsync();
            }

            currentSearch = ReadPageAsync(10, cancellationToken);
            return currentSearch;
        }

        public bool HasMore { get; private set; }

        public bool IsBusy => pending is not null;

        internal Task LoadMoreAsync()
        {
            if (!active || !HasMore || !currentSearch.IsCompleted)
            {
                return currentSearch;
            }

            currentSearch = ReadPageAsync(20, CancellationToken.None);
            return currentSearch;
        }

        internal void Deactivate()
        {
            active = false;
            CancelSearch();
            EmptyStateText = Results.Count == 0 ? QueryPrompt : string.Empty;
        }

        internal void Activate()
        {
            if (!active)
            {
                active = true;
                ScheduleSearch();
            }
        }

        private void ScheduleSearch()
        {
            if (active && isInitialized && Results.Count == 0 && !string.IsNullOrWhiteSpace(Query))
            {
                debounce = new CancellationTokenSource();
                _ = WaitForInputAsync(debounce);
            }
        }

        private async Task WaitForInputAsync(CancellationTokenSource delay)
        {
            try
            {
                await Task.Delay(200, delay.Token);
                if (!delay.IsCancellationRequested)
                {
                    debounce = null;
                    await SearchAsync();
                }
            }
            catch (OperationCanceledException) when (delay.IsCancellationRequested)
            {
            }
            finally
            {
                if (ReferenceEquals(debounce, delay))
                {
                    debounce = null;
                }

                delay.Dispose();
            }
        }

        private async Task ReadPageAsync(int limit, CancellationToken cancellationToken)
        {
            var revision = searchRevision;
            var offset = nextOffset;
            var text = Query.Trim();
            using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            pending = operation;
            OnPropertyChanged(nameof(IsBusy));
            retryInbox = false;
            ErrorMessage = null;
            EmptyStateText = offset == 0 ? "正在查词…" : "正在加载更多…";
            try
            {
                // 旧查询可能尚未退出 SQLite。取消排队的中间值，只让最新请求取得执行权。
                await searchGate.WaitAsync(operation.Token);
                IReadOnlyList<LexiconLookupResultDto> page;
                try
                {
                    var request = new LexiconSearchRequestDto(selectedLanguage, text, limit, offset);
                    page = await Task.Run(() => lexiconSearch.SearchAsync(request, operation.Token), operation.Token);
                }
                finally
                {
                    searchGate.Release();
                }

                operation.Token.ThrowIfCancellationRequested();
                if (revision != searchRevision)
                {
                    return;
                }

                nextOffset += page.Count;
                HasMore = page.Count == limit;
                OnPropertyChanged(nameof(HasMore));
                foreach (var result in page)
                {
                    if (sourceIds.Add(result.SourceSenseId))
                    {
                        Results.Add(result);
                    }
                }

                if (Results.Count == 0)
                {
                    EmptyStateText = "未找到匹配词条。";
                    return;
                }

                if (offset == 0)
                {
                    lastSuccessfulSourceText = text.Normalize(System.Text.NormalizationForm.FormC);
                    SelectedResult = Results[0];
                }

                EmptyStateText = string.Empty;
            }
            catch (OperationCanceledException) when (revision != searchRevision)
            {
                // 编辑、清空或离页已使本次结果失效。
            }
            catch (OperationCanceledException)
            {
                EmptyStateText = QueryPrompt;
                throw;
            }
            catch (Exception exception)
            {
                if (revision == searchRevision)
                {
                    ErrorMessage = $"查词失败：{exception.Message}";
                    EmptyStateText = offset == 0 ? "暂时无法显示结果。" : "加载更多失败，已保留当前结果。";
                }
            }
            finally
            {
                if (revision == searchRevision)
                {
                    pending = null;
                    OnPropertyChanged(nameof(IsBusy));
                }
            }
        }

        /// <summary>
        /// 将最近一次成功查询中选定的来源义项整组暂存到导入收件箱。
        /// </summary>
        /// <param name="cancellationToken">取消暂存操作的令牌。</param>
        /// <returns>暂存成功时返回批次结果；没有有效选择或业务操作失败时返回 <see langword="null"/>。</returns>
        public async Task<StageImportBatchResultDto?> StageSelectedAsync(
            CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            ImportStatusMessage = null;
            ImportErrorMessage = null;
            cancellationToken.ThrowIfCancellationRequested();

            var selection = selectedResult;
            var sourceText = lastSuccessfulSourceText;
            var revision = searchRevision;
            if (selection is null || sourceText is null || !CanStageSelected)
            {
                ImportErrorMessage = "请选择一个查词结果后再加入导入收件箱。";
                return null;
            }

            try
            {
                var result = await importStaging.StageAsync(
                    new StageImportBatchRequestDto(
                        selectedLanguage,
                        ImportSourceKind.Manual,
                        new[]
                        {
                            new ImportSelectionDto(
                                sourceText,
                                selection.SourceSenseId)
                        }),
                    cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (revision != searchRevision || !ReferenceEquals(selection, selectedResult))
                {
                    return result;
                }

                ImportStatusMessage = result switch
                {
                    { AddedCount: > 0, DuplicateCount: > 0 }
                        => $"已加入导入收件箱：新增 {result.AddedCount} 项，忽略重复 {result.DuplicateCount} 项。",
                    { DuplicateCount: > 0 }
                        => "词组已存在，未重复添加。",
                    _ => $"已加入导入收件箱：新增 {result.AddedCount} 项。"
                };
                return result;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                if (revision == searchRevision && ReferenceEquals(selection, selectedResult))
                {
                    ImportErrorMessage = $"加入导入收件箱失败：{exception.Message}";
                }

                return null;
            }
        }

        private void CancelSearch()
        {
            searchRevision++;
            debounce?.Cancel();
            pending?.Cancel();
            pending = null;
            currentSearch = Task.CompletedTask;
            OnPropertyChanged(nameof(IsBusy));
        }

        private void ResetSearchState()
        {
            CancelSearch();
            retryInbox = false;
            sourceIds.Clear();
            nextOffset = 0;
            HasMore = false;
            OnPropertyChanged(nameof(HasMore));
            IsResultDropDownOpen = false;
            lastSuccessfulSourceText = null;
            SelectedResult = null;
            Results.Clear();
            ScrollOffset = 0;
            ErrorMessage = null;
            ImportStatusMessage = null;
            ImportErrorMessage = null;
            EmptyStateText = QueryPrompt;
        }

        private void EnsureInitialized()
        {
            if (!isInitialized)
            {
                throw new InvalidOperationException("查词窗口尚未初始化语言。");
            }
        }

        private static void ValidateLanguage(LearningLanguage language)
        {
            if (language is not (LearningLanguage.Japanese or LearningLanguage.English))
            {
                throw new ArgumentOutOfRangeException(nameof(language), language, "查词语言值无效。");
            }
        }

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
