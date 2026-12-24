// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Gizmos;

/// <summary>Where a thing is in the world, which way it faces and how large it is. In a flat view the turn is
/// <see cref="Angle"/>, clockwise on the screen and counted past a whole turn, and <see cref="Rotation"/> follows
/// it.</summary>
public readonly record struct GizmoPlace(Vector3 Position, Quaternion Rotation, Vector3 Scale, float Angle = 0)
{
    private const float LeastScale = 1e-12f;

    public static readonly GizmoPlace Origin = new(Vector3.Zero, Quaternion.Identity, Vector3.One);

    public static GizmoPlace At(Vector3 position) => Origin with { Position = position };

    public static GizmoPlace Flat(Vector2 position, float angle, Vector2 scale) =>
        new(new(position, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle), new(scale, 1), angle);

    /// <summary>A point of the thing's own space, in the world.</summary>
    public Vector3 Apply(Vector3 point) => (Vector3)Exactly(point);

    internal Exact3 Exactly(Exact3 point) => (point * Scale).Turned(Rotation) + Position;

    internal Exact3 Axis(int axis) => (axis switch { 0 => Exact3.UnitX, 1 => Exact3.UnitY, _ => Exact3.UnitZ }).Turned(Rotation);

    /// <summary><paramref name="local"/>, which is in this place's space, in the world: scales multiply along the
    /// thing's own axes, so nothing shears.</summary>
    public GizmoPlace Compose(in GizmoPlace local) =>
        new(Apply(local.Position), Quaternion.Concatenate(local.Rotation, Rotation), Scale * local.Scale, Angle + local.Angle);

    /// <summary>This place in the space of a <paramref name="parent"/>: <see cref="Compose"/> undoes it.</summary>
    public GizmoPlace Under(in GizmoPlace parent, bool inheritRotation = true, bool inheritScale = true)
    {
        var back = Quaternion.Conjugate(parent.Rotation);
        return new(Divided((Vector3)((Exact3)Position - parent.Position).Turned(back), parent.Scale),
            inheritRotation ? Quaternion.Normalize(Quaternion.Concatenate(Rotation, back)) : Rotation,
            inheritScale ? Divided(Scale, parent.Scale) : Scale,
            inheritRotation ? Angle - parent.Angle : Angle);
    }

    /// <summary>The same, for writing a drag into a thing that has a parent. <paramref name="localBefore"/> and
    /// <paramref name="worldBefore"/> are the thing when the drag began: what the drag did not change keeps its local
    /// value to the last bit, and so does everything after an Esc.</summary>
    public GizmoPlace Inside(in GizmoPlace parent, in GizmoPlace localBefore, in GizmoPlace worldBefore, bool inheritRotation = true, bool inheritScale = true)
    {
        var under = Under(parent, inheritRotation, inheritScale);
        if (Position == worldBefore.Position) under = under with { Position = localBefore.Position };
        if (Scale == worldBefore.Scale) under = under with { Scale = localBefore.Scale };
        if (Rotation == worldBefore.Rotation && Angle == worldBefore.Angle) under = under with { Rotation = localBefore.Rotation, Angle = localBefore.Angle };
        return under;
    }

    private static Vector3 Divided(Vector3 value, Vector3 by) => value / new Vector3(NotNought(by.X), NotNought(by.Y), NotNought(by.Z));

    internal static float NotNought(float value) => MathF.Abs(value) < LeastScale ? LeastScale : value;
}

/// <summary>A picked thing: where it is in the world, and which other picked one carries it - the place in the list of
/// the nearest picked thing above it in the tree, or <see cref="Nothing"/>. A carried one moves with its carrier and is
/// not moved a second time.</summary>
public readonly record struct GizmoThing(GizmoPlace Place, int CarriedBy = GizmoThing.Nothing)
{
    public const int Nothing = -1;

    /// <summary>It moves by itself, so its new place is to be written; a carried one's local place stays as it is.</summary>
    public bool IsTopmost => CarriedBy == Nothing;
}

/// <summary>A box along the axes of the space it is in.</summary>
public readonly record struct GizmoBox(Vector3 Low, Vector3 High)
{
    public Vector3 Middle => (Low + High) / 2;
    public Vector3 HalfSize => (High - Low) / 2;

    public static GizmoBox Around(Vector3 middle, Vector3 halfSize) => new(middle - halfSize, middle + halfSize);

    public static GizmoBox Flat(Vector2 low, Vector2 high) => new(new(low, 0), new(high, 0));
}
