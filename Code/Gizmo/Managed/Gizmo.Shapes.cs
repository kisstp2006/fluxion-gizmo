// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Gizmos;

public sealed partial class Gizmo
{
    /// <summary>Lines are cut off this far outside the picture.</summary>
    private const float Margin = 64;
    private const int RingPieces = 64;

    /// <summary>A circle, or the part of it that is drawn.</summary>
    private readonly record struct Ring(Exact3 Middle, Exact3 Across, Exact3 Down, double Radius, double From, double Sweep)
    {
        public static Ring Whole(Exact3 middle, Exact3 axis, double radius)
        {
            var across = axis.Beside;
            return new(middle, across, Exact3.Cross(axis, across), radius, 0, Math.Tau);
        }

        /// <summary>The part on the camera's side: all of it seen face on, a little over half seen edge on.</summary>
        public static Ring Facing(Exact3 middle, Exact3 axis, double radius, Exact3 toward)
        {
            const double beyond = 0.1;
            var whole = Whole(middle, axis, radius);
            var (across, down) = (Exact3.Dot(toward, whole.Across), Exact3.Dot(toward, whole.Down));
            var seen = Math.Sqrt(across * across + down * down);
            if (seen <= beyond) return whole;
            var half = Math.Acos(-beyond / seen);
            return whole with { From = Math.Atan2(down, across) - half, Sweep = 2 * half };
        }

        public Exact3 At(double share)
        {
            var (sine, cosine) = Math.SinCos(From + Sweep * share);
            return Middle + Across * (cosine * Radius) + Down * (sine * Radius);
        }

        public int Pieces => Math.Max(8, (int)Math.Ceiling(RingPieces * Sweep / Math.Tau));
    }

    private Exact3? NearestToPress(in Ring ring)
    {
        var (nearest, best) = (float.MaxValue, (Exact3?)null);
        for (var piece = 0; piece < ring.Pieces; piece++)
        {
            var (from, to) = (ring.At((double)piece / ring.Pieces), ring.At((piece + 1.0) / ring.Pieces));
            if (!_pressView.Segment(from, to, out var start, out var end) || ToSegment(_press, start, end) is var distance && distance >= nearest) continue;
            var length = (end - start).LengthSquared();
            nearest = distance;
            best = from + (to - from) * (length > 0 ? Math.Clamp(Vector2.Dot(_press - start, end - start) / length, 0, 1) : 0);
        }
        return best;
    }

    private void Mark(in GizmoMark mark, in Tint tint)
    {
        _marks.Add(mark);
        _tints.Add(tint);
    }

    private static Tint Plain(GizmoHandle of, GizmoColor color, float alpha = 1, float light = 1) => new(of, color, light, alpha, true);

    private void Line(Vector2 from, Vector2 to, float width, in Tint tint)
    {
        if (Inside(ref from, ref to)) Mark(new(from, to, default, width * Style.Scale, default), tint);
    }

    /// <summary>Cuts a line to the picture and a little round it; false for one that misses it.</summary>
    private bool Inside(ref Vector2 from, ref Vector2 to)
    {
        var (enter, leave) = (0f, 1f);
        var along = to - from;
        for (var axis = 0; axis < 2; axis++)
        {
            var (low, high) = (-Margin, (axis == 0 ? _view.Width : _view.Height) + Margin);
            if (along[axis] == 0)
            {
                if (from[axis] < low || from[axis] > high) return false;
                continue;
            }
            var (a, b) = ((low - from[axis]) / along[axis], (high - from[axis]) / along[axis]);
            (enter, leave) = (Math.Max(enter, Math.Min(a, b)), Math.Min(leave, Math.Max(a, b)));
        }
        if (!(enter <= leave)) return false;
        (from, to) = (enter > 0 ? from + along * enter : from, leave < 1 ? from + along * leave : to);
        return true;
    }

    /// <summary>Draws a line in the world, and says how far the pointer is from it.</summary>
    private double Line(Exact3 from, Exact3 to, float width, in Tint tint)
    {
        if (!_view.Segment(from, to, out var start, out var end)) return double.MaxValue;
        Line(start, end, width, tint);
        return ToSegment(_pointer.At, start, end) - width * Style.Scale / 2;
    }

