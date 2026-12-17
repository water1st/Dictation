using Dictation.Core.Configuration;
using Dictation.Core.Lexicon;

namespace Dictation.Presentation.ViewModels
{
    /// <summary>按词形合并日语写法，英语逐项保留来源。</summary>
    public sealed class LookupFormRow
    {
        private LookupFormRow(string label, string surface, string detail)
        {
            Label = label;
            Surface = surface;
            Detail = detail;
        }

        public string Label { get; }
        public string Surface { get; }
        public string Detail { get; }

        internal static IReadOnlyList<LookupFormRow> Create(LexiconLookupResultDto? result)
        {
            if (result is null)
            {
                return Array.Empty<LookupFormRow>();
            }

            if (result.Language == LearningLanguage.English)
            {
                return result.Forms.Select(form =>
                    new LookupFormRow(form.FormLabel, form.Surface, form.DetailLabel)).ToArray();
            }

            var rows = new List<LookupFormRow>();
            foreach (var group in result.Forms.GroupBy(form => form.FormCode).OrderBy(group => Order(group.Key)))
            {
                var written = group.Where(form => form.ScriptCode != "Kana").Select(form => form.Surface);
                var readings = group.Select(form => form.Reading)
                    .Concat(group.Where(form => form.ScriptCode == "Kana").Select(form => form.Surface))
                    .Where(value => !string.IsNullOrEmpty(value));
                rows.Add(new LookupFormRow(group.First().FormLabel,
                    string.Join("、", written.Distinct()), string.Join("、", readings.Distinct())));
            }

            return rows;
        }

        private static int Order(string code) => code switch
        {
            "Dictionary" => 0,
            "Polite" => 1,
            "Te" => 2,
            "Ta" => 3,
            _ => 4
        };
    }
}
