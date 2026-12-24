// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Gizmos;

public sealed partial class Gizmo
{
    // Where each kind of handle sits, in shares of the style's size.
    private const double ShaftFrom = 0.08, HeadLength = 0.16, HeadRadius = 0.055, CubeHalf = 0.05;
    private const double PlaneFrom = 0.1, PlaneTo = 0.3;
    private const double ArrowBesideOthers = 0.72, CubeBesideOthers = 1.14, ViewRing = 1.18, ViewRingBesideOthers = 1.34;
    /// <summary>A size smaller than this share of what it was cannot be dragged back.</summary>
    private const double LeastFactor = 0.001;
    /// <summary>A guide line runs this many sizes each way.</summary>
    private const double GuideLength = 60;

    private GizmoPlace[] _places = [];

    /// <summary>Where the handles stand this frame.</summary>
    private readonly record struct Rig(Exact3 Middle, Quaternion Axes, Quaternion Thing, double Length, Exact3 Toward)
    {
        /// <summary>What the arrows and the rings follow.</summary>
        public Exact3 Axis(int axis) => Of(axis, Axes);

        /// <summary>The thing's own, which scaling follows.</summary>
        public Exact3 Own(int axis) => Of(axis, Thing);

        private static Exact3 Of(int axis, Quaternion turn) =>
            axis switch { 0 => Exact3.UnitX, 1 => Exact3.UnitY, _ => Exact3.UnitZ } is var straight && turn.IsIdentity ? straight : straight.Turned(turn);
    }

    /// <summary>The handles of the picked things, as many as there are: they are dragged as one, and only the topmost
    /// are moved. The places that come back are the world's; write those of the topmost things and leave the carried
    /// ones, which follow by themselves.
    /// <para>Give another <paramref name="id"/> when other things are picked: a drag that is going on would else go on with
    /// the new ones, from where the old ones were.</para></summary>
    public GizmoMove Transform(ReadOnlySpan<GizmoThing> things, in GizmoSettings settings, long id = 0)
    {
        if (_places.Length < things.Length) _places = new GizmoPlace[Math.Max(things.Length, _places.Length * 2)];
        var places = _places.AsSpan(0, things.Length);
        for (var at = 0; at < things.Length; at++) places[at] = things[at].Place;
        var idle = new GizmoMove { Places = places, Before = places };
        if (!_open || things.IsEmpty) return idle;

        var drag = DragOf(id, GizmoPart.MoveX, GizmoPart.Around);
        if (drag != null && (drag.Fresh ? !Grab(drag, places, things, settings) : drag.Before.Length != things.Length))
        {
            Abandon();
            drag = null;
        }
        if (drag == null)
        {
            if (RigOf(places, things, settings, settings.Middle) is { } rig) DrawTools(id, rig, places, things, settings);
            return idle;
        }

        var middle = _pointer.Cancel ? drag.Rig.Middle : Follow(drag, things, settings);
        if (_pointer.Cancel) drag.Before.CopyTo(drag.Places, 0);
        var changed = !places.SequenceEqual(drag.Places);
        drag.Places.CopyTo(places);
        if (RigOf(places, things, settings, (Vector3)middle) is { } now) DrawTools(id, now, places, things, settings);
        DrawGuides(drag);
        return new GizmoMove { Phase = PhaseOf(drag), Part = drag.Handle.Part, Changed = changed, Places = places, Before = drag.Before };
    }

    private static int ActiveOf(int count, in GizmoSettings settings) => settings.Active >= 0 && settings.Active < count ? settings.Active : count - 1;

    private Rig? RigOf(ReadOnlySpan<GizmoPlace> places, ReadOnlySpan<GizmoThing> things, in GizmoSettings settings, Vector3? middle)
    {
        var active = places[ActiveOf(places.Length, settings)];
        Exact3 stands = active.Position;
        if (settings.Pivot == GizmoPivot.Middle)
        {
            if (middle is { } known) stands = known;
            else
            {
                var (sum, count) = (default(Exact3), 0);
                for (var at = 0; at < places.Length; at++)
                {
                    if (!things[at].IsTopmost) continue;
                    sum += places[at].Position;
                    count++;
                }
                if (count > 0) stands = sum * (1.0 / count);
            }
        }
        var units = _view.UnitsAt(stands);
        if (!(units > 0)) return null;
        return new Rig(stands, settings.Space == GizmoSpace.Local ? active.Rotation : Quaternion.Identity, active.Rotation, units * Size, _view.Toward(stands));
    }

