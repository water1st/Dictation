using System.ComponentModel;
using System.Runtime.CompilerServices;
using Dictation.Core.Approvals;
using Dictation.Presentation.ViewModels;
using Dictation.Core.Configuration;
using Dictation.Core.Importing;
using Dictation.Presentation.Practice;
using Microsoft.Extensions.DependencyInjection;

namespace Dictation.Presentation.Navigation
{
    /// <summary>
    /// 维护单窗口页面栈、异步导航互斥与转场结束后的页面作用域释放。
    /// </summary>
    internal sealed class NavigationService :
        IHomeNavigation,
        IWorkspaceNavigation,
        ISettingsNavigation,
        IPendingPlanNavigation,
        IMcpSettingsNavigation,
        IStatisticsNavigation,
        IKanaSessionNavigation,
        IWrongAnswerNavigation,
        ILearningSessionNavigation,
        IBackNavigation,
        IImportInboxDetailNavigation,
        INavigationHost,
        IDisposable
    {
        private readonly IServiceScopeFactory scopeFactory;
        private readonly List<NavigationEntry> backStack = new();
        private readonly List<NavigationEntry> pendingDisposals = new();
        private NavigationEntry? currentEntry;
        private bool isInitialized;
        // 转场期间旧页面仍由动画使用；只有宿主确认完成后才能释放其作用域。
        private bool transitionPending;
        // 异步加载期间拒绝第二次前进或返回，避免两个完成顺序争用同一页面栈。
        private bool navigationOperationPending;
        private bool isDisposed;

        /// <summary>
        /// 维护单窗口页面栈、异步导航互斥与转场结束后的页面作用域释放。
        /// </summary>
        /// <param name="scopeFactory">为每个导航页面创建独立服务作用域的工厂。</param>
        public NavigationService(IServiceScopeFactory scopeFactory)
        {
            this.scopeFactory = scopeFactory
                ?? throw new ArgumentNullException(nameof(scopeFactory));
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public event EventHandler<NavigationTransitionEventArgs>? TransitionRequested;

        public object? CurrentPage => currentEntry?.ViewModel;

        public string PageTitle => currentEntry?.Title ?? string.Empty;

        public bool CanGoBack => backStack.Count > 0
            && !transitionPending
            && !navigationOperationPending
            && !IsApprovalPageBusy;

        private bool IsApprovalPageBusy => currentEntry?.ViewModel is PendingPlanChangesViewModel { IsBusy: true }
            or SettingsViewModel { Approvals.IsBusy: true };

        public NavigationDirection LastDirection { get; private set; } = NavigationDirection.Forward;

        /// <summary>
        /// 设置首页状态；首页由应用级单例提供，不创建页面作用域。
        /// </summary>
        /// <param name="homeViewModel">应用级首页模型。</param>
        public void InitializeHome(LandingViewModel homeViewModel)
        {
            ObjectDisposedException.ThrowIf(isDisposed, this);
            ArgumentNullException.ThrowIfNull(homeViewModel);
            if (isInitialized)
            {
                throw new InvalidOperationException("首页已经初始化，不能重复初始化。");
            }

            currentEntry = new NavigationEntry(
                homeViewModel, "首页", null, null, null);
            isInitialized = true;
            OnPropertyChanged(nameof(CurrentPage));
            OnPropertyChanged(nameof(PageTitle));
            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(LastDirection));
        }

        /// <inheritdoc />
        public Task OpenLanguageWorkspaceAsync(LearningLanguage language, CancellationToken cancellationToken = default)
        {
            ValidateLanguage(language);
            cancellationToken.ThrowIfCancellationRequested();
            if (currentEntry?.ViewModel is not LandingViewModel landing || landing.Home.SelectedLanguage != language)
                throw new InvalidOperationException("请从首页选择并保存对应语言后进入工作页。");
            if (!TryPrepareForwardNavigation()) return Task.CompletedTask;
            var home = landing.Home;
            NavigateForward(new NavigationEntry(home, language == LearningLanguage.Japanese ? "日语学习" : "英语学习",
                language, null, home.RefreshDailyProgressAsync));
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public async Task OpenSettingsAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureInitialized();
            if (transitionPending || navigationOperationPending) return;
            if (currentEntry?.ViewModel is LandingViewModel { IsSelecting: true }) return;
            if (currentEntry?.ViewModel is SettingsViewModel currentSettings)
            {
                await currentSettings.SelectSectionAsync(SettingsSection.Appearance, cancellationToken);
                return;
            }
            if (!TryPrepareForwardNavigation()) return;
            var scope = scopeFactory.CreateScope();
            try
            {
                var settings = scope.ServiceProvider.GetRequiredService<SettingsViewModel>();
                settings.Approvals.PropertyChanged += OnApprovalPageChanged;
                if (currentEntry?.Language is { } language)
                {
                    await settings.SelectTargetLanguageAsync(language);
                }
                CancelCurrentPageOperation(leavingPage: false);
                NavigateForward(new NavigationEntry(settings, "设置", null, scope, null));
            }
            catch
            {
                if (!IsScopeRetained(scope)) scope.Dispose();
                throw;
            }
        }

        /// <inheritdoc />
        public async Task OpenStatisticsAsync(LearningLanguage language, CancellationToken cancellationToken = default)
        {
            ValidateLanguage(language);
            cancellationToken.ThrowIfCancellationRequested();
            if (currentEntry?.ViewModel is not HomeViewModel home || home.SelectedLanguage != language || currentEntry.Language != language)
                throw new InvalidOperationException("请从当前语言首页进入统计。");
            if (!TryPrepareForwardNavigation()) return;
            var scope = scopeFactory.CreateScope();
            try
            {
                var viewModel = scope.ServiceProvider.GetRequiredService<StatisticsViewModel>();
                viewModel.Initialize(language);
                NavigateForward(new NavigationEntry(viewModel, viewModel.WindowTitle, language, scope, viewModel.RefreshAsync));
                await viewModel.RefreshAsync(cancellationToken);
            }
            catch
            {
                if (!IsScopeRetained(scope)) scope.Dispose();
                throw;
            }
        }

        /// <inheritdoc />
        public async Task OpenMcpSettingsAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (currentEntry?.ViewModel is not HomeViewModel)
                throw new InvalidOperationException("请从首页进入 MCP 设置。");
            if (!TryPrepareForwardNavigation()) return;
            var scope = scopeFactory.CreateScope();
            try
            {
                var viewModel = scope.ServiceProvider.GetRequiredService<McpSettingsViewModel>();
                NavigateForward(new NavigationEntry(viewModel, "MCP 设置", null, scope, viewModel.RefreshAsync));
                await viewModel.RefreshAsync(cancellationToken);
            }
            catch
            {
                if (!IsScopeRetained(scope)) scope.Dispose();
                throw;
            }
        }

