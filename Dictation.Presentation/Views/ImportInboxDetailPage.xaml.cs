namespace Dictation.Presentation.Views
{
    /// <summary>
    /// 显示收件箱词组详情及人工释义编辑界面。
    /// </summary>
    public sealed partial class ImportInboxDetailPage : System.Windows.Controls.UserControl
    {
        /// <summary>
        /// 显示收件箱词组详情及人工释义编辑界面。
        /// </summary>
        public ImportInboxDetailPage()
        {
            InitializeComponent();
            SizeChanged += (_, _) => Body.SetResourceReference(MarginProperty,
                System.Windows.Window.GetWindow(this)?.ActualWidth <= 690 ? "CompactPageContentMargin" : "PageContentMargin");
        }
    }
}
