using System.Windows.Controls;

namespace Dictation.Presentation.Views
{
    /// <summary>呈现计划待审批列表及字段差异。</summary>
    public sealed partial class PendingPlanChangesPage : UserControl
    {
        /// <summary>嵌入设置时复用右栏滚动范围，独立入口继续使用页面滚动。</summary>
        public bool Embedded
        {
            get => Viewport.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled;
            set
            {
                Viewport.VerticalScrollBarVisibility = value ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
                if (value && Content == Viewport)
                {
                    Viewport.Content = null;
                    Body.Margin = new System.Windows.Thickness();
                    Content = Body;
                }
                else if (!value && Content == Body)
                {
                    Content = Viewport;
                    Body.SetResourceReference(MarginProperty, "PageContentMargin");
                    Viewport.Content = Body;
                }
            }
        }

        public PendingPlanChangesPage()
        {
            InitializeComponent();
        }
    }
}
