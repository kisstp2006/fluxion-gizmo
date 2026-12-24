// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Gizmos;

public sealed partial class Gizmo
{
    /// <summary>Pixels beyond a corner that still turn the box.</summary>
    private const float TurnZone = 18;

    private static readonly GizmoPart[] FlatCorners = [GizmoPart.TopLeft, GizmoPart.TopRight, GizmoPart.BottomRight, GizmoPart.BottomLeft];
    private static readonly GizmoPart[] FlatSides = [GizmoPart.Top, GizmoPart.Right, GizmoPart.Bottom, GizmoPart.Left];
    private static readonly GizmoPart[] FlatHandles = [.. FlatSides, .. FlatCorners];
    private static readonly GizmoPart[] SpaceSides = [GizmoPart.Left, GizmoPart.Right, GizmoPart.Bottom, GizmoPart.Top, GizmoPart.Front, GizmoPart.Back];

    /// <summary>Which way along each axis a part pulls its side: to the low one, the high one, or not at all.</summary>
    private Exact3 PullOf(GizmoPart part)
    {
        var top = _view.IsFlat ? -1 : 1;
        return part switch
        {
            GizmoPart.Left => new(-1, 0, 0),
            GizmoPart.Right => new(1, 0, 0),
            GizmoPart.Top => new(0, top, 0),
            GizmoPart.Bottom => new(0, -top, 0),
            GizmoPart.Front => new(0, 0, -1),
            GizmoPart.Back => new(0, 0, 1),
            GizmoPart.TopLeft => new(-1, top, 0),
            GizmoPart.TopRight => new(1, top, 0),
            GizmoPart.BottomRight => new(1, -top, 0),
            GizmoPart.BottomLeft => new(-1, -top, 0),
            _ => default,
        };
    }

    /// <summary>Where on a box a pull takes hold: the middle of a side, or a corner.</summary>
    private static Exact3 At(in GizmoBox box, Exact3 pull) => box.Middle + pull * box.HalfSize;

    private static bool FrameIsThing(ReadOnlySpan<GizmoThing> things) => TopmostOf(things).Count == 1;

    private static (int First, int Count) TopmostOf(ReadOnlySpan<GizmoThing> things)
    {
        var (first, count) = (0, 0);
        for (var at = things.Length - 1; at >= 0; at--)
        {
            if (!things[at].IsTopmost) continue;
            first = at;
            count++;
        }
        return (first, count);
    }

    /// <summary>The space the box is in: one thing's own, or the world.</summary>
    private static GizmoPlace FrameOf(ReadOnlySpan<GizmoPlace> places, ReadOnlySpan<GizmoThing> things) =>
        TopmostOf(things) is { Count: 1, First: var one } ? places[one] : GizmoPlace.Origin;

    private bool GrabBox(Drag drag)
    {
        var (part, frame) = (drag.Handle.Part, drag.Frame);
        var hold = frame.Exactly(At(drag.Box, PullOf(part)));
        if (_view.IsFlat || part == GizmoPart.Inside) return GrabPlane(drag, hold, _view.Forward);
        return GrabLine(drag, hold, frame.Axis(SideAxis(part)));
    }

    private int SideAxis(GizmoPart part) => PullOf(part) is var pull && pull.X != 0 ? 0 : pull.Y != 0 ? 1 : 2;

