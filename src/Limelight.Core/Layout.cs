using SkiaSharp;

namespace Limelight.Core;

/// <summary>The settings of a layout container.</summary>
public sealed record LayoutOptions(
    string Kind, double Gap, double Padding, string Align, string Justify, double Width, double Height, int Columns);

/// <summary>
/// Places the nodes of a container: a row, a column or a grid. The layout runs one time, when the script made all
/// the nodes of the container. It gives each node its position, thus the bundle and the renderer need no layout.
/// </summary>
public static class Layout
{
    /// <summary>
    /// The box of a node in the space of its parent, with no scale and no rotation. The box of a group is the box
    /// that a layout gave it, or the smallest box that holds the boxes of its nodes.
    /// </summary>
    public static SKRect Box(Node node, IReadOnlyList<Node> all, double time)
    {
        float x = (float)node.Tracks[Node.X].Initial, y = (float)node.Tracks[Node.Y].Initial;
        if (node.Kind != NodeKind.Group)
        {
            var own = NodeType.For(node.Kind).LocalBox(node, time) ?? SKRect.Empty;
            own.Offset(x, y);
            return own;
        }
        if (node.LayoutBox is { } given)
        {
            given.Offset(x, y);
            return given;
        }
        var result = SKRect.Empty;
        foreach (var child in all.Where(n => n.Parent == node))
        {
            var box = Box(child, all, time);
            result = result.IsEmpty ? box : SKRect.Union(result, box);
        }
        result.Offset(x, y);
        return result;
    }

    /// <summary>Places the nodes of a container and sets the box of the container.</summary>
    /// <param name="container">The group node of the container.</param>
    /// <param name="children">The nodes of the container, in the sequence of the script, with no background.</param>
    /// <param name="background">The rectangle behind the nodes, which gets the size of the container, or null.</param>
    /// <param name="all">All the nodes of the scene.</param>
    public static void Apply(Node container, IReadOnlyList<Node> children, Node? background, IReadOnlyList<Node> all, LayoutOptions options, double time)
    {
        // The box of each node around its own position.
        var boxes = children.Select(child =>
        {
            var box = Box(child, all, time);
            box.Offset(-(float)child.Tracks[Node.X].Initial, -(float)child.Tracks[Node.Y].Initial);
            return box;
        }).ToArray();

        float gap = (float)options.Gap, padding = (float)options.Padding;
        var columns = options.Kind switch
        {
            "row" => Math.Max(1, children.Count),
            "column" => 1,
            _ => Math.Max(1, options.Columns),
        };
        var rows = (children.Count + columns - 1) / columns;

        // In a grid, each column has the width of its widest node, and each row the height of its tallest node.
        var widths = Enumerable.Range(0, columns).Select(c => boxes.Where((_, i) => i % columns == c).Select(b => b.Width).DefaultIfEmpty(0).Max()).ToArray();
        var heights = Enumerable.Range(0, rows).Select(r => boxes.Where((_, i) => i / columns == r).Select(b => b.Height).DefaultIfEmpty(0).Max()).ToArray();
        float contentWidth = widths.Sum() + gap * Math.Max(0, columns - 1), contentHeight = heights.Sum() + gap * Math.Max(0, rows - 1);
        var width = options.Width > 0 ? (float)options.Width : contentWidth + padding * 2;
        var height = options.Height > 0 ? (float)options.Height : contentHeight + padding * 2;

        // The container is a box around its anchor. A fixed size that is larger than the content leaves space,
        // and the justify option says where that space goes on the main axis.
        float left = -width / 2 - container.AnchorX * width / 2, top = -height / 2 - container.AnchorY * height / 2;
        float spareX = width - padding * 2 - contentWidth, spareY = height - padding * 2 - contentHeight;
        var horizontal = options.Kind != "column";
        float between = 0, startX = left + padding, startY = top + padding;
        var spare = horizontal ? spareX : spareY;
        var slots = horizontal ? columns : rows;
        var lead = options.Justify switch
        {
            "center" => spare / 2,
            "end" => spare,
            _ => 0,
        };
        if (options.Justify == "between" && slots > 1) between = spare / (slots - 1);
        if (horizontal)
        {
            startX += lead;
            startY += Cross(options.Align, spareY);
        }
        else
        {
            startY += lead;
            startX += Cross(options.Align, spareX);
        }

        for (var i = 0; i < children.Count; i++)
        {
            int column = i % columns, row = i / columns;
            var cellLeft = startX + widths.Take(column).Sum() + (gap + (horizontal ? between : 0)) * column;
            var cellTop = startY + heights.Take(row).Sum() + (gap + (horizontal ? 0 : between)) * row;
            // In its cell, a node goes to the start, the center or the end of the cross axis. A grid uses the center.
            var alignX = options.Kind == "column" ? options.Align : "center";
            var alignY = options.Kind == "row" ? options.Align : "center";
            var x = cellLeft + Cross(alignX, widths[column] - boxes[i].Width) - boxes[i].Left;
            var y = cellTop + Cross(alignY, heights[row] - boxes[i].Height) - boxes[i].Top;
            Place(children[i], x, y);
        }

        container.LayoutBox = new SKRect(left, top, left + width, top + height);
        if (background is not null)
        {
            background.Tracks[Node.WidthTrack] = new Track(width);
            background.Tracks[Node.HeightTrack] = new Track(height);
            Place(background, left + width / 2, top + height / 2);
        }
    }

    private static float Cross(string align, float spare) => align switch
    {
        "start" => 0,
        "end" => spare,
        _ => spare / 2,
    };

    private static void Place(Node node, double x, double y)
    {
        if (node.Tracks[Node.X].Segments.Count > 0 || node.Tracks[Node.Y].Segments.Count > 0)
            throw new ScriptException("A node in a row, a column or a grid gets its position from the container, thus an animation cannot change its x or its y. Move the container, or put the node in a group.");
        node.Tracks[Node.X] = new Track(x);
        node.Tracks[Node.Y] = new Track(y);
        node.Latest[Node.X] = x;
        node.Latest[Node.Y] = y;
    }
}