    private static int AxisOf(GizmoPart part) => part switch
    {
        GizmoPart.MoveX or GizmoPart.MoveYZ or GizmoPart.TurnX or GizmoPart.ScaleX => 0,
        GizmoPart.MoveY or GizmoPart.MoveZX or GizmoPart.TurnY or GizmoPart.ScaleY => 1,
        _ => 2,
    };

    /// <summary>Keeps where everything is, and where the press met the handle.</summary>
    private bool Grab(Drag drag, ReadOnlySpan<GizmoPlace> places, ReadOnlySpan<GizmoThing> things, in GizmoSettings settings)
    {
        if (RigOf(places, things, settings, settings.Middle) is not { } rig) return false;
        drag.Rig = rig;
        drag.Before = places.ToArray();
        drag.Places = places.ToArray();
        var part = drag.Handle.Part;
        var axis = AxisOf(part);
        switch (part)
        {
            case GizmoPart.MoveX or GizmoPart.MoveY or GizmoPart.MoveZ:
                return GrabLine(drag, rig.Middle, rig.Axis(axis));
            case GizmoPart.MoveYZ or GizmoPart.MoveZX or GizmoPart.MoveXY:
                return GrabPlane(drag, rig.Middle, rig.Axis(axis));
            case GizmoPart.MoveView:
                return GrabPlane(drag, rig.Middle, _view.Forward);
            case GizmoPart.TurnX or GizmoPart.TurnY or GizmoPart.TurnZ:
                return GrabRing(drag, rig.Middle, rig.Axis(axis), rig.Length);
            case GizmoPart.TurnView:
                return GrabRing(drag, rig.Middle, rig.Toward, rig.Length);
            case GizmoPart.ScaleX or GizmoPart.ScaleY or GizmoPart.ScaleZ:
                return GrabLine(drag, rig.Middle, rig.Own(axis));
            case GizmoPart.ScaleAll:
                drag.Way = Way.Edge;
                return true;
            default:
                if (settings.Box is not { } box) return false;
                drag.Frame = FrameOf(places, things);
                drag.Box = drag.BoxNow = box;
                if (part != GizmoPart.Around) return GrabBox(drag);
                drag.Rig = rig with { Middle = FrameIsThing(things) ? drag.Frame.Position : drag.Frame.Exactly(box.Middle) };
                return GrabRing(drag, drag.Rig.Middle, Exact3.UnitZ, rig.Length);
        }
    }

    /// <summary>Works the new places out from the first ones, and says where the handles stand now.</summary>
    private Exact3 Follow(Drag drag, ReadOnlySpan<GizmoThing> things, in GizmoSettings settings)
    {
        var (rig, part, steps) = (drag.Rig, drag.Handle.Part, settings.Steps);
        var axis = AxisOf(part);
        drag.Before.CopyTo(drag.Places, 0);
        var still = IsStill(drag);
        switch (part)
        {
            case GizmoPart.MoveX or GizmoPart.MoveY or GizmoPart.MoveZ:
            {
                var travelled = still ? 0 : OnStep(rig, axis, Travelled(drag), steps);
                Say(drag.Handle, AxisName(axis), travelled, settings.Unit, DecimalsFor(rig.Middle, steps.Move));
                return Moved(drag, things, drag.Axis * travelled);
            }
            case GizmoPart.MoveYZ or GizmoPart.MoveZX or GizmoPart.MoveXY or GizmoPart.MoveView or GizmoPart.Inside:
            {
                var slid = still ? default : Slid(drag);
                if (steps.Move > 0 && !still) slid = OnSteps(rig, part, slid, steps);
                for (var along = 0; along < (_view.IsFlat ? 2 : 3); along++)
                {
                    if (part is GizmoPart.MoveView or GizmoPart.Inside || along != axis)
                        Say(drag.Handle, AxisName(along), Exact3.Dot(slid, rig.Axis(along)), settings.Unit, DecimalsFor(rig.Middle, steps.Move));
                }
                return Moved(drag, things, slid);
            }
            case GizmoPart.TurnX or GizmoPart.TurnY or GizmoPart.TurnZ or GizmoPart.TurnView or GizmoPart.Around:
            {
                drag.Number = still ? 0 : Stepped(Turned(drag), steps.Turn);
                var degrees = steps.Turn > 0 ? steps.Turn * 180 / Math.PI : 0;
                Say(drag.Handle, "", drag.Number * 180 / Math.PI, "\u00B0", Math.Abs(degrees - Math.Round(degrees)) < 1e-3 && degrees > 0 ? 0 : 1);
                TurnAll(drag, things, drag.Axis, drag.Number);
                return rig.Middle;
            }
            case GizmoPart.ScaleX or GizmoPart.ScaleY or GizmoPart.ScaleZ:
            {
                const double leastGrip = 0.2;
                var grip = Math.Max(Math.Abs(drag.Along), leastGrip * rig.Length);
                var factor = still ? 1 : Factor(1 + Travelled(drag) / grip, steps.Scale);
                ScaleAll(drag, things, _pointer.Uniform ? Every(factor) : new Exact3(1, 1, 1).With(axis, factor));
                Say(drag.Handle, _pointer.Uniform ? "" : AxisName(axis), factor, "\u00D7", 2);
                return rig.Middle;
            }
            case GizmoPart.ScaleAll:
            {
                var moved = _pointer.At - _press;
                var factor = still ? 1 : Factor(Math.Pow(2, (moved.X - moved.Y) / Size), steps.Scale);
                ScaleAll(drag, things, Every(factor));
                Say(drag.Handle, "", factor, "\u00D7", 2);
                return rig.Middle;
            }
            default:
                if (!still) drag.BoxNow = Reshaped(drag, new GizmoField(Step: steps.Move), steps.ToGrid, _pointer.Centered);
                FitBox(drag, things);
                SayBox(drag.Handle, drag.Frame, drag.BoxNow, settings.Unit, DecimalsFor(rig.Middle, steps.Move));
                return settings.Pivot == GizmoPivot.Origin ? drag.Places[ActiveOf(things.Length, settings)].Position : rig.Middle;
        }
    }

