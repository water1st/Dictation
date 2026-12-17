using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Dictation.Presentation.ViewModels;

namespace Dictation.Presentation.Views
{
    /// <summary>按当前视口排列设置分类，在导航返回时恢复该分类的阅读位置。</summary>
    public sealed partial class SettingsPage : UserControl
    {
        private SettingsViewModel? current;
        private SettingsSection section;
        private bool restoring;

        public SettingsPage()
        {
            InitializeComponent();
            Loaded += (_, _) => Attach(DataContext as SettingsViewModel);
            Unloaded += (_, _) => Attach(null);
            DataContextChanged += (_, _) =>
            {
                if (IsLoaded) Attach(DataContext as SettingsViewModel);
            };
            Details.SizeChanged += (_, _) =>
            {
                Previews.Columns = Details.ActualWidth < 470 ? 1 : 3;
                Plans.Columns = Imports.Columns = Details.ActualWidth < 440 ? 1 : 2;
            };
            Details.ScrollChanged += (_, e) =>
            {
                if (!restoring && current != null && e.OriginalSource == Details && e.VerticalChange != 0)
                    current.ScrollOffsets[section] = e.VerticalOffset;
            };
        }

        private void Attach(SettingsViewModel? settings)
        {
            if (current != null) current.PropertyChanged -= OnSectionChanged;
            current = settings;
            if (current == null) return;
            current.PropertyChanged += OnSectionChanged;
            RestorePosition();
        }

        private void OnSectionChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SettingsViewModel.SelectedSection)) RestorePosition();
        }

        private void RestorePosition()
        {
            if (current == null) return;
            section = current.SelectedSection;
            restoring = true;
            Dispatcher.InvokeAsync(() =>
            {
                if (current != null) Details.ScrollToVerticalOffset(current.ScrollOffsets.GetValueOrDefault(section));
                restoring = false;
            }, DispatcherPriority.Loaded);
        }

        protected override Size MeasureOverride(Size constraint)
        {
            var width = constraint.Width;
            if (Window.GetWindow(this) is HomeWindow) width += 2;
            var top = width <= 690;
            var compact = width <= 840;
            Menu.Columns = top ? 2 : 1;
            MenuWidth.Width = new GridLength(top ? 0 : compact ? 158 : 176);
            Gap.Width = new GridLength(top ? 0 : compact ? 16 : 24);
            Grid.SetRowSpan(Sidebar, top ? 1 : 2);
            Grid.SetColumnSpan(Sidebar, top ? 3 : 1);
            Grid.SetRow(Details, top ? 1 : 0);
            Grid.SetRowSpan(Details, top ? 1 : 2);
            return base.MeasureOverride(constraint);
        }
    }
}