    /// <summary>The first box with its pulled sides where the pointer has taken them, and those across from them, or
    /// the middle, held where they were.</summary>
    private GizmoBox Reshaped(Drag drag, in GizmoField field, bool toGrid, bool centered)
    {
        var step = field.Step;
        const double straight = 0.99999;
        var (box, frame, pull) = (drag.Box, drag.Frame, PullOf(drag.Handle.Part));
        var moved = drag.Way == Way.Plane ? Slid(drag) : drag.Axis * Travelled(drag);
        Exact3 grown = default, size = (Exact3)box.High - box.Low;
        for (var axis = 0; axis < 3; axis++)
        {
            if (pull[axis] == 0) continue;
            var (way, scale) = (frame.Axis(axis), GizmoPlace.NotNought(frame.Scale[axis]));
            var along = Exact3.Dot(moved, way);
            var world = Math.Abs(way.X) > straight ? 0 : Math.Abs(way.Y) > straight ? 1 : Math.Abs(way.Z) > straight ? 2 : -1;
            if (toGrid && step > 0 && world >= 0)
            {
                var side = frame.Exactly(At(box, pull))[world];
                along = (Stepped(side + along * way[world], step) - side) * way[world];
            }
            else along = Stepped(along, step);
            var by = along / scale * pull[axis] * (centered ? 2 : 1);
            grown = grown.With(axis, Math.Max(by, size[axis] * (LeastFactor - 1)));
        }
        if (_pointer.Uniform)
        {
            var most = 0.0;
            for (var axis = 0; axis < 3; axis++)
            {
                if (pull[axis] != 0 && size[axis] != 0 && Math.Abs(grown[axis] / size[axis]) > Math.Abs(most)) most = grown[axis] / size[axis];
            }
            grown = size * most;
        }
        for (var axis = 0; axis < 3; axis++)
        {
            if (grown[axis] == 0) continue;
            var scale = Math.Abs(GizmoPlace.NotNought(frame.Scale[axis]));
            grown = grown.With(axis, Math.Max(Math.Min(size[axis] + grown[axis], field.Most / scale), field.Least / scale) - size[axis]);
        }
        Exact3 low = box.Low, high = box.High;
        for (var axis = 0; axis < 3; axis++)
        {
            // An axis that only follows for the shape's sake grows both ways.
            var share = centered || pull[axis] == 0 ? 0.5 : pull[axis] > 0 ? 1 : 0;
            low = low.With(axis, Added(box.Low[axis], -grown[axis] * (1 - share)));
            high = high.With(axis, Added(box.High[axis], grown[axis] * share));
        }
        return new((Vector3)low, (Vector3)high);
    }

    /// <summary>Moves and grows the things as the box did.</summary>
    private static void FitBox(Drag drag, ReadOnlySpan<GizmoThing> things)
    {
        if (drag.BoxNow == drag.Box) return;
        var (was, now, frame, factors) = (drag.Box, drag.BoxNow, drag.Frame, new Exact3(1, 1, 1));
        for (var axis = 0; axis < 3; axis++)
        {
            double size = (double)was.High[axis] - was.Low[axis], grown = (double)now.High[axis] - now.Low[axis];
            if (size != 0 && grown != size) factors = factors.With(axis, grown / size);
        }
        var (middleWas, middleNow) = (((Exact3)was.Low + was.High) * 0.5, ((Exact3)now.Low + now.High) * 0.5);
        for (var at = 0; at < things.Length; at++)
        {
            if (!things[at].IsTopmost) continue;
            var before = drag.Before[at];
            // Where the thing is in the box's space, and how far the box takes it.
            var offset = (before.Position - (Exact3)frame.Position).Turned(Quaternion.Conjugate(frame.Rotation));
            Exact3 inside = new(offset.X / GizmoPlace.NotNought(frame.Scale.X), offset.Y / GizmoPlace.NotNought(frame.Scale.Y), offset.Z / GizmoPlace.NotNought(frame.Scale.Z));
            var by = middleNow + (inside - middleWas) * factors - inside;
            Exact3 stretch = default;
            for (var axis = 0; axis < 3; axis++)
            {
                var own = before.Axis(axis);
                Exact3 seen = new(Exact3.Dot(own, frame.Axis(0)), Exact3.Dot(own, frame.Axis(1)), Exact3.Dot(own, frame.Axis(2)));
                stretch = stretch.With(axis, frame == before ? factors[axis] : (seen * factors).Length);
            }
            drag.Places[at] = before with { Position = Added(before.Position, (by * frame.Scale).Turned(frame.Rotation)), Scale = Scaled(before.Scale, stretch) };
        }
        Carry(drag, things);
    }