    private Exact3 Every(double factor) => new(factor, factor, _view.IsFlat ? 1 : factor);

    private static double OnStep(in Rig rig, int axis, double travelled, in GizmoSteps steps)
    {
        if (!steps.ToGrid || !rig.Axes.IsIdentity) return Stepped(travelled, steps.Move);
        return Stepped(rig.Middle[axis] + travelled, steps.Move) - (steps.Move > 0 ? rig.Middle[axis] : 0);
    }

    private Exact3 OnSteps(in Rig rig, GizmoPart part, Exact3 slid, in GizmoSteps steps)
    {
        var stepped = default(Exact3);
        for (var axis = 0; axis < (_view.IsFlat ? 2 : 3); axis++)
        {
            if (part is GizmoPart.MoveView or GizmoPart.Inside || axis != AxisOf(part))
                stepped += rig.Axis(axis) * OnStep(rig, axis, Exact3.Dot(slid, rig.Axis(axis)), steps);
        }
        return stepped;
    }

    /// <summary>A factor on its steps away from one, and never so near to nought that the thing is lost.</summary>
    private static double Factor(double factor, float step)
    {
        var stepped = 1 + Stepped(factor - 1, step);
        var least = step > 0 ? step : LeastFactor;
        return Math.Abs(stepped) < Math.Min(least, 1) * 0.5 || Math.Abs(stepped) < LeastFactor ? Math.CopySign(least, factor) : stepped;
    }

    private static float Added(float value, double by) => by == 0 ? value : (float)(value + by);

    private static Vector3 Added(Vector3 value, Exact3 by) => new(Added(value.X, by.X), Added(value.Y, by.Y), Added(value.Z, by.Z));

    private static Exact3 Moved(Drag drag, ReadOnlySpan<GizmoThing> things, Exact3 by)
    {
        for (var at = 0; at < things.Length; at++)
        {
            if (things[at].IsTopmost) drag.Places[at] = drag.Before[at] with { Position = Added(drag.Before[at].Position, by) };
        }
        Carry(drag, things);
        return drag.Rig.Middle + by;
    }

