using Dictation.Core.Importing;

namespace Dictation.Presentation.ViewModels
{
    /// <summary>同一词形的写法和读音分别去重，保留英语形式的补充说明。</summary>
    public sealed class ImportFormRow
    {
        internal ImportFormRow(IGrouping<string, ImportWordGroupFormDto> forms)
        {
            Label = forms.First().FormLabel;
            Surface = string.Join("、", forms.Where(form => form.ScriptCode != "Kana")
                .Select(form => form.Surface).Distinct());
            var readings = forms.Select(form => form.Reading)
                .Concat(forms.Where(form => form.ScriptCode == "Kana").Select(form => form.Surface))
                .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct();
            Detail = string.Join("、", readings);
            if (Detail.Length == 0)
            {
                Detail = string.Join("、", forms.Select(form => form.DetailLabel).Distinct());
            }
        }

        public string Label { get; }
        public string Surface { get; }
        public string Detail { get; }
    }
}
