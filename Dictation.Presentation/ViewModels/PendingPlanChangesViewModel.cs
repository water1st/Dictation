using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Dictation.Core.Approvals;
using Dictation.Core.Configuration;
using Dictation.Presentation.Navigation;

namespace Dictation.Presentation.ViewModels
{
    /// <summary>显示计划变更及用户的审批决定。</summary>
    public sealed class PendingPlanChangesViewModel : INotifyPropertyChanged
    {
        private readonly IPendingPlanApprovals approvals;
        private readonly IHomeNavigation navigation;
        private readonly IPendingPlanNavigation pendingPlanNavigation;
        private readonly AsyncCommand refreshCommand;
        private readonly AsyncCommand applyCommand;
        private readonly AsyncCommand rejectCommand;
        private readonly AsyncCommand confirmCommand;
        private readonly AsyncCommand cancelCommand;
        private readonly AsyncCommand openInboxCommand;
        private PendingPlanChangeDto? selectedRequest;
        private PlanChangeStatus? decision;
        private LearningLanguage importLanguage = LearningLanguage.Japanese;

        public PendingPlanChangesViewModel(IPendingPlanApprovals approvals, IHomeNavigation navigation,
            IPendingPlanNavigation pendingPlanNavigation)
        {
            this.approvals = approvals ?? throw new ArgumentNullException(nameof(approvals));
            this.navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
            this.pendingPlanNavigation = pendingPlanNavigation ?? throw new ArgumentNullException(nameof(pendingPlanNavigation));
            refreshCommand = new AsyncCommand(() => RefreshAsync(), () => !IsBusy);
            applyCommand = new AsyncCommand(() => BeginDecisionAsync(PlanChangeStatus.Applied), () => CanStartDecision);
            rejectCommand = new AsyncCommand(() => BeginDecisionAsync(PlanChangeStatus.Rejected), () => CanStartDecision);
            confirmCommand = new AsyncCommand(() => ConfirmAsync(CancellationToken.None), () => HasConfirmation && !IsBusy);
            cancelCommand = new AsyncCommand(() =>
            {
                CancelConfirmation();
                return Task.CompletedTask;
            }, () => HasConfirmation && !IsBusy);
            openInboxCommand = new AsyncCommand(OpenImportInboxAsync, () => !IsBusy);
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        public ICommand RefreshCommand => refreshCommand;
        public ICommand ApplyCommand => applyCommand;
        public ICommand RejectCommand => rejectCommand;
        public ICommand ConfirmCommand => confirmCommand;
        public ICommand CancelCommand => cancelCommand;
        public ICommand OpenInboxCommand => openInboxCommand;
        public IReadOnlyList<PendingPlanChangeDto> Requests { get; private set; } = [];
        public bool IsBusy { get; private set; }
        public bool HasNoRequests => Requests.Count == 0 && !IsBusy;
        public string? ErrorMessage { get; private set; }
        public string? ResultMessage { get; private set; }
        public bool HasSelection => SelectedRequest is not null;
        public bool HasConflict => SelectedRequest?.Status == PlanChangeStatus.Conflict;
        public bool HasNoChanges => SelectedRequest?.Preview.Changes.Count == 0;
        public bool HasConfirmation => decision is not null;
        public string ImportInboxLabel => importLanguage == LearningLanguage.Japanese ? "打开日语导入收件箱" : "打开英语导入收件箱";
        public string ConfirmationText => decision == PlanChangeStatus.Applied
            ? "确认应用后，所选候选设置将成为正式计划。已打开的对应计划页将重新加载，未保存的输入会被替换。"
            : "确认拒绝此请求？当前计划将保持原样。";
        public string ConfirmationButtonText => decision == PlanChangeStatus.Applied ? "确认应用" : "确认拒绝";
        private bool CanStartDecision => !IsBusy && !HasConfirmation && SelectedRequest?.Status == PlanChangeStatus.Pending;

        public PendingPlanChangeDto? SelectedRequest
        {
            get => selectedRequest;
            set
            {
                if (selectedRequest == value)
                {
                    return;
                }
                selectedRequest = value;
                decision = null;
                ResultMessage = null;
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(ResultMessage));
                RaisePropertyChanged(nameof(HasSelection));
                RaisePropertyChanged(nameof(HasConflict));
                RaisePropertyChanged(nameof(HasNoChanges));
                RefreshConfirmation();
            }
        }

        internal void Initialize(LearningLanguage language)
        {
            importLanguage = language;
            RaisePropertyChanged(nameof(ImportInboxLabel));
        }

