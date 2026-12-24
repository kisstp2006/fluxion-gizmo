// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Gizmos;

/// <summary>What the handles are seen through: a camera in space, or a plane seen face on. Pixels count from the top
/// left of the view. A flat view is a camera too, so nothing that follows tells them apart but
/// <see cref="IsFlat"/>.</summary>
public readonly record struct GizmoView
{
    /// <summary>Nearer than this to the plane the camera stands in is behind it, in world units.</summary>
    private const double Nearest = 1e-3;
    /// <summary>A drag carries nothing further than this many times its distance from the camera, however near to the
    /// horizon the pointer goes.</summary>
    private const double Farthest = 50;
    /// <summary>The least share of a line's length that counts as seen, and of a plane that counts as facing.</summary>
    private const double LeastSeen = 0.05;

    private readonly Exact3 _eye, _right, _up, _forward;
    /// <summary>Half the picture, across and up: at a distance of one for a perspective camera, anywhere for one
    /// without.</summary>
    private readonly double _halfWidth, _halfHeight;
    /// <summary>How far the middle of the picture is off the way the camera looks, in halves.</summary>
    private readonly double _shiftX, _shiftY;
    private readonly bool _perspective;

    public float Width { get; }
    public float Height { get; }
    /// <summary>A plane, x to the right and y down, whose things have an angle and no depth.</summary>
    public bool IsFlat { get; }

    private GizmoView(Exact3 eye, Exact3 right, Exact3 up, Exact3 forward, double halfWidth, double halfHeight, double shiftX, double shiftY, bool perspective, bool flat, float width, float height)
    {
        (_eye, _right, _up, _forward) = (eye, right, up, forward);
        (_halfWidth, _halfHeight, _shiftX, _shiftY) = (halfWidth, halfHeight, shiftX, shiftY);
        (_perspective, IsFlat, Width, Height) = (perspective, flat, width, height);
    }

    /// <summary>A camera's two matrices, for row vectors as System.Numerics makes them, +y up and right-handed, with
    /// or without perspective, whichever way round its depth runs. Leave out a jitter for antialiasing.</summary>
    public static GizmoView Space(in Matrix4x4 view, in Matrix4x4 projection, float width, float height)
    {
        var right = new Exact3(view.M11, view.M21, view.M31).Direction ?? Exact3.UnitX;
        var up = new Exact3(view.M12, view.M22, view.M32).Direction ?? Exact3.UnitY;
        var back = new Exact3(view.M13, view.M23, view.M33).Direction ?? Exact3.UnitZ;
        var eye = -(right * view.M41 + up * view.M42 + back * view.M43);
        var perspective = projection.M34 != 0;
        var (shiftX, shiftY) = perspective ? (-(double)projection.M31, -(double)projection.M32) : (projection.M41, projection.M42);
        return new(eye, right, up, -back, 1.0 / projection.M11, 1.0 / projection.M22, shiftX, shiftY, perspective, false, width, height);
    }

    /// <summary>A camera at <paramref name="eye"/> that looks along its own -z. <paramref name="fieldOfView"/> is from
    /// the top to the bottom, in radians.</summary>
    public static GizmoView Space(Vector3 eye, Quaternion rotation, float fieldOfView, float width, float height)
    {
        var half = Math.Tan(fieldOfView / 2.0);
        return new(eye, Exact3.UnitX.Turned(rotation), Exact3.UnitY.Turned(rotation), (-Exact3.UnitZ).Turned(rotation),
            half * width / height, half, 0, 0, true, false, width, height);
    }

    /// <summary>A plane seen face on, y down: its middle, how many pixels a unit is, and the camera's turn in radians,
    /// clockwise on the screen.</summary>
    public static GizmoView Flat(float x, float y, float zoomX, float zoomY, float rotation, float width, float height)
    {
        var (sine, cosine) = Math.SinCos(rotation);
        return new(new(x, y, -1), new(cosine, sine, 0), new(sine, -cosine, 0), Exact3.UnitZ,
            width / (2.0 * zoomX), height / (2.0 * zoomY), 0, 0, false, true, width, height);
    }

    internal bool IsUsable => Width > 0 && Height > 0 && double.IsFinite(_halfWidth) && double.IsFinite(_halfHeight) && double.IsFinite(_eye.X + _eye.Y + _eye.Z);

    /// <summary>Where <paramref name="point"/> is seen, or none behind the camera.</summary>
    public Vector2? PixelOf(Vector3 point) => Pixel(point) is { } pixel ? new((float)pixel.X, (float)pixel.Y) : null;

    /// <summary>How much of the world a pixel covers at <paramref name="point"/>; nought behind the camera.</summary>
    public float UnitsPerPixel(Vector3 point) => (float)UnitsAt(point);

    internal double UnitsAt(Exact3 point)
    {
        var depth = _perspective ? Exact3.Dot(point - _eye, _forward) : 1;
        return depth >= Nearest ? depth * (_halfWidth / Width + _halfHeight / Height) : 0;
    }

    /// <summary>One long, from <paramref name="point"/> to the camera.</summary>
    internal Exact3 Toward(Exact3 point) => _perspective ? (_eye - point).Direction ?? -_forward : -_forward;

    internal Exact3 Forward => _forward;

    /// <summary>A direction as the camera sees it: to the right and down, one long when it is square to its look.</summary>
    internal Vector2 Across(Exact3 direction) => new((float)Exact3.Dot(direction, _right), (float)-Exact3.Dot(direction, _up));

    /// <summary>From the camera to <paramref name="point"/>; without end for one without perspective.</summary>
    internal double DistanceTo(Exact3 point) => _perspective ? (point - _eye).Length : double.PositiveInfinity;

    /// <summary>The pixel times its depth, and the depth: these run straight along a line in the world, as pixels
    /// alone do not.</summary>
    private Exact3 Seen(Exact3 point)
    {
        var offset = point - _eye;
        var depth = _perspective ? Exact3.Dot(offset, _forward) : 1;
        var across = Exact3.Dot(offset, _right) / _halfWidth + _shiftX * depth;
        var above = Exact3.Dot(offset, _up) / _halfHeight + _shiftY * depth;
        return new((across + depth) / 2 * Width, (depth - above) / 2 * Height, depth);
    }

    internal (double X, double Y)? Pixel(Exact3 point)
    {
        var seen = Seen(point);
        return seen.Z >= Nearest && double.IsFinite(seen.X + seen.Y) ? (seen.X / seen.Z, seen.Y / seen.Z) : null;
    }

    /// <summary>The part of a line in front of the camera, in pixels.</summary>
    internal bool Segment(Exact3 from, Exact3 to, out Vector2 start, out Vector2 end)
    {
        var a = Seen(from);
        var b = Seen(to);
        (start, end) = (default, default);
        if (a.Z < Nearest && b.Z < Nearest) return false;
        if (a.Z < Nearest) a = Cut(a, b);
        else if (b.Z < Nearest) b = Cut(b, a);
        start = new((float)(a.X / a.Z), (float)(a.Y / a.Z));
        end = new((float)(b.X / b.Z), (float)(b.Y / b.Z));
        return true;

        static Exact3 Cut(Exact3 behind, Exact3 front) => behind + (front - behind) * ((Nearest - behind.Z) / (front.Z - behind.Z)) is var cut ? cut with { Z = Nearest } : behind;
    }

    /// <summary>The furthest a drag that starts at <paramref name="origin"/> may go.</summary>
    private double Reach(Exact3 origin) => Farthest * Math.Max(_perspective ? Math.Abs(Exact3.Dot(origin - _eye, _forward)) : 0, UnitsAt(origin) * Height);

    /// <summary>How far along a line the point is that is seen nearest to <paramref name="pointer"/>. Worked out on
    /// the screen, where a line that runs away ends at its vanishing point: a pointer on it or past it is as far as a
    /// drag goes. None for a line that starts behind the camera.</summary>
    internal double? AlongLine(Exact3 origin, Exact3 direction, Vector2 pointer)
    {
        var start = Seen(origin);
        if (start.Z < Nearest) return null;
        var slope = Seen(origin + direction) - start;
        var (startX, startY) = (start.X / start.Z, start.Y / start.Z);
        var (runX, runY) = (slope.X - startX * slope.Z, slope.Y - startY * slope.Z);
        var run = Math.Sqrt(runX * runX + runY * runY);
        if (run <= 0 || !double.IsFinite(run)) return null;
        var pixels = ((pointer.X - startX) * runX + (pointer.Y - startY) * runY) / run;
        run = Math.Max(run, LeastSeen * start.Z / UnitsAt(origin));
        var reach = Reach(origin);
        var left = run - pixels * slope.Z;
        return left <= 0 ? Math.CopySign(reach, pixels) : Math.Clamp(pixels * start.Z / left, -reach, reach);
    }

    /// <summary>Where <paramref name="pointer"/> meets a plane; at the horizon and above it, as far as a drag goes in
    /// that direction. None for a plane seen edge on.</summary>
    internal Exact3? OnPlane(Exact3 origin, Exact3 normal, Vector2 pointer)
    {
        var across = (2.0 * pointer.X / Width - 1 - _shiftX) * _halfWidth;
        var above = (1 - 2.0 * pointer.Y / Height - _shiftY) * _halfHeight;
        var from = _perspective ? _eye : _eye + _right * across + _up * above;
        var way = _perspective ? (_forward + _right * across + _up * above).Direction ?? _forward : _forward;
        var height = Exact3.Dot(origin - from, normal);
        var facing = Exact3.Dot(way, normal);
        if (_perspective ? Math.Abs(height) < Nearest : Math.Abs(facing) < LeastSeen) return null;
        // The foot of the camera on the plane, and how far from it the pointer's ray comes down.
        var flat = way - normal * facing;
        if (flat.Direction is not { } outward) return from + normal * height;
        var reach = Reach(origin) + (origin - from).Length;
        var distance = _perspective && height * facing <= 0 ? reach : Math.Clamp(height / facing * flat.Length, -reach, reach);
        return from + normal * height + outward * distance;
    }
}
