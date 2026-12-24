// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Gizmos;

/// <summary>A vector in double precision: a drag is worked out in it, so that a thing far from the origin still lands
/// exactly on its step.</summary>
internal readonly record struct Exact3(double X, double Y, double Z)
{
    private const double LeastLength = 1e-12;

    public static readonly Exact3 UnitX = new(1, 0, 0), UnitY = new(0, 1, 0), UnitZ = new(0, 0, 1);

    public static implicit operator Exact3(Vector3 value) => new(value.X, value.Y, value.Z);

    public static explicit operator Vector3(Exact3 value) => new((float)value.X, (float)value.Y, (float)value.Z);

    public static Exact3 operator +(Exact3 a, Exact3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public static Exact3 operator -(Exact3 a, Exact3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public static Exact3 operator -(Exact3 a) => new(-a.X, -a.Y, -a.Z);

    public static Exact3 operator *(Exact3 a, double factor) => new(a.X * factor, a.Y * factor, a.Z * factor);

    public static Exact3 operator *(Exact3 a, Exact3 b) => new(a.X * b.X, a.Y * b.Y, a.Z * b.Z);

    public static double Dot(Exact3 a, Exact3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    public static Exact3 Cross(Exact3 a, Exact3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    public double Length => Math.Sqrt(Dot(this, this));

    /// <summary>One long, or none for a vector too short to have a direction.</summary>
    public Exact3? Direction => Length is var length && length > LeastLength && double.IsFinite(length) ? this * (1 / length) : null;

    /// <summary>A direction square to this one.</summary>
    public Exact3 Beside => Cross(this, Math.Abs(X) < 0.6 ? UnitX : UnitY).Direction ?? UnitX;

    public double this[int axis] => axis switch { 0 => X, 1 => Y, _ => Z };

    public Exact3 With(int axis, double value) => axis switch { 0 => this with { X = value }, 1 => this with { Y = value }, _ => this with { Z = value } };

    /// <summary>Turned about <paramref name="axis"/>, which is one long, anticlockwise seen from its tip.</summary>
    public Exact3 Turned(Exact3 axis, double radians)
    {
        var (sine, cosine) = Math.SinCos(radians);
        return this * cosine + Cross(axis, this) * sine + axis * (Dot(axis, this) * (1 - cosine));
    }

    public Exact3 Turned(Quaternion rotation)
    {
        var length = Math.Sqrt((double)rotation.X * rotation.X + (double)rotation.Y * rotation.Y + (double)rotation.Z * rotation.Z + (double)rotation.W * rotation.W);
        if (length < LeastLength) return this;
        var around = new Exact3(rotation.X / length, rotation.Y / length, rotation.Z / length);
        return this + Cross(around, Cross(around, this) + this * (rotation.W / length)) * 2;
    }

    /// <summary>Radians from <paramref name="from"/> to <paramref name="to"/>, anticlockwise seen from the tip of
    /// <paramref name="axis"/>.</summary>
    public static double AngleBetween(Exact3 from, Exact3 to, Exact3 axis) => Math.Atan2(Dot(axis, Cross(from, to)), Dot(from, to));
}