        public async Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            if (IsBusy)
            {
                return;
            }
            CancelConfirmation();
            SetBusy(true);
            SetError(null);
            try
            {
                var selectedId = SelectedRequest?.RequestId;
                var requests = await Task.Run(() => approvals.ListAsync(cancellationToken), cancellationToken);
                ReplaceRequests(requests, selectedId);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                SetError("无法加载待审批请求。请刷新后重试。");
            }
            finally
            {
                SetBusy(false);
            }
        }

        internal void BeginApply()
        {
            BeginDecision(PlanChangeStatus.Applied);
        }

        internal void CancelConfirmation()
        {
            decision = null;
            RefreshConfirmation();
        }

        internal async Task ConfirmAsync(CancellationToken cancellationToken)
        {
            if (IsBusy || decision is not { } intended || SelectedRequest is not { Status: PlanChangeStatus.Pending } request)
            {
                return;
            }

            CancelConfirmation();
            SetBusy(true);
            SetError(null);
            ResultMessage = null;
            RaisePropertyChanged(nameof(ResultMessage));
            try
            {
                var result = await Task.Run(() => intended == PlanChangeStatus.Applied
                    ? approvals.ApplyAsync(request.RequestId, cancellationToken)
                    : approvals.RejectAsync(request.RequestId, cancellationToken), cancellationToken);
                if (result is null)
                {
                    ReplaceRequests(Requests.Where(item => item.RequestId != request.RequestId).ToArray(), null);
                    SetError("请求已不存在。");
                    return;
                }
                if (result.Status == PlanChangeStatus.Applied)
                {
                    pendingPlanNavigation.NotifyPlanApplied(result.Preview.Kind, result.Preview.Language);
                }
                // 决定已提交。若后续列表读取失败，仍保留本次处理结果和原有内容。
                var updated = Requests.Select(item => item.RequestId == result.RequestId ? result : item).ToArray();
                try
                {
                    var latest = await Task.Run(() => approvals.ListAsync(cancellationToken), cancellationToken);
                    ReplaceRequests(latest, result.RequestId);
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    ReplaceRequests(updated, result.RequestId);
                    SetError("请求已处理，刷新列表失败。请稍后重试。");
                }
                ResultMessage = result.Status switch
                {
                    PlanChangeStatus.Applied => "计划变更已应用。",
                    PlanChangeStatus.Rejected => "请求已拒绝。",
                    _ => null
                };
                RaisePropertyChanged(nameof(ResultMessage));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (ArgumentException)
            {
                SetError("候选设置已无法应用。请检查词组或选项后重新提交请求。");
            }
            catch (Exception)
            {
                SetError("无法处理此请求。请刷新状态后重试。");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private Task BeginDecisionAsync(PlanChangeStatus status)
        {
            if (status == PlanChangeStatus.Applied)
            {
                BeginApply();
            }
            else
            {
                BeginDecision(status);
            }
            return Task.CompletedTask;
        }

        private void BeginDecision(PlanChangeStatus status)
        {
            if (CanStartDecision)
            {
                decision = status;
                SetError(null);
                RefreshConfirmation();
            }
        }

        private async Task OpenImportInboxAsync()
        {
            CancelConfirmation();
            try
            {
                await navigation.OpenImportInboxAsync(importLanguage);
            }
            catch (Exception)
            {
                SetError("无法打开导入收件箱。请重试。");
            }
        }

        private void ReplaceRequests(IReadOnlyList<PendingPlanChangeDto> requests, Guid? selectedId)
        {
            Requests = requests.OrderBy(item => item.Status != PlanChangeStatus.Pending).ToArray();
            RaisePropertyChanged(nameof(Requests));
            RaisePropertyChanged(nameof(HasNoRequests));
            SelectedRequest = Requests.FirstOrDefault(item => item.RequestId == selectedId);
        }

        private void SetBusy(bool busy)
        {
            IsBusy = busy;
            RaisePropertyChanged(nameof(IsBusy));
            RaisePropertyChanged(nameof(HasNoRequests));
            RefreshConfirmation();
        }

        private void RefreshConfirmation()
        {
            RaisePropertyChanged(nameof(HasConfirmation));
            RaisePropertyChanged(nameof(ConfirmationText));
            RaisePropertyChanged(nameof(ConfirmationButtonText));
            refreshCommand.NotifyCanExecuteChanged();
            applyCommand.NotifyCanExecuteChanged();
            rejectCommand.NotifyCanExecuteChanged();
            confirmCommand.NotifyCanExecuteChanged();
            cancelCommand.NotifyCanExecuteChanged();
            openInboxCommand.NotifyCanExecuteChanged();
        }

        private void SetError(string? message)
        {
            ErrorMessage = message;
            RaisePropertyChanged(nameof(ErrorMessage));
        }

        private void RaisePropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