    private void TurnAll(Drag drag, ReadOnlySpan<GizmoThing> things, Exact3 axis, double radians)
    {
        if (radians == 0) return;
        var turn = Quaternion.CreateFromAxisAngle((Vector3)axis, (float)Math.IEEERemainder(radians, 2 * Math.Tau));
        for (var at = 0; at < things.Length; at++)
        {
            if (!things[at].IsTopmost) continue;
            var before = drag.Before[at];
            var offset = before.Position - drag.Rig.Middle;
            var place = before with { Position = Added(before.Position, offset.Turned(axis, radians) - offset) };
            if (_view.IsFlat)
            {
                var angle = (float)(before.Angle + radians);
                drag.Places[at] = place with { Angle = angle, Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle) };
            }
            else drag.Places[at] = place with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(before.Rotation, turn)) };
        }
        Carry(drag, things);
    }

    /// <summary>The places spread about the pivot along the handles' axes, and each thing grows along its own: a
    /// sheared thing could not be kept.</summary>
    private static void ScaleAll(Drag drag, ReadOnlySpan<GizmoThing> things, Exact3 factors)
    {
        if (factors == new Exact3(1, 1, 1)) return;
        var rig = drag.Rig;
        for (var at = 0; at < things.Length; at++)
        {
            if (!things[at].IsTopmost) continue;
            var before = drag.Before[at];
            var (offset, spread) = (before.Position - rig.Middle, default(Exact3));
            for (var axis = 0; axis < 3; axis++) spread += rig.Own(axis) * (Exact3.Dot(offset, rig.Own(axis)) * (factors[axis] - 1));
            drag.Places[at] = before with { Position = Added(before.Position, spread), Scale = Scaled(before.Scale, factors) };
        }
        Carry(drag, things);
    }

    /// <summary>A size of nought grows from nothing, or it could never be got back.</summary>
    private static Vector3 Scaled(Vector3 scale, Exact3 factors)
    {
        return new(One(scale.X, factors.X), One(scale.Y, factors.Y), One(scale.Z, factors.Z));

        static float One(float value, double factor) => factor == 1 ? value : value == 0 ? (float)(factor - 1) : (float)(value * factor);
    }

    /// <summary>Puts each carried thing where its topmost carrier takes it.</summary>
    private static void Carry(Drag drag, ReadOnlySpan<GizmoThing> things)
    {
        for (var at = 0; at < things.Length; at++)
        {
            if (things[at].IsTopmost) continue;
            var top = at;
            for (var climbed = 0; climbed < things.Length && (uint)top < (uint)things.Length && !things[top].IsTopmost; climbed++) top = things[top].CarriedBy;
            if ((uint)top >= (uint)things.Length || !things[top].IsTopmost || drag.Places[top] == drag.Before[top]) continue;
            drag.Places[at] = drag.Places[top].Compose(drag.Before[at].Under(drag.Before[top]));
        }
    }

    private static string AxisName(int axis) => axis switch { 0 => "X", 1 => "Y", _ => "Z" };

    private void Say(GizmoHandle handle, string label, double value, string unit, int decimals) => _said.Add((handle, new(label, value, unit, decimals)));

    private void DrawTools(long id, in Rig rig, ReadOnlySpan<GizmoPlace> places, ReadOnlySpan<GizmoThing> things, in GizmoSettings settings)
    {
        var (tool, axes, flat) = (settings.Tool, settings.Axes, _view.IsFlat);
        if (tool == GizmoTool.Box && settings.Box is { } box)
        {
            var drag = _drag is { } going && going.Handle.Id == id ? going : null;
            var reshapes = drag is { Handle.Part: >= GizmoPart.Left and <= GizmoPart.BottomLeft };
            var frame = reshapes ? drag!.Frame : drag != null && !FrameIsThing(things) ? Carried(drag, rig) : FrameOf(places, things);
            DrawBox(id, frame, reshapes ? drag!.BoxNow : drag?.Box ?? box, null, drag, settings.CanTurn);
            return;
        }
        var (moves, turns, scales) = (tool is GizmoTool.Move or GizmoTool.All, tool is GizmoTool.Turn or GizmoTool.All, tool is GizmoTool.Scale or GizmoTool.All);
        var all = tool == GizmoTool.All;
        var every = Has(axes, 0) && Has(axes, 1) && (flat || Has(axes, 2));

        if (moves)
        {
            for (var axis = flat ? 2 : 0; axis < 3; axis++)
            {
                if (Has(axes, (axis + 1) % 3) && Has(axes, (axis + 2) % 3)) DrawPlane(new(id, GizmoPart.MoveYZ + axis), rig, axis);
            }
        }
        if (turns)
        {
            if (!flat && every) DrawViewRing(new(id, GizmoPart.TurnView), rig, all ? ViewRingBesideOthers : ViewRing);
            for (var axis = flat ? 2 : 0; axis < 3; axis++)
            {
                if (Has(axes, axis)) DrawRing(new(id, GizmoPart.TurnX + axis), rig, axis);
            }
        }
        // The far ones first, so that the near one is on top and is the one picked.
        Span<int> order = [0, 1, 2];
        for (var pass = 0; pass < 2; pass++)
        {
            for (var at = 0; at < 2; at++)
            {
                if (Exact3.Dot(rig.Axis(order[at]), rig.Toward) > Exact3.Dot(rig.Axis(order[at + 1]), rig.Toward)) (order[at], order[at + 1]) = (order[at + 1], order[at]);
            }
        }
        foreach (var axis in order)
        {
            if ((flat && axis == 2) || !Has(axes, axis)) continue;
            if (scales) DrawCube(new(id, GizmoPart.ScaleX + axis), rig, axis, all ? CubeBesideOthers : 1, !all);
            if (moves) DrawArrow(new(id, GizmoPart.MoveX + axis), rig, axis, all ? ArrowBesideOthers : 1);
        }
        if (moves && every)
        {
            Dot(new(id, GizmoPart.MoveView), rig.Middle, Style.Handle);
            if (_pointer.OnThing) Offer(new(id, GizmoPart.MoveView), Rank.Zone, 0);
        }
        else if (scales && every) Dot(new(id, GizmoPart.ScaleAll), rig.Middle, Style.Handle, square: true);
    }

    /// <summary>Where a drag that moves or turns several things has taken the box round them.</summary>
    private static GizmoPlace Carried(Drag drag, in Rig now)
    {
        if (drag.Handle.Part != GizmoPart.Around) return GizmoPlace.At((Vector3)(now.Middle - drag.Rig.Middle));
        var middle = drag.Rig.Middle;
        return new((Vector3)(middle - middle.Turned(drag.Axis, drag.Number)), Quaternion.CreateFromAxisAngle((Vector3)drag.Axis, (float)drag.Number), Vector3.One);
    }

    private static bool Has(GizmoAxes axes, int axis) => (axes & (GizmoAxes)(1 << axis)) != 0;

    /// <summary>Nought for a handle that is not shown; the dragged one always is.</summary>
    private float Alpha(GizmoHandle handle, float seen) => _drag?.Handle == handle ? 1 : seen;

    /// <summary>Fades out a line that turns to point at the camera, where it is a dot nobody could follow.</summary>
    private float LineSeen(Exact3 from, Exact3 direction, double length)
    {
        if (!_view.Segment(from, from + direction * length, out var start, out var end)) return 0;
        return Smooth(0.15, 0.3, Vector2.Distance(start, end) * _view.UnitsAt(from) / length);
    }

    private void DrawArrow(GizmoHandle handle, in Rig rig, int index, double reach)
    {
        var axis = rig.Axis(index);
        var alpha = Alpha(handle, LineSeen(rig.Middle, axis, rig.Length));
        if (alpha <= 0) return;
        var tint = Plain(handle, Style.Of(index), alpha);
        var (from, tip) = (rig.Middle + axis * (ShaftFrom * rig.Length), rig.Middle + axis * (reach * rig.Length));
        var foot = tip - axis * (HeadLength * rig.Length);
        var distance = Line(from, foot, Style.LineWidth, tint);
        if (_view.Segment(foot, tip, out var start, out var end)) distance = Math.Min(distance, ToSegment(_pointer.At, start, end) - HeadRadius * Size);
        Offer(handle, Rank.Line, Math.Max(0, distance));
        if (_view.IsFlat)
        {
            var side = Exact3.Cross(axis, rig.Toward) * (HeadRadius * rig.Length);
            Triangle(tip, foot + side, foot - side, tint);
        }
        else Cone(foot, axis, HeadLength * rig.Length, HeadRadius * rig.Length, rig.Toward, tint);
    }

    private void DrawPlane(GizmoHandle handle, in Rig rig, int index)
    {
        var alpha = Alpha(handle, Smooth(0.15, 0.35, Math.Abs(Exact3.Dot(rig.Axis(index), rig.Toward))));
        if (alpha <= 0) return;
        var (u, v) = (rig.Axis((index + 1) % 3) * rig.Length, rig.Axis((index + 2) % 3) * rig.Length);
        Span<Exact3> corners = [rig.Middle + u * PlaneFrom + v * PlaneFrom, rig.Middle + u * PlaneTo + v * PlaneFrom, rig.Middle + u * PlaneTo + v * PlaneTo, rig.Middle + u * PlaneFrom + v * PlaneTo];
        Outline(handle, corners, Style.Of(index), alpha, 0.3f, 1.2f, Rank.Area);
    }

    /// <summary>Four corners, filled faintly and drawn round.</summary>
    private void Outline(GizmoHandle handle, ReadOnlySpan<Exact3> corners, GizmoColor color, float alpha, float fill, float width, Rank rank)
    {
        Span<Vector2> pixels = stackalloc Vector2[4];
        for (var at = 0; at < 4; at++)
        {
            if (_view.PixelOf((Vector3)corners[at]) is not { } pixel) return;
            pixels[at] = pixel;
        }
        Offer(handle, rank, ToPolygon(_pointer.At, pixels));
        if (fill > 0) Quad(corners[0], corners[1], corners[2], corners[3], Plain(handle, color, alpha * fill));
        for (var at = 0; at < 4; at++) Line(pixels[at], pixels[(at + 1) % 4], width, Plain(handle, color, alpha));
    }

    private void DrawRing(GizmoHandle handle, in Rig rig, int index)
    {
        var axis = rig.Axis(index);
        var ring = _drag?.Handle == handle ? Ring.Whole(rig.Middle, axis, rig.Length) : Ring.Facing(rig.Middle, axis, rig.Length, rig.Toward);
        Offer(handle, Rank.Line, Math.Max(0, Draw(ring, Style.LineWidth, Plain(handle, _view.IsFlat ? Style.Handle : Style.Of(index)))));
    }

    private void DrawViewRing(GizmoHandle handle, in Rig rig, double reach) =>
        Offer(handle, Rank.Line, Math.Max(0, Draw(Ring.Whole(rig.Middle, rig.Toward, rig.Length * reach), Style.LineWidth * 0.7f, Plain(handle, Style.Handle, 0.8f))));

    private void DrawCube(GizmoHandle handle, in Rig rig, int index, double reach, bool withLine)
    {
        var axis = rig.Own(index);
        var alpha = Alpha(handle, LineSeen(rig.Middle, axis, rig.Length));
        if (alpha <= 0) return;
        var tint = Plain(handle, Style.Of(index), alpha);
        var (middle, half) = (rig.Middle + axis * (reach * rig.Length), CubeHalf * rig.Length);
        if (withLine) Offer(handle, Rank.Line, Math.Max(0, Line(rig.Middle + axis * (ShaftFrom * rig.Length), middle - axis * half, Style.LineWidth, tint)));
        if (_view.Pixel(middle) is { } pixel) Offer(handle, Rank.Small, Math.Max(0, Away(pixel.X, pixel.Y) - CubeHalf * Size * 1.4));
        if (_view.IsFlat)
        {
            var (u, v) = (rig.Own(0) * half, rig.Own(1) * half);
            Quad(middle - u - v, middle + u - v, middle + u + v, middle - u + v, tint);
        }
        else Cube(middle, rig, half, tint);
    }

    /// <summary>While something is dragged: the line it moves along, or the turn it has made.</summary>
    private void DrawGuides(Drag drag)
    {
        var (rig, part) = (drag.Rig, drag.Handle.Part);
        var none = new GizmoHandle(drag.Handle.Id, GizmoPart.None);
        if (part is >= GizmoPart.MoveX and <= GizmoPart.MoveZ or >= GizmoPart.ScaleX and <= GizmoPart.ScaleZ)
        {
            var reach = drag.Axis * (rig.Length * GuideLength);
            Line(rig.Middle - reach, rig.Middle + reach, 1, Plain(none, Style.Of(AxisOf(part)), 0.6f));
        }
        else if (part is >= GizmoPart.TurnX and <= GizmoPart.TurnView) DrawSweep(rig.Middle, drag.Axis, drag.First, rig.Length, drag.Number, none);
    }

    /// <summary>The slice of a disc from where a turn began to where it is.</summary>
    private void DrawSweep(Exact3 middle, Exact3 axis, Exact3 first, double radius, double radians, GizmoHandle handle)
    {
        radians = Math.Clamp(radians, -Math.Tau, Math.Tau);
        var pieces = Math.Max(1, (int)Math.Ceiling(Math.Abs(radians) / Math.Tau * RingPieces));
        var before = middle + first * radius;
        Line(middle, before, 1.5f, Plain(handle, Style.Hot));
        for (var piece = 1; piece <= pieces; piece++)
        {
            var next = middle + first.Turned(axis, radians * piece / pieces) * radius;
            Triangle(middle, before, next, Plain(handle, Style.Hot, 0.25f));
            before = next;
        }
        Line(middle, before, 1.5f, Plain(handle, Style.Hot));
    }
}
