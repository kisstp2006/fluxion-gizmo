// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Gizmos;

/// <summary>How far a cone goes, along its side as along its middle, and how wide it is: from its middle to its edge, in
/// radians.</summary>
public readonly record struct GizmoCone(float Reach, float Angle);

/// <summary>The small handles for a component's own fields. Each has an id of its own, given by the program, and
/// places are the world's.</summary>
public sealed partial class Gizmo
{
    private const float FieldLine = 1.5f;

    /// <summary>A dot that drags a point across the plane square to <paramref name="normal"/>, or across the one that
    /// faces the camera. Stepped along the world's axes, it lands on their grid.</summary>
    public GizmoAnswer<Vector3> Point(long id, Vector3 point, in GizmoField field, Vector3? normal = null)
    {
        var handle = new GizmoHandle(id, GizmoPart.Point);
        var answer = new GizmoAnswer<Vector3>(GizmoPhase.Idle, GizmoPart.None, point, point, false);
        if (DragOf(id, GizmoPart.Point, GizmoPart.Point) is { } drag)
        {
            var across = _view.IsFlat ? Exact3.UnitZ : normal is { } given ? ((Exact3)given).Direction ?? _view.Forward : _view.Forward;
            if (drag.Fresh) drag.Value = point;
            if (drag.Fresh && !GrabPlane(drag, point, across)) Abandon();
            else
            {
                var before = (Vector3)drag.Value;
                var now = Untouched(drag) ? before : Added(before, SteppedAcross(drag, Slid(drag), field.Step, normal != null || _view.IsFlat));
                answer = new(PhaseOf(drag), GizmoPart.Point, now, before, now != point);
            }
        }
        for (var axis = 0; axis < (_view.IsFlat ? 2 : 3); axis++) Say(handle, AxisName(axis), answer.Value[axis], field.Unit, DecimalsFor(answer.Value, field.Step));
        if (_open) Dot(handle, answer.Value, field.Color ?? Style.Handle);
        return answer;
    }

    private bool Untouched(Drag drag) => _pointer.Cancel || IsStill(drag);

    private static Exact3 SteppedAcross(Drag drag, Exact3 slid, float step, bool onPlane)
    {
        const double straight = 0.99999;
        if (step <= 0) return slid;
        Exact3 stepped = default;
        var tilted = Math.Max(Math.Abs(drag.Axis.X), Math.Max(Math.Abs(drag.Axis.Y), Math.Abs(drag.Axis.Z))) < straight;
        if (onPlane && tilted)
        {
            var (u, v) = (drag.Axis.Beside, Exact3.Cross(drag.Axis, drag.Axis.Beside));
            return u * Stepped(Exact3.Dot(slid, u), step) + v * Stepped(Exact3.Dot(slid, v), step);
        }
        for (var axis = 0; axis < 3; axis++)
        {
            if (Math.Abs(drag.Axis[axis]) < straight) stepped = stepped.With(axis, Stepped(drag.Value[axis] + slid[axis], step) - drag.Value[axis]);
        }
        return stepped;
    }

    /// <summary>A number worked out from what it was, on its step and inside its limits.</summary>
    private static float Kept(double value, in GizmoField field) => (float)Math.Max(Math.Min(Stepped(value, field.Step), field.Most), field.Least);

    /// <summary>A line with a dot at its end: how far something reaches from <paramref name="origin"/>.</summary>
    public GizmoAnswer<float> Range(long id, Vector3 origin, Vector3 direction, float reach, in GizmoField field)
    {
        var way = ((Exact3)direction).Direction ?? -Exact3.UnitZ;
        var answer = ReachAnswer(id, origin, way, reach, field);
        if (!_open) return answer;
        var color = field.Color ?? Style.Handle;
        Line(origin, origin + way * answer.Value, FieldLine, Plain(new(id, GizmoPart.None), color, 0.9f));
        DrawReach(id, origin, way, answer.Value, color);
        SayReach(new(id, GizmoPart.Reach), origin + way * answer.Value, answer.Value, field);
        return answer;
    }

