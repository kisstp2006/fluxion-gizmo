// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;

namespace Fluxion.Gizmos;

/// <summary>What the pointer asks of the camera through the compass.</summary>
/// <param name="From">Set in the frame in which one of the balls was clicked: the side to look from, one long. The camera
/// goes to what it looks at plus this times its distance, and looks back.</param>
/// <param name="Turned">Pixels the compass was dragged since the frame before: turn the camera about what it looks at.</param>
public readonly record struct GizmoLook(GizmoPhase Phase, Vector3? From, Vector2 Turned);

/// <summary>A letter to write over the marks, with its middle at <see cref="Middle"/> and <see cref="Height"/> pixels
/// high.</summary>
public readonly record struct GizmoLabel(Vector2 Middle, string Text, float Height, GizmoColor Color);

public sealed partial class Gizmo
{
    private const float CompassArm = 24, CompassBall = 8, CompassLetter = 12;
    /// <summary>A press that goes further than this many pixels drags the compass and is no click.</summary>
    private const float ClickReach = 4;

    private readonly List<GizmoLabel> _labels = [];

    /// <summary>The compass's letters, after <see cref="End"/>.</summary>
    public ReadOnlySpan<GizmoLabel> Labels => CollectionsMarshal.AsSpan(_labels);

    /// <summary>A small picture of the world's axes as the camera sees them, about the pixel <paramref name="middle"/>. A
    /// click on a ball asks to look from there, and from the other side if it is seen from there already; dragging it
    /// turns the camera. A flat view has none.</summary>
    public GizmoLook Compass(long id, Vector2 middle)
    {
        if (!_open || _view.IsFlat) return default;
        var look = default(GizmoLook);
        if (DragOf(id, GizmoPart.LookX, GizmoPart.LookAround) is { } drag) look = Look(drag);

        var scale = Style.Scale;
        var plate = new GizmoHandle(id, GizmoPart.LookAround);
        var distance = Vector2.Distance(_pointer.At, middle) - Style.CompassRadius * scale;
        if (distance <= 0) Offer(plate, Rank.Area, 0);
        Disc(middle, Style.CompassRadius, new Tint(plate, Style.Plate, 1, 1, false), pieces: 48);

        Span<int> order = [0, 1, 2];
        order.Sort((one, other) => TowardCamera(one).CompareTo(TowardCamera(other)));
        foreach (var axis in order)
        {
            var handle = new GizmoHandle(id, GizmoPart.LookX + axis);
            var ball = middle + _view.Across(UnitOf(axis)) * (CompassArm * scale);
            var tint = Plain(handle, Style.Of(axis), light: TowardCamera(axis) < 0 ? 0.75f : 1);
            Line(middle, ball, Style.LineWidth, tint);
            Disc(ball, CompassBall, tint);
            var away = Vector2.Distance(_pointer.At, ball) - CompassBall * scale;
            if (away <= 0) Offer(handle, Rank.Small, 0);
            // The letters are written last, so one that a nearer ball covers is left out.
            _labels.RemoveAll(label => Vector2.Distance(label.Middle, ball) < CompassBall * scale);
            _labels.Add(new(ball, AxisName(axis), CompassLetter * scale, Style.Edge));
        }
        return look;
    }

    private double TowardCamera(int axis) => -Exact3.Dot(UnitOf(axis), _view.Forward);

    private GizmoLook Look(Drag drag)
    {
        const double straight = 0.999;
        if (drag.Fresh) drag.Last = _press;
        drag.Wandered |= Vector2.Distance(_pointer.At, _press) > ClickReach * Style.Scale;
        var turned = drag.Wandered && !_pointer.Cancel ? _pointer.At - drag.Last : default;
        drag.Last += turned;
        var phase = PhaseOf(drag);
        if (phase != GizmoPhase.Finished || drag.Wandered || drag.Handle.Part == GizmoPart.LookAround) return new(phase, null, turned);
        var axis = drag.Handle.Part - GizmoPart.LookX;
        return new(phase, (Vector3)(TowardCamera(axis) > straight ? -UnitOf(axis) : UnitOf(axis)), turned);
    }
}
