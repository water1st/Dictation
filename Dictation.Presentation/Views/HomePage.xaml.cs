using System.Windows;
using System.Windows.Controls;

namespace Dictation.Presentation.Views
{
    /// <summary>
    /// 显示根首页的两个语言入口。
    /// </summary>
    public sealed partial class HomePage : System.Windows.Controls.UserControl
    {
        /// <summary>
        /// 初始化语言入口视图。
        /// </summary>
        public HomePage()
        {
            InitializeComponent();
        }

        /// <summary>保留两字语言名、说明和徽章的自然宽度，窄窗用纵向滚动访问第二项。</summary>
        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            var stacked = sizeInfo.NewSize.Width < 760;
            Entries.Columns = stacked ? 1 : 2;
            if (stacked || sizeInfo.NewSize.Height < 460)
            {
                Template = (ControlTemplate)Resources["ScrollableHomeTemplate"];
            }
            else
            {
                ClearValue(TemplateProperty);
            }
        }
    }
}