        /// <inheritdoc />
        public async Task OpenWrongAnswersAsync(LearningLanguage language, CancellationToken cancellationToken = default)
        {
            ValidateLanguage(language);
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryPrepareForwardNavigation()) return;
            var scope = scopeFactory.CreateScope();
            try
            {
                var viewModel = scope.ServiceProvider.GetRequiredService<WrongAnswerListViewModel>();
                viewModel.Initialize(language);
                NavigateForward(new NavigationEntry(viewModel, viewModel.WindowTitle, language, scope, viewModel.RefreshAsync));
                await viewModel.RefreshAsync(cancellationToken);
            }
            catch
            {
                if (!IsScopeRetained(scope))
                    scope.Dispose();
                throw;
            }
        }

        /// <inheritdoc />
        public Task OpenWrongAnswerPracticeAsync(LearningLanguage language, IReadOnlyList<string> wordGroupIds,
            CancellationToken cancellationToken = default)
        {
            if (currentEntry?.ViewModel is not WrongAnswerListViewModel || currentEntry.Language != language)
                throw new InvalidOperationException("请从相同语言错题列表进入重练。");
            return OpenPracticeSessionAsync(PracticeSessionMode.WrongAnswers, language, wordGroupIds, cancellationToken);
        }

        /// <inheritdoc />
        public async Task OpenKanaAsync(LearningLanguage language, CancellationToken cancellationToken = default)
        {
            ValidateLanguage(language);
            cancellationToken.ThrowIfCancellationRequested();
            if (language != LearningLanguage.Japanese || currentEntry?.ViewModel is not HomeViewModel home || !home.IsJapaneseSelected || currentEntry.Language != language)
                throw new InvalidOperationException("五十音只能从日语首页打开。");
            if (!TryPrepareForwardNavigation()) return;
            var scope = scopeFactory.CreateScope();
            try
            {
                var viewModel = scope.ServiceProvider.GetRequiredService<KanaPlanViewModel>();
                NavigateForward(new NavigationEntry(viewModel, "五十音计划", language, scope, viewModel.RefreshAsync));
                await viewModel.RefreshAsync(cancellationToken);
            }
            catch
            {
                if (!IsScopeRetained(scope)) scope.Dispose();
                throw;
            }
        }

        /// <inheritdoc />
        public async Task OpenKanaSessionAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (currentEntry?.ViewModel is not KanaPlanViewModel) throw new InvalidOperationException("请从五十音计划开始听写。");
            if (!TryPrepareForwardNavigation()) return;
            var scope = scopeFactory.CreateScope();
            try
            {
                var viewModel = scope.ServiceProvider.GetRequiredService<KanaSessionViewModel>();
                NavigateForward(new NavigationEntry(viewModel, "五十音听写", LearningLanguage.Japanese, scope, null));
                await viewModel.StartAsync(cancellationToken);
            }
            catch
            {
                if (!IsScopeRetained(scope)) scope.Dispose();
                throw;
            }
        }

        /// <inheritdoc />
        public async Task OpenReviewPlanAsync(LearningLanguage language, CancellationToken cancellationToken = default)
        {
            ValidateLanguage(language);
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryPrepareForwardNavigation())
            {
                return;
            }
            var scope = scopeFactory.CreateScope();
            try
            {
                var viewModel = scope.ServiceProvider.GetRequiredService<ReviewPlanViewModel>();
                viewModel.Initialize(language);
                NavigateForward(new NavigationEntry(viewModel, viewModel.WindowTitle, language, scope, null));
                await viewModel.RefreshAsync(cancellationToken);
            }
            catch
            {
                if (!IsScopeRetained(scope))
                {
                    scope.Dispose();
                }
                throw;
            }
        }

        /// <inheritdoc />
        public async Task OpenReviewLibraryAsync(LearningLanguage language, CancellationToken cancellationToken = default)
        {
            ValidateLanguage(language);
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryPrepareForwardNavigation())
            {
                return;
            }

            var scope = scopeFactory.CreateScope();
            try
            {
                var viewModel = scope.ServiceProvider.GetRequiredService<ReviewLibraryViewModel>();
                viewModel.Initialize(language);
                NavigateForward(new NavigationEntry(viewModel, viewModel.WindowTitle, language, scope, null));
                // 先展示页面，读取期间仍允许取消和返回；加载不能锁住导航栈。
                await viewModel.RefreshAsync(cancellationToken);
            }
            catch
            {
                if (!IsScopeRetained(scope))
                {
                    scope.Dispose();
                }
                throw;
            }
        }

        /// <inheritdoc />
        public async Task OpenTextImportAsync(
            LearningLanguage language,
            string? initialFilePath = null,
            CancellationToken cancellationToken = default)
        {
            ValidateLanguage(language);
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryPrepareForwardNavigation())
            {
                return;
            }
            var scope = scopeFactory.CreateScope();
            try
            {
                var viewModel = scope.ServiceProvider.GetRequiredService<TextImportViewModel>();
                viewModel.Initialize(language);
                NavigateForward(new NavigationEntry(viewModel, viewModel.WindowTitle, language, scope, null));
                if (initialFilePath is not null)
                {
                    await viewModel.LoadFileAsync(initialFilePath, cancellationToken);
                }
            }
            catch
            {
                if (!IsScopeRetained(scope))
                {
                    scope.Dispose();
                }
                throw;
            }
        }

        /// <inheritdoc />
        public Task OpenLexiconLookupAsync(
            LearningLanguage language,
            CancellationToken cancellationToken = default)
        {
            ValidateLanguage(language);
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryPrepareForwardNavigation())
            {
                return Task.CompletedTask;
            }

            var scope = scopeFactory.CreateScope();
            try
            {
                var viewModel = scope.ServiceProvider.GetRequiredService<LexiconLookupViewModel>();
                viewModel.Initialize(language);
                cancellationToken.ThrowIfCancellationRequested();
                NavigateForward(
                    new NavigationEntry(viewModel, viewModel.WindowTitle, language, scope, null));
            }
            catch
            {
                scope.Dispose();
                throw;
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public async Task OpenPendingPlansAsync(LearningLanguage importLanguage, CancellationToken cancellationToken = default)
        {
            ValidateLanguage(importLanguage);
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryPrepareForwardNavigation())
            {
                return;
            }
            var scope = scopeFactory.CreateScope();
            try
            {
                var viewModel = scope.ServiceProvider.GetRequiredService<PendingPlanChangesViewModel>();
                viewModel.Initialize(importLanguage);
                viewModel.PropertyChanged += OnApprovalPageChanged;
                NavigateForward(new NavigationEntry(viewModel, "待审批请求", importLanguage, scope, viewModel.RefreshAsync));
                await viewModel.RefreshAsync(cancellationToken);
            }
            catch
            {
                if (!IsScopeRetained(scope))
                {
                    scope.Dispose();
                }
                throw;
            }
        }

        /// <inheritdoc />
        public void NotifyPlanApplied(PlanChangeKind kind, LearningLanguage language)
        {
            foreach (var entry in backStack.Where(entry => entry.Language == language))
            {
                if (kind == PlanChangeKind.Learning && entry.ViewModel is LearningPlanViewModel learning)
                {
                    learning.RequireReloadAfterApproval();
                }
                else if (kind == PlanChangeKind.Review && entry.ViewModel is ReviewPlanViewModel review)
                {
                    review.RequireReloadAfterApproval();
                }
            }
        }

        private void OnApprovalPageChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(PendingPlanChangesViewModel.IsBusy) &&
                (ReferenceEquals(sender, CurrentPage) || ReferenceEquals(sender, (CurrentPage as SettingsViewModel)?.Approvals)))
            {
                OnPropertyChanged(nameof(CanGoBack));
            }
        }

        /// <inheritdoc />
        public async Task OpenImportInboxAsync(
            LearningLanguage language,
            CancellationToken cancellationToken = default)
        {
            ValidateLanguage(language);
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryPrepareForwardNavigation())
            {
                return;
            }

            navigationOperationPending = true;
            OnPropertyChanged(nameof(CanGoBack));
            try
            {
                var scope = scopeFactory.CreateScope();
                try
                {
                    var viewModel = scope.ServiceProvider.GetRequiredService<ImportInboxListViewModel>();
                    viewModel.Initialize(language);
                    await viewModel.RefreshAsync(cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    NavigateForward(
                        new NavigationEntry(
                            viewModel,
                            viewModel.WindowTitle,
                            language,
                            scope,
                            viewModel.RefreshPreservingStateAsync));
                }
                catch
                {
                    scope.Dispose();
                    throw;
                }
            }
            finally
            {
                navigationOperationPending = false;
                OnPropertyChanged(nameof(CanGoBack));
            }
        }

        /// <inheritdoc />
        public async Task OpenLearningPlanAsync(
            LearningLanguage language,
            CancellationToken cancellationToken = default)
        {
            ValidateLanguage(language);
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryPrepareForwardNavigation())
            {
                return;
            }

            navigationOperationPending = true;
            OnPropertyChanged(nameof(CanGoBack));
            try
            {
                var scope = scopeFactory.CreateScope();
                try
                {
                    var viewModel = scope.ServiceProvider.GetRequiredService<LearningPlanViewModel>();
                    viewModel.Initialize(language);
                    await viewModel.RefreshAsync(cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    NavigateForward(new NavigationEntry(
                        viewModel,
                        viewModel.WindowTitle,
                        language,
                        scope,
                        viewModel.RefreshPreservingStateAsync));
                }
                catch
                {
                    scope.Dispose();
                    throw;
                }
            }
            finally
            {
                navigationOperationPending = false;
                OnPropertyChanged(nameof(CanGoBack));
            }
        }

        /// <inheritdoc />
        public Task OpenLearningAsync(
            LearningLanguage language,
            CancellationToken cancellationToken = default)
        {
            return OpenLearningSessionAsync(language, null, cancellationToken);
        }

        /// <inheritdoc />
        public Task OpenReviewSessionAsync(LearningLanguage language, CancellationToken cancellationToken = default) =>
            OpenPracticeSessionAsync(PracticeSessionMode.Review, language, null, cancellationToken);

        /// <inheritdoc />
        public Task OpenLearningSessionAsync(
            LearningLanguage language,
            IReadOnlyList<string>? selectedWordGroupIds,
            CancellationToken cancellationToken = default)
        {
            return OpenPracticeSessionAsync(PracticeSessionMode.Learning, language, selectedWordGroupIds, cancellationToken);
        }

        /// <summary>两种模式共用同一页面导航和释放流程，只在组合根选择各自业务适配。</summary>
        /// <param name="mode">本次页面使用的业务模式。</param>
        /// <param name="language">首页选定并在本轮固定的语言。</param>
        /// <param name="selectedWordGroupIds">学习手选词组；复习由计划管理。</param>
        /// <param name="cancellationToken">取消导航或首题准备的令牌。</param>
        private async Task OpenPracticeSessionAsync(PracticeSessionMode mode, LearningLanguage language,
            IReadOnlyList<string>? selectedWordGroupIds, CancellationToken cancellationToken)
        {
            ValidateLanguage(language);
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryPrepareForwardNavigation())
            {
                return;
            }

            var scope = scopeFactory.CreateScope();
            try
            {
                var viewModel = mode != PracticeSessionMode.Learning
                    ? scope.ServiceProvider.GetRequiredKeyedService<PracticeSessionViewModel>(mode)
                    : scope.ServiceProvider.GetRequiredService<PracticeSessionViewModel>();
                viewModel.Initialize(language);
                cancellationToken.ThrowIfCancellationRequested();
                NavigateForward(new NavigationEntry(viewModel, viewModel.WindowTitle, language, scope, null));
                // 转场仍保持互斥；转场完成后，首题准备不再锁住返回按钮。
                await viewModel.StartAsync(selectedWordGroupIds, cancellationToken);
            }
            catch (OperationCanceledException) when (
                !cancellationToken.IsCancellationRequested
                && (ReferenceEquals(currentEntry?.Scope, scope)
                    || backStack.Any(entry => ReferenceEquals(entry.Scope, scope))))
            {
                // 页面内取消只停止首题准备；页面仍可重试或返回。
            }
            catch
            {
                if (!IsScopeRetained(scope))
                {
                    scope.Dispose();
                }
                throw;
            }
        }

        /// <inheritdoc />
        public Task OpenImportInboxDetailAsync(
            ImportBatchDto batch,
            long itemId,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(batch);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(itemId);
            cancellationToken.ThrowIfCancellationRequested();
            ValidateLanguage(batch.Language);
            if (!TryPrepareForwardNavigation())
            {
                return Task.CompletedTask;
            }

            if (currentEntry?.ViewModel is not ImportInboxListViewModel
                || currentEntry.Language != batch.Language)
            {
                throw new InvalidOperationException("导入详情只能从相同语言的收件箱列表打开。");
            }

            var scope = scopeFactory.CreateScope();
            try
            {
                var viewModel = scope.ServiceProvider.GetRequiredService<ImportInboxDetailViewModel>();
                viewModel.Initialize(batch, itemId);
                cancellationToken.ThrowIfCancellationRequested();
                NavigateForward(
                    new NavigationEntry(
                        viewModel,
                        viewModel.WindowTitle,
                        batch.Language,
                        scope,
                        null));
            }
            catch
            {
                scope.Dispose();
                throw;
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public async Task GoBackAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureInitialized();
            if (!CanGoBack)
            {
                return;
            }

            EnsureTransitionCompleted();
            var previousEntry = backStack[^1];
            CancelCurrentPageOperation(leavingPage: true);
            navigationOperationPending = true;
            OnPropertyChanged(nameof(CanGoBack));
            try
            {
                // 设置返回保留未保存表单；列表和工作台仍通过原有恢复入口刷新业务数据。
                var preserveForm = currentEntry?.ViewModel is SettingsViewModel
                    && previousEntry.ViewModel is LearningPlanViewModel or KanaPlanViewModel or McpSettingsViewModel;
                Func<CancellationToken, Task>? resume = previousEntry.ViewModel switch
                {
                    LearningPlanViewModel { IsApprovalReloadRequired: true } learning => learning.RefreshAsync,
                    ReviewPlanViewModel { IsApprovalReloadRequired: true } review => review.RefreshAsync,
                    _ => preserveForm ? null : previousEntry.ResumeAsync
                };
                if (resume is not null)
                {
                    await resume(cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var poppedEntry = currentEntry!;
                backStack.RemoveAt(backStack.Count - 1);
                (poppedEntry.ViewModel as LexiconLookupViewModel)?.Deactivate();
                currentEntry = previousEntry;
                (previousEntry.ViewModel as LexiconLookupViewModel)?.Activate();
                pendingDisposals.Add(poppedEntry);
                LastDirection = NavigationDirection.Backward;
                transitionPending = true;
                RaiseNavigationChanged();
                TransitionRequested?.Invoke(
                    this,
                    new NavigationTransitionEventArgs(
                        poppedEntry.ViewModel,
                        poppedEntry.Title,
                        previousEntry.ViewModel,
                        previousEntry.Title,
                        LastDirection));
            }
            finally
            {
                navigationOperationPending = false;
                OnPropertyChanged(nameof(CanGoBack));
            }
        }

        /// <inheritdoc />
        public void CompleteTransition()
        {
            if (isDisposed)
            {
                return;
            }

            if (!transitionPending)
            {
                return;
            }

            transitionPending = false;
            DisposeEntries(pendingDisposals);
            pendingDisposals.Clear();
            OnPropertyChanged(nameof(CanGoBack));
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;
            transitionPending = false;
            DisposeEntries(pendingDisposals);
            pendingDisposals.Clear();
            DisposeEntries(backStack);
            backStack.Clear();
            if (currentEntry is not null)
            {
                currentEntry.Scope?.Dispose();
                currentEntry = null;
            }
        }

        /// <summary>
        /// 将调用方已构建的目标页置为当前页，并把旧页连同作用域压入返回栈，发起前进转场。
        /// </summary>
        private void NavigateForward(NavigationEntry nextEntry)
        {
            EnsureTransitionCompleted();
            var previousEntry = currentEntry
                ?? throw new InvalidOperationException("首页尚未初始化。");
            if (previousEntry.ViewModel is SettingsViewModel settings) settings.CancelOperation();
            (previousEntry.ViewModel as LexiconLookupViewModel)?.Deactivate();
            backStack.Add(previousEntry);
            currentEntry = nextEntry;
            LastDirection = NavigationDirection.Forward;
            transitionPending = true;
            RaiseNavigationChanged();
            TransitionRequested?.Invoke(
                this,
                new NavigationTransitionEventArgs(
                    previousEntry.ViewModel,
                    previousEntry.Title,
                    nextEntry.ViewModel,
                    nextEntry.Title,
                    LastDirection));
        }

        private bool TryPrepareForwardNavigation()
        {
            EnsureInitialized();
            if (navigationOperationPending || IsApprovalPageBusy)
            {
                return false;
            }

            EnsureTransitionCompleted();
            return true;
        }

        /// <summary>离开当前视图时立即停止操作；临时进入设置不终结可恢复页面的寿命。</summary>
        /// <param name="leavingPage">是否永久退出当前页面。</param>
        private void CancelCurrentPageOperation(bool leavingPage)
        {
            switch (currentEntry?.ViewModel)
            {
                case TextImportViewModel textImport: textImport.CancelOperation(); break;
                case ReviewLibraryViewModel reviewLibrary: reviewLibrary.CancelOperation(); break;
                case ReviewPlanViewModel reviewPlan: reviewPlan.CancelOperation(); break;
                case PracticeSessionViewModel practice:
                    if (leavingPage) practice.CancelOperation();
                    else practice.SuspendForSettings();
                    break;
                case WrongAnswerListViewModel wrongAnswers: wrongAnswers.CancelOperation(); break;
                case KanaPlanViewModel kanaPlan: kanaPlan.CancelOperation(); break;
                case McpSettingsViewModel mcpSettings: mcpSettings.CancelOperation(); break;
                case SettingsViewModel settings: settings.CancelOperation(); break;
                case PendingPlanChangesViewModel pendingPlans: pendingPlans.CancelConfirmation(); break;
                case KanaSessionViewModel kanaSession: kanaSession.CancelOperation(leavingPage); break;
            }
        }

        /// <summary>已显示、压栈或等待退场的页面作用域，只由导航寿命管理统一释放。</summary>
        /// <param name="scope">导航操作创建的页面作用域。</param>
        /// <returns>该作用域是否仍被导航保留。</returns>
        private bool IsScopeRetained(IServiceScope scope)
        {
            return ReferenceEquals(currentEntry?.Scope, scope)
                || backStack.Any(entry => ReferenceEquals(entry.Scope, scope))
                || pendingDisposals.Any(entry => ReferenceEquals(entry.Scope, scope));
        }

        private void EnsureInitialized()
        {
            ObjectDisposedException.ThrowIf(isDisposed, this);
            if (!isInitialized || currentEntry is null)
            {
                throw new InvalidOperationException("导航首页尚未初始化。");
            }
        }

        private void EnsureTransitionCompleted()
        {
            if (transitionPending)
            {
                throw new InvalidOperationException("上一段页面转场尚未完成。");
            }
        }

        private void RaiseNavigationChanged()
        {
            OnPropertyChanged(nameof(CurrentPage));
            OnPropertyChanged(nameof(PageTitle));
            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(LastDirection));
        }

        private static void ValidateLanguage(LearningLanguage language)
        {
            if (language is not (LearningLanguage.Japanese or LearningLanguage.English))
            {
                throw new ArgumentOutOfRangeException(nameof(language), language, "导航语言值无效。");
            }
        }

        private static void DisposeEntries(IEnumerable<NavigationEntry> entries)
        {
            foreach (var entry in entries)
            {
                entry.Scope?.Dispose();
            }
        }

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private sealed record NavigationEntry(
            object ViewModel,
            string Title,
            LearningLanguage? Language,
            IServiceScope? Scope,
            Func<CancellationToken, Task>? ResumeAsync);
    }
}
