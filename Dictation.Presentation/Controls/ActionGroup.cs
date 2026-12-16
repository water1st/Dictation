using System.Windows;
using System.Windows.Controls;

namespace Dictation.Presentation.Controls
{
    /// <summary>根据可用宽度排列同级操作。</summary>
    public sealed class ActionGroup : Panel
    {
        private const double Gap = 8;
        private const double MinimumWidth = 124;
        private double buttonWidth;
        private double buttonHeight;
        private bool stacked;

        /// <summary>先按自然宽度找到最长图文，再用最终列宽测量换行后的高度。</summary>
        protected override Size MeasureOverride(Size availableSize)
        {
            var count = 0;
            buttonWidth = MinimumWidth;
            foreach (UIElement child in InternalChildren)
            {
                if (child.Visibility == Visibility.Collapsed)
                {
                    continue;
                }
                count++;
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                // 混排文字的自然宽度带有小数，避免第二次测量时因舍入而意外折行。
                buttonWidth = Math.Max(buttonWidth, Math.Ceiling(child.DesiredSize.Width));
            }
            if (count == 0)
            {
                return new Size();
            }

            var rowWidth = (buttonWidth + Gap) * count - Gap;
            stacked = rowWidth > availableSize.Width;
            if (stacked)
            {
                buttonWidth = availableSize.Width;
            }

            buttonHeight = 40;
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(buttonWidth, double.PositiveInfinity));
                buttonHeight = Math.Max(buttonHeight, child.DesiredSize.Height);
            }
            return stacked
                ? new Size(buttonWidth, (buttonHeight + Gap) * count - Gap)
                : new Size(rowWidth, buttonHeight);
        }

        /// <inheritdoc />
        protected override Size ArrangeOverride(Size finalSize)
        {
            var position = new Point();
            foreach (UIElement child in InternalChildren)
            {
                if (child.Visibility == Visibility.Collapsed)
                {
                    continue;
                }
                child.Arrange(new Rect(position, new Size(buttonWidth, buttonHeight)));
                if (stacked)
                {
                    position.Y += buttonHeight + Gap;
                }
                else
                {
                    position.X += buttonWidth + Gap;
                }
            }
            return finalSize;
        }
    }
}
