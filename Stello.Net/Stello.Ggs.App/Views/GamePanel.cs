using System.Windows;
using System.Windows.Controls;

namespace Stello.Ggs.App.Views;

/// <summary>
/// Stacks the row above the board, the square board, the row below it and the texts. The board is as large as the width and
/// the height left by the others allow, the rows are as wide as the board, and the texts get the space that is left.
/// </summary>
public sealed class GamePanel : Panel
{
    private const double SmallestBoard = 160, NarrowestRow = 270, Gap = 4;

    private double _board, _row;

    protected override Size MeasureOverride(Size available)
    {
        if (InternalChildren.Count != 4)
        {
            return default;
        }

        (UIElement above, UIElement board, UIElement below, UIElement texts) = (InternalChildren[0], InternalChildren[1], InternalChildren[2], InternalChildren[3]);
        double width = double.IsInfinity(available.Width) ? 400 : available.Width;
        above.Measure(new Size(width, double.PositiveInfinity));
        below.Measure(new Size(width, double.PositiveInfinity));
        // Without a limit, the texts ask for the least they need.
        texts.Measure(new Size(width, double.PositiveInfinity));
        double rows = above.DesiredSize.Height + below.DesiredSize.Height + (2 * Gap);
        double left = double.IsInfinity(available.Height) ? width : available.Height - rows - texts.DesiredSize.Height;
        _board = Math.Max(SmallestBoard, Math.Min(width, left));
        _row = Math.Min(width, Math.Max(NarrowestRow, _board));
        board.Measure(new Size(_board, _board));
        above.Measure(new Size(_row, double.PositiveInfinity));
        below.Measure(new Size(_row, double.PositiveInfinity));
        double height = rows + _board + texts.DesiredSize.Height;
        if (!double.IsInfinity(available.Height))
        {
            texts.Measure(new Size(width, Math.Max(texts.DesiredSize.Height, available.Height - rows - _board)));
            height = Math.Min(height, available.Height);
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        if (InternalChildren.Count != 4)
        {
            return size;
        }

        double y = 0;
        void Place(UIElement child, double width, double height)
        {
            child.Arrange(new Rect((size.Width - width) / 2, y, width, height));
            y += height;
        }

        Place(InternalChildren[0], _row, InternalChildren[0].DesiredSize.Height);
        y += Gap;
        Place(InternalChildren[1], _board, _board);
        y += Gap;
        Place(InternalChildren[2], _row, InternalChildren[2].DesiredSize.Height);
        Place(InternalChildren[3], size.Width, Math.Max(0, size.Height - y));
        return size;
    }
}