    private GizmoAnswer<float> ReachAnswer(long id, Exact3 origin, Exact3 way, float reach, in GizmoField field)
    {
        var idle = new GizmoAnswer<float>(GizmoPhase.Idle, GizmoPart.None, reach, reach, false);
        if (DragOf(id, GizmoPart.Reach, GizmoPart.Reach) is not { } drag) return idle;
        if (drag.Fresh) drag.Number = reach;
        if (drag.Fresh && !GrabLine(drag, origin + way * reach, way))
        {
            Abandon();
            return idle;
        }
        var now = Untouched(drag) ? (float)drag.Number : Kept(drag.Number + Travelled(drag), field);
        return new(PhaseOf(drag), GizmoPart.Reach, now, (float)drag.Number, now != reach);
    }

    private void DrawReach(long id, Exact3 origin, Exact3 way, double reach, GizmoColor color)
    {
        var (handle, end) = (new GizmoHandle(id, GizmoPart.Reach), origin + way * reach);
        var alpha = Alpha(handle, LineSeen(end, way, _view.UnitsAt(end) * Size));
        if (alpha > 0) Dot(handle, end, color, alpha);
    }

    private void SayReach(GizmoHandle handle, Exact3 at, float value, in GizmoField field) => Say(handle, field.Label, value, field.Unit, DecimalsFor(at, field.Step));

    /// <summary>A ball's radius, or a circle's square to <paramref name="normal"/>; in a flat view always a circle. Any
    /// of its dots drags it, and a circle's line does too.</summary>
    public GizmoAnswer<float> Radius(long id, Vector3 middle, float radius, in GizmoField field, Vector3? normal = null)
    {
        var handle = new GizmoHandle(id, GizmoPart.Radius);
        var answer = new GizmoAnswer<float>(GizmoPhase.Idle, GizmoPart.None, radius, radius, false);
        var circle = _view.IsFlat ? Exact3.UnitZ : normal is { } given ? ((Exact3)given).Direction : null;
        if (DragOf(id, GizmoPart.Radius, GizmoPart.Radius) is { } drag)
        {
            if (drag.Fresh)
            {
                drag.Number = radius;
                drag.Side = OutwardAt(middle, radius, circle);
            }
            if (drag.Fresh && !GrabLine(drag, middle + drag.Side * radius, drag.Side)) Abandon();
            else
            {
                var now = Untouched(drag) ? (float)drag.Number : Kept(drag.Number + Travelled(drag), field);
                answer = new(PhaseOf(drag), GizmoPart.Radius, now, (float)drag.Number, now != radius);
            }
        }
        if (!_open) return answer;

        var color = field.Color ?? Style.Handle;
        if (circle is { } axis) Offer(handle, Rank.Line, Math.Max(0, Draw(Ring.Whole(middle, axis, answer.Value), FieldLine, Plain(handle, color))));
        else
        {
            var none = new GizmoHandle(id, GizmoPart.None);
            for (var about = 0; about < 3; about++) Draw(Ring.Facing(middle, UnitOf(about), answer.Value, _view.Toward(middle)), FieldLine, Plain(none, color, 0.55f));
            DrawOutline(middle, answer.Value, Plain(none, color));
        }
        for (var dot = 0; dot < (circle == null ? 6 : 4); dot++)
        {
            var way = DotOf(dot, circle);
            var alpha = Alpha(handle, LineSeen(middle + way * answer.Value, way, _view.UnitsAt(middle) * Size));
            if (alpha > 0) Dot(handle, middle + way * answer.Value, color, alpha);
        }
        SayReach(handle, middle, answer.Value, field);
        return answer;
    }

    private static Exact3 UnitOf(int axis) => axis switch { 0 => Exact3.UnitX, 1 => Exact3.UnitY, _ => Exact3.UnitZ };

