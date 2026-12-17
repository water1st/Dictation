using System.Windows;

namespace Dictation.Presentation.Views
{
    /// <summary>呈现固定语言的业务入口和进度。</summary>
    public sealed partial class LanguageWorkspacePage : System.Windows.Controls.UserControl
    {
        private double layoutWidth;

        /// <summary>测量前确定列数，英语不预留五十音的位置。</summary>
        protected override Size MeasureOverride(Size constraint)
        {
            var width = constraint.Width;
            if (Window.GetWindow(this) is HomeWindow) width += 2;
            var columns = width <= 570 ? 1 : 3;
            var japanese = DataContext is ViewModels.HomeViewModel home
                ? home.IsJapaneseSelected : KanaButton.Visibility == Visibility.Visible;
            PracticeTools.Columns = japanese ? columns : Math.Min(2, columns);
            if (layoutWidth != width)
            {
                layoutWidth = width;
                var compact = width < 944;
                var gap = compact ? 16 : 24;
                Body.Margin = compact ? new Thickness(20, 16, 20, 16) : new Thickness(32, 28, 32, 34);
                Tasks.Columns = width <= 570 ? 1 : 2;
                Tasks.Margin = new Thickness(-10, gap, -10, 0);
                VocabularyTools.Columns = columns;
                Resources["TaskPadding"] = compact ? new Thickness(20, 16, 20, 16) : new Thickness(24, 22, 24, 20);
                Resources["NumberMargin"] = new Thickness(0, compact ? 10 : 18, 0, 0);
                Resources["PlanHeight"] = compact ? 44d : 49d;
                Resources["GroupMargin"] = new Thickness(0, gap, 0, 10);
                Resources["ToolPadding"] = compact ? new Thickness(16, 10, 16, 10) : new Thickness(20, 17, 20, 17);
                Resources["ToolHeight"] = compact ? 76d : 86d;
                Resources["DividerMargin"] = new Thickness(compact ? -17 : -21, 0, 0, 0);
                Resources["DividerHeight"] = columns == 1 ? 0d : compact ? 43d : 48d;
                Resources["ArrowVisibility"] = width < 740 ? Visibility.Collapsed : Visibility.Visible;
                ReviewCard.Margin = new Thickness(10, width <= 570 ? 12 : 0, 10, 0);
            }
            return base.MeasureOverride(constraint);
        }

        public LanguageWorkspacePage()
        {
            InitializeComponent();
            Unloaded += (_, _) =>
            {
                if (DataContext is Dictation.Presentation.ViewModels.HomeViewModel home)
                    home.DismissCheckInCelebration();
            };
        }
    }
}
