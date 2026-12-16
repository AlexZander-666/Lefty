using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Luobi;

public sealed class HomeHeaderPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize) => LayoutRows(availableSize.Width, false);

    protected override Size ArrangeOverride(Size finalSize)
    {
        LayoutRows(finalSize.Width, true);
        return finalSize;
    }

    private Size LayoutRows(double width, bool arrange)
    {
        var items = new List<UIElement>(InternalChildren.Count);
        var trailing = new List<UIElement>();
        var constraint = new Size(width, double.PositiveInfinity);
        double rowWidth = 0, rowHeight = 0;
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            if (!arrange) child.Measure(constraint);
            if (DockPanel.GetDock(child) == Dock.Right)
            {
                trailing.Add(child);
                rowWidth += child.DesiredSize.Width;
                rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
            }
            else items.Add(child);
        }

        // Reserve the first row's right edge before wrapping the ordinary icons.
        bool firstRow = true;
        int start = 0;
        double top = 0, widest = 0;
        void FinishRow(int end)
        {
            if (arrange)
            {
                // DesiredSize already includes margins. Leave rounding to WPF
                // at the current monitor's DPI.
                double x = 0;
                for (int i = start; i < end; i++)
                {
                    var child = items[i];
                    child.Arrange(new Rect(x, top, child.DesiredSize.Width, rowHeight));
                    x += child.DesiredSize.Width;
                }
                if (firstRow)
                {
                    // DockPanel order: Fold at the far right, then More to its left.
                    double right = width;
                    foreach (var child in trailing)
                    {
                        right -= child.DesiredSize.Width;
                        child.Arrange(new Rect(right, 0, child.DesiredSize.Width, rowHeight));
                    }
                }
            }
            top += rowHeight;
            widest = Math.Max(widest, rowWidth);
            firstRow = false;
            start = end;
            rowWidth = rowHeight = 0;
        }

        for (int i = 0; i < items.Count; i++)
        {
            var size = items[i].DesiredSize;
            if ((i > start || (firstRow && trailing.Count > 0)) &&
                rowWidth + size.Width > width + 1e-6) FinishRow(i);
            rowWidth += size.Width;
            rowHeight = Math.Max(rowHeight, size.Height);
        }
        FinishRow(items.Count);
        return new Size(widest, top);
    }
}