    /// <summary>The way from the middle to one of a radius's dots.</summary>
    private static Exact3 DotOf(int dot, Exact3? circle)
    {
        var sign = (dot & 1) == 0 ? 1 : -1;
        if (circle is not { } axis) return UnitOf(dot / 2) * sign;
        return (dot < 2 ? axis.Beside : Exact3.Cross(axis, axis.Beside)) * sign;
    }

    /// <summary>The way from the middle to what was pressed: the nearest dot, or a place on the circle's line.</summary>
    private Exact3 OutwardAt(Exact3 middle, double radius, Exact3? circle)
    {
        var (nearest, best) = (double.MaxValue, DotOf(0, circle));
        for (var dot = 0; dot < (circle == null ? 6 : 4); dot++)
        {
            if (_pressView.Pixel(middle + DotOf(dot, circle) * radius) is not { } pixel) continue;
            var distance = Math.Sqrt((pixel.X - _press.X) * (pixel.X - _press.X) + (pixel.Y - _press.Y) * (pixel.Y - _press.Y));
            if (distance < nearest) (nearest, best) = (distance, DotOf(dot, circle));
        }
        if (circle is { } axis && nearest > (Style.DotRadius + Style.Reach) * Style.Scale && NearestToPress(Ring.Whole(middle, axis, radius)) is { } on) best = (on - middle).Direction ?? best;
        return best;
    }

    /// <summary>A ball's outline as the camera sees it: with perspective, a circle nearer than its middle.</summary>
    private void DrawOutline(Exact3 middle, double radius, in Tint tint)
    {
        var toward = _view.Toward(middle);
        var away = _view.DistanceTo(middle);
        if (away <= radius) return;
        var sine = radius / away;
        Draw(Ring.Whole(middle + toward * (radius * sine), toward, radius * Math.Sqrt(1 - sine * sine)), FieldLine, tint);
    }

    /// <summary>A cone from <paramref name="tip"/>: the dot in its middle drags how far it goes, those at its rim, one at each
    /// side and one on the near side, how wide it is.</summary>
    public GizmoAnswer<GizmoCone> Cone(long id, Vector3 tip, Vector3 direction, GizmoCone cone, in GizmoField reach, in GizmoField angle)
    {
        var way = ((Exact3)direction).Direction ?? -Exact3.UnitZ;
        var (now, before, phase, part) = (cone, cone, GizmoPhase.Idle, GizmoPart.None);
        if (DragOf(id, GizmoPart.Reach, GizmoPart.Reach) is { } reaching)
        {
            if (reaching.Fresh) reaching.Second = cone.Angle;
            var kept = (float)reaching.Second;
            var answer = ReachAnswer(id, tip, way, cone.Reach, reach);
            (now, before, phase, part) = (new(answer.Value, kept), new(answer.Before, kept), answer.Phase, answer.Part);
        }
        else if (DragOf(id, GizmoPart.Angle, GizmoPart.Angle) is { } widening)
        {
            if (widening.Fresh) (widening.Number, widening.Second) = (cone.Angle, cone.Reach);
            if (widening.Fresh && !GrabRim(widening, tip, way, cone)) Abandon();
            else
            {
                before = new((float)widening.Second, (float)widening.Number);
                now = Untouched(widening) ? before : before with { Angle = Math.Min(Kept(WidthOf(widening, way), angle), MathF.PI) };
                (phase, part) = (PhaseOf(widening), GizmoPart.Angle);
            }
        }
        var changed = now != cone;
        if (!_open) return new(phase, part, now, before, changed);

        var (color, none, side) = (reach.Color ?? Style.Handle, new GizmoHandle(id, GizmoPart.None), SideOf(_view, tip, way));
        var (sine, cosine) = Math.SinCos(now.Angle);
        var middle = tip + way * (now.Reach * cosine);
        var line = Plain(none, color, 0.9f);
        Draw(Ring.Whole(middle, way, now.Reach * sine), FieldLine, line);
        var up = Exact3.Cross(way, side);
        foreach (var rim in (ReadOnlySpan<Exact3>)[side, -side, up, -up]) Line(tip, middle + rim * (now.Reach * sine), 1, line);
        Dot(new(id, GizmoPart.Angle), middle + side * (now.Reach * sine), color);
        Dot(new(id, GizmoPart.Angle), middle - side * (now.Reach * sine), color);
        // The dot on the near side stands between those two. Seen straight from beside the cone it would lie on its middle line, and is left out.
        var near = NearRim(_view, tip, way, side);
        var (rimDot, onRim) = (new GizmoHandle(id, GizmoPart.Angle), middle + near * (now.Reach * sine));
        if (Alpha(rimDot, LineSeen(onRim, near, _view.UnitsAt(onRim) * Size)) is > 0 and var strength) Dot(rimDot, onRim, color, strength);
        // How far it reaches is dragged along its middle.
        Line(tip, tip + way * now.Reach, 1, Plain(none, color, 0.55f));
        DrawReach(id, tip, way, now.Reach, color);
        foreach (var handle in (ReadOnlySpan<GizmoHandle>)[new(id, GizmoPart.Reach), new(id, GizmoPart.Angle)])
        {
            SayReach(handle, middle, now.Reach, reach);
            SayAngle(handle, now.Angle, angle);
        }
        return new(phase, part, now, before, changed);
    }