    private double Draw(in Ring ring, float width, in Tint tint)
    {
        var nearest = double.MaxValue;
        for (var piece = 0; piece < ring.Pieces; piece++)
            nearest = Math.Min(nearest, Line(ring.At((double)piece / ring.Pieces), ring.At((piece + 1.0) / ring.Pieces), width, tint));
        return nearest;
    }

    private void Triangle(Exact3 a, Exact3 b, Exact3 c, in Tint tint)
    {
        if (_view.PixelOf((Vector3)a) is { } first && _view.PixelOf((Vector3)b) is { } second && _view.PixelOf((Vector3)c) is { } third)
            Mark(new(first, second, third, 0, default), tint);
    }

    private void Quad(Exact3 a, Exact3 b, Exact3 c, Exact3 d, in Tint tint)
    {
        Triangle(a, b, c, tint);
        Triangle(a, c, d, tint);
    }

    private void Disc(Vector2 middle, float radius, in Tint tint, int pieces = 20)
    {
        radius *= Style.Scale;
        var before = middle + new Vector2(radius, 0);
        for (var piece = 1; piece <= pieces; piece++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.Tau * piece / pieces);
            var next = middle + new Vector2(cosine, sine) * radius;
            Mark(new(middle, before, next, 0, default) { IsSlice = true }, tint);
            before = next;
        }
    }

    private void Square(Vector2 middle, float half, in Tint tint)
    {
        half *= Style.Scale;
        var (low, high) = (middle - new Vector2(half), middle + new Vector2(half));
        Mark(new(low, new(high.X, low.Y), high, 0, default), tint);
        Mark(new(low, high, new(low.X, high.Y), 0, default), tint);
    }

    /// <summary>A dot with a dark edge, offered to the pointer.</summary>
    private void Dot(GizmoHandle handle, Exact3 at, GizmoColor color, float alpha = 1, bool square = false)
    {
        if (_view.PixelOf((Vector3)at) is not { } pixel) return;
        const float edge = 1.5f;
        var radius = square ? Style.DotRadius - 1 : Style.DotRadius;
        Offer(handle, Rank.Small, Math.Max(0, Away(pixel.X, pixel.Y) - Style.DotRadius * Style.Scale));
        var dark = new Tint(handle, Style.Edge, 1, alpha, false);
        if (square)
        {
            Square(pixel, radius + edge, dark);
            Square(pixel, radius, Plain(handle, color, alpha));
            return;
        }
        Disc(pixel, radius + edge, dark);
        Disc(pixel, radius, Plain(handle, color, alpha));
    }

    /// <summary>Lighter the more a face turns to the camera, so that a shape shows without a lamp.</summary>
    private static float LightOn(Exact3 normal, Exact3 toward) => (float)(0.72 + 0.28 * Math.Abs(Exact3.Dot(normal, toward)));

    /// <summary>Only the faces towards the camera: with no depth to go by, a far one would cover a near one.</summary>
    private void Cone(Exact3 foot, Exact3 axis, double length, double radius, Exact3 toward, in Tint tint)
    {
        const int pieces = 16;
        var (across, tip) = (axis.Beside, foot + axis * length);
        var before = foot + across * radius;
        for (var piece = 1; piece <= pieces; piece++)
        {
            var outward = across.Turned(axis, Math.Tau * (piece - 0.5) / pieces);
            var next = foot + across.Turned(axis, Math.Tau * piece / pieces) * radius;
            var normal = (outward * length + axis * radius).Direction ?? axis;
            if (Exact3.Dot(normal, toward) > 0) Triangle(tip, before, next, tint with { Light = LightOn(normal, toward) });
            if (Exact3.Dot(axis, toward) < 0) Triangle(foot, before, next, tint with { Light = LightOn(axis, toward) });
            before = next;
        }
    }

    private void Cube(Exact3 middle, in Rig rig, double half, in Tint tint)
    {
        for (var axis = 0; axis < 3; axis++)
        {
            var (u, v) = (rig.Own((axis + 1) % 3) * half, rig.Own((axis + 2) % 3) * half);
            var normal = Exact3.Dot(rig.Own(axis), rig.Toward) < 0 ? -rig.Own(axis) : rig.Own(axis);
            var face = middle + normal * half;
            Quad(face - u - v, face + u - v, face + u + v, face - u + v, tint with { Light = LightOn(normal, rig.Toward) });
        }
    }
}
