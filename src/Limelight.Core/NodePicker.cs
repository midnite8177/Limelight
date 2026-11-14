using System.Globalization;

namespace Limelight.Core;

/// <summary>Finds the node at a point of a frame, thus an author goes from the picture to the code of a node.</summary>
public static class NodePicker
{
    /// <summary>The opacity below which a node does not count as visible.</summary>
    private const double Visible = 0.05;

    /// <summary>
    /// The node at a point of the frame at a time, with its index in its scene. If more than one node is there, the
    /// result is the node that draws last. A group is not a result, because it draws nothing.
    /// </summary>
    public static (int Index, Node Node)? At(Timeline timeline, double time, double x, double y)
    {
        if (timeline.SceneAt(time) is not { } scene) return null;
        var places = Geometry.DrawSequence(scene, time);
        foreach (var i in Enumerable.Range(0, scene.Nodes.Count).OrderByDescending(i => places[i]))
        {
            var node = scene.Nodes[i];
            if (node.Kind == NodeKind.Group || Geometry.Opacity(scene, node, time) < Visible) continue;
            if (Geometry.Bounds(timeline, node, time) is { } bounds && bounds.Contains((float)x, (float)y)) return (i, node);
        }
        return null;
    }

    /// <summary>One line of text about the node at a point: its index, its kind, its text and the line of the script that made it.</summary>
    public static string Describe(Timeline timeline, double time, double x, double y)
    {
        var place = string.Create(CultureInfo.InvariantCulture, $"({x:0}, {y:0}) at {time:0.00} s");
        if (At(timeline, time, x, y) is not var (index, node)) return $"No node is at {place}.";
        var text = node.Kind == NodeKind.Text ? $" \"{(node.Text.Length <= 40 ? node.Text : node.Text[..37] + "...").ReplaceLineEndings(" ")}\"" : "";
        var line = node.Line > 0 ? $", line {node.Line}" : "";
        var origin = node.Origin.Length > 0 ? $" (in {node.Origin})" : "";
        return $"Node {index} at {place}: {node.Kind.ToString().ToLowerInvariant()}{text}{line}{origin}.";
    }
}