    /// <summary>Square to the cone and to the camera's look, so that the rim's dots stand at its sides as seen.</summary>
    private Exact3 SideOf(in GizmoView view, Exact3 tip, Exact3 way) => Exact3.Cross(way, view.Toward(tip)) is var side && side.Length > EdgeOn ? side.Direction!.Value : way.Beside;

    /// <summary>The way out to the rim that is turned to the camera.</summary>
    private static Exact3 NearRim(in GizmoView view, Exact3 tip, Exact3 way, Exact3 side) => Exact3.Cross(way, side) is var up && Exact3.Dot(up, view.Toward(tip)) < 0 ? -up : up;

    private bool GrabRim(Drag drag, Exact3 tip, Exact3 way, GizmoCone cone)
    {
        var side = SideOf(_pressView, tip, way);
        var (sine, cosine) = Math.SinCos(cone.Angle);
        var middle = tip + way * (cone.Reach * cosine);
        double AwayFrom(Exact3 at) => _pressView.PixelOf((Vector3)at) is { } pixel ? Vector2.Distance(pixel, _press) : double.MaxValue;
        var (seen, outward) = (side, cone.Reach * sine);
        foreach (var other in (ReadOnlySpan<Exact3>)[-seen, NearRim(_pressView, tip, way, seen)])
            if (AwayFrom(middle + other * outward) < AwayFrom(middle + side * outward)) side = other;
        drag.Side = side;
        var across = Exact3.Cross(way, side);
        if (Math.Abs(Exact3.Dot(across, _pressView.Toward(tip))) > EdgeOn) return GrabPlane(drag, tip, across);
        // The cone points at the camera, or away from it: the rim's dot is followed along its radius.
        return GrabLine(drag, middle + side * (cone.Reach * sine), side);
    }

    private double WidthOf(Drag drag, Exact3 way)
    {
        if (drag.Way == Way.Line)
        {
            var (sine, cosine) = Math.SinCos(drag.Number);
            var outward = Math.Max(0, drag.Second * sine + Travelled(drag));
            return Math.Atan2(outward, Math.Max(drag.Second * cosine, drag.Second * LeastFactor));
        }
        var met = drag.Met + Slid(drag) - drag.Origin;
        double From(Exact3 at) => Math.Atan2(Exact3.Dot(at, drag.Side), Exact3.Dot(at, way));
        var turned = Math.IEEERemainder(From(met) - From(drag.Met - drag.Origin), Math.Tau);
        return Math.Clamp(drag.Number + turned, 0, Math.PI);
    }