    private void SayBox(GizmoHandle handle, in GizmoPlace frame, in GizmoBox box, string unit, int decimals)
    {
        for (var axis = 0; axis < (_view.IsFlat ? 2 : 3); axis++) Say(handle, AxisName(axis), Math.Abs((box.High[axis] - box.Low[axis]) * frame.Scale[axis]), unit, decimals);
    }

    /// <summary>A box with its handles. One that is only a field's box has no inside to move and no corners to turn
    /// by.</summary>
    private void DrawBox(long id, in GizmoPlace frame, in GizmoBox box, GizmoColor? own, Drag? drag, bool canTurn = true)
    {
        var (color, none) = (own ?? Style.Handle, new GizmoHandle(id, GizmoPart.None));
        if (!_view.IsFlat)
        {
            DrawEdges(frame, box, Plain(none, color, 0.9f), 1.5f);
            var toward = _view.Toward(frame.Exactly(box.Middle));
            foreach (var side in SpaceSides)
            {
                var (axis, hold) = (SideAxis(side), frame.Exactly(At(box, PullOf(side))));
                var handle = new GizmoHandle(id, side);
                var alpha = Alpha(handle, LineSeen(hold, frame.Axis(axis), _view.UnitsAt(hold) * Size));
                var faces = Exact3.Dot(frame.Axis(axis) * Exact3.Dot(PullOf(side), new(1, 1, 1)) * Math.Sign(frame.Scale[axis]), toward) > 0;
                if (alpha > 0) Dot(handle, hold, color, alpha * (faces ? 1 : 0.55f));
            }
            return;
        }

        Span<Exact3> corners = stackalloc Exact3[4];
        Span<Vector2> pixels = stackalloc Vector2[4];
        for (var at = 0; at < 4; at++)
        {
            corners[at] = frame.Exactly(At(box, PullOf(FlatCorners[at])));
            pixels[at] = _view.PixelOf((Vector3)corners[at]) ?? default;
        }
        var outside = ToPolygon(_pointer.At, pixels) > 0;
        if (own == null)
        {
            var inside = new GizmoHandle(id, GizmoPart.Inside);
            if (!outside) Offer(inside, Rank.Area, 0);
            if (drag?.Handle == inside) Quad(corners[0], corners[1], corners[2], corners[3], Plain(inside, color, 0.12f));
        }
        for (var at = 0; at < 4; at++)
        {
            var side = new GizmoHandle(id, FlatSides[at]);
            Offer(side, Rank.Line, Math.Max(0, ToSegment(_pointer.At, pixels[at], pixels[(at + 1) % 4]) - 1));
            Line(pixels[at], pixels[(at + 1) % 4], 1.5f, Plain(side, color, 0.9f));
        }
        for (var at = 0; at < 4; at++)
        {
            Dot(new(id, FlatSides[at]), (corners[at] + corners[(at + 1) % 4]) * 0.5, color, square: true);
            Dot(new(id, FlatCorners[at]), corners[at], color, square: true);
            if (own == null && canTurn && outside && Vector2.Distance(_pointer.At, pixels[at]) < (Style.DotRadius + TurnZone) * Style.Scale) Offer(new(id, GizmoPart.Around), Rank.Zone, 0);
        }
        if (own == null && drag?.Handle.Part == GizmoPart.Around)
        {
            var reach = drag.First * Exact3.Dot(drag.Met - drag.Rig.Middle, drag.First);
            Line(drag.Rig.Middle, drag.Rig.Middle + (reach.Length > 0 ? reach : drag.First * drag.Rig.Length), 1, Plain(none, Style.Hot, 0.7f));
        }
    }

    private void DrawEdges(in GizmoPlace frame, in GizmoBox box, in Tint tint, float width)
    {
        for (var axis = 0; axis < 3; axis++)
        {
            for (var corner = 0; corner < 4; corner++)
            {
                var pull = default(Exact3).With((axis + 1) % 3, (corner & 1) == 0 ? -1 : 1).With((axis + 2) % 3, (corner & 2) == 0 ? -1 : 1);
                Line(frame.Exactly(At(box, pull.With(axis, -1))), frame.Exactly(At(box, pull.With(axis, 1))), width, tint);
            }
        }
    }
}
