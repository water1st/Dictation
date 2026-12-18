using System.ComponentModel;
using System.Runtime.CompilerServices;
using Dictation.Core.Importing;

namespace Dictation.Presentation.ViewModels
{
    /// <summary>
    /// 将导入条目快照投影为收件箱列表所需的显示和选择状态。
    /// </summary>
    public sealed class ImportInboxItemViewModel : INotifyPropertyChanged
    {
        private bool isSelected;

        /// <summary>
        /// 将导入条目快照投影为收件箱列表所需的显示和选择状态。
        /// </summary>
        /// <param name="batch">包含目标条目及词组快照的导入批次。</param>
        /// <param name="item">列表显示的导入条目快照。</param>
        public ImportInboxItemViewModel(ImportBatchDto batch, ImportBatchItemDto item)
        {
            Batch = batch ?? throw new ArgumentNullException(nameof(batch));
            Item = item ?? throw new ArgumentNullException(nameof(item));
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public ImportBatchDto Batch { get; }

        public ImportBatchItemDto Item { get; }

        public long ItemId => Item.ItemId;

        public string SourceText => Item.SourceText;

        public string AnchorSourceSenseId => Item.AnchorSourceSenseId;

        public ImportItemDecision Decision => Item.Decision;

        public string DecisionLabel => Decision switch
        {
            ImportItemDecision.Pending => "待确认",
            ImportItemDecision.Duplicate => "重复（已忽略）",
            ImportItemDecision.Learning => "已送入学习",
            ImportItemDecision.Review => "已送入复习",
            ImportItemDecision.Discard => "已丢弃",
            _ => Decision.ToString()
        };

        public ImportWordGroupDto? WordGroup => Item.WordGroup;

        public ImportWordGroupMemberDto? PrimaryMember => WordGroup?.Members.FirstOrDefault();

        public string Summary
        {
            get
            {
                if (WordGroup is null)
                {
                    return DecisionLabel;
                }

                var descriptions = new List<string>();
                if (Decision != ImportItemDecision.Pending)
                {
                    descriptions.Add(DecisionLabel);
                }

                foreach (var member in WordGroup.Members)
                {
                    var meanings = member.Meanings.Count == 0 ? "暂无中文释义" : string.Join("；", member.Meanings);
                    var title = member.Headword == SourceText ? member.Reading : $"{member.Headword} {member.Reading}".Trim();
                    var parts = new[] { title, member.PartOfSpeechLabel, meanings };
                    descriptions.Add(string.Join(" · ", parts.Where(part => !string.IsNullOrWhiteSpace(part))));
                }

                var variants = WordGroup.Members.SelectMany(member => member.Forms)
                    .Select(form => form.Surface).Where(surface => surface != SourceText).Distinct();
                var forms = string.Join("、", variants);
                if (forms.Length > 0)
                {
                    descriptions.Add($"词形 · {forms}");
                }
                return string.Join(Environment.NewLine, descriptions);
            }
        }

        public bool IsSelectable => Decision == ImportItemDecision.Pending;

        public string SearchText => string.Join(
            " ",
            new[]
            {
                SourceText,
                AnchorSourceSenseId,
                WordGroup is null
                    ? string.Empty
                    : string.Join(
                        " ",
                        WordGroup.Members.SelectMany(member =>
                            new[]
                            {
                                member.Headword,
                                member.Reading ?? string.Empty,
                                member.PartOfSpeechLabel,
                                member.AttributeLabel,
                                string.Join(" ", member.Meanings)
                            }))
            });

        public bool IsSelected
        {
            get => isSelected;
            set
            {
                var nextValue = IsSelectable && value;
                if (isSelected == nextValue)
                {
                    return;
                }

                isSelected = nextValue;
                OnPropertyChanged();
            }
        }

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