    private void SayAngle(GizmoHandle handle, double radians, in GizmoField field)
    {
        var degrees = field.Step * 180 / Math.PI;
        Say(handle, field.Label, radians * 180 / Math.PI * (field.IsWrittenWhole ? 2 : 1), "\u00B0", field.Step > 0 && Math.Abs(degrees - Math.Round(degrees)) > 1e-3 || field.Step <= 0 && _drag?.Handle == handle ? 1 : 0);
    }

    /// <summary>A dial about <paramref name="axis"/> that turns an angle, counted from <paramref name="zero"/> and past
    /// a whole turn. It is as large on the screen from any distance.</summary>
    public GizmoAnswer<float> Angle(long id, Vector3 middle, Vector3 axis, Vector3 zero, float angle, in GizmoField field)
    {
        const double dialSize = 0.6;
        var handle = new GizmoHandle(id, GizmoPart.Angle);
        var about = _view.IsFlat ? Exact3.UnitZ : ((Exact3)axis).Direction ?? Exact3.UnitY;
        var first = ((Exact3)zero - about * Exact3.Dot(zero, about)).Direction ?? about.Beside;
        var radius = _view.UnitsAt(middle) * Size * dialSize;
        var answer = new GizmoAnswer<float>(GizmoPhase.Idle, GizmoPart.None, angle, angle, false);
        if (DragOf(id, GizmoPart.Angle, GizmoPart.Angle) is { } drag)
        {
            if (drag.Fresh) drag.Number = angle;
            if (drag.Fresh && !GrabRing(drag, middle, about, radius)) Abandon();
            else
            {
                var now = Untouched(drag) ? (float)drag.Number : Kept(drag.Number + Turned(drag), field);
                answer = new(PhaseOf(drag), GizmoPart.Angle, now, (float)drag.Number, now != angle);
            }
        }
        if (!_open || radius <= 0) return answer;
        var (color, none) = (field.Color ?? Style.Handle, new GizmoHandle(id, GizmoPart.None));
        Draw(Ring.Whole(middle, about, radius), FieldLine, Plain(none, color, 0.55f));
        var end = middle + first.Turned(about, answer.Value) * radius;
        Line(middle, middle + first * radius, 1, Plain(none, color, 0.55f));
        Line(middle, end, FieldLine, Plain(none, color));
        Dot(handle, end, color);
        SayAngle(handle, answer.Value, field);
        return answer;
    }

    /// <summary>A box in the space of <paramref name="frame"/>, dragged by its sides, and in a flat view by its corners
    /// too. <paramref name="centered"/> holds its middle, for a component that keeps only a size.</summary>
    public GizmoAnswer<GizmoBox> Box(long id, in GizmoPlace frame, in GizmoBox box, in GizmoField field, bool centered = false)
    {
        var answer = new GizmoAnswer<GizmoBox>(GizmoPhase.Idle, GizmoPart.None, box, box, false);
        var drag = DragOf(id, GizmoPart.Left, GizmoPart.BottomLeft);
        if (drag != null)
        {
            if (drag.Fresh) (drag.Frame, drag.Box) = (frame, box);
            if (drag.Fresh && !GrabBox(drag)) Abandon();
            else
            {
                var now = Untouched(drag) ? drag.Box : Reshaped(drag, field, false, centered || _pointer.Centered);
                answer = new(PhaseOf(drag), drag.Handle.Part, now, drag.Box, now != box);
            }
        }
        if (!_open) return answer;
        DrawBox(id, frame, answer.Value, field.Color ?? Style.Handle, drag);
        var decimals = DecimalsFor(frame.Position, field.Step);
        foreach (var side in _view.IsFlat ? FlatHandles : SpaceSides) SayBox(new(id, side), frame, answer.Value, field.Unit, decimals);
        return answer;
    }
}
