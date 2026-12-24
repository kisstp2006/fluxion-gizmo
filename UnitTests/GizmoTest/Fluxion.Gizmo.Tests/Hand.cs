// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Gizmos.Tests;

/// <summary>A gizmo with a hand on the pointer, and the things it moves, written back each frame as a program
/// would.</summary>
internal sealed class Hand(GizmoView view, params GizmoThing[] things)
{
    public readonly Gizmo Gizmo = new();
    public GizmoView View = view;
    public GizmoThing[] Things = things;
    public GizmoSettings Settings = new();
    public GizmoPhase Phase;
    public GizmoPlace[] Before = [];
    public long Id;
    public bool Uniform, Centered, Over = true;

    public GizmoPlace this[int at] => Things[at].Place;

    public GizmoPart? Part => Gizmo.Active?.Part;

    public void Frame(Vector2 at, bool down, bool cancel = false)
    {
        Gizmo.Begin(View, new GizmoPointer(at, down, Over, cancel, Uniform, Centered));
        var moved = Gizmo.Transform(Things, Settings, Id);
        (Phase, Before) = (moved.Phase, moved.Before.ToArray());
        for (var thing = 0; thing < Things.Length; thing++) Things[thing] = Things[thing] with { Place = moved.Places[thing] };
        Gizmo.End();
    }

    /// <summary>Presses what is at <paramref name="at"/>; false when it is not <paramref name="part"/>.</summary>
    public bool Press(Vector2 at, GizmoPart part)
    {
        Frame(at, false);
        if (Part != part) return false;
        Frame(at, true);
        return true;
    }

    public void Release(Vector2 at) => Frame(at, false);

    /// <summary>World units that the handles' size covers at a point.</summary>
    public float Length(Vector3 at) => View.UnitsPerPixel(at) * Gizmo.Style.Size;

    public Vector2 Pixel(Vector3 at) => View.PixelOf(at) ?? new(float.NaN);
}

internal static class Test
{
    public static void That(bool good, string what)
    {
        if (!good) throw new InvalidOperationException(what);
    }

    public static void Near(double value, double wanted, double within, string what) => That(Math.Abs(value - wanted) <= within, $"{what}: {value}, not {wanted}");

    public static void Near(Vector3 value, Vector3 wanted, double within, string what) => That(Vector3.Distance(value, wanted) <= within, $"{what}: {value}, not {wanted}");

    public static float Between(this Random random, float low, float high) => low + (high - low) * random.NextSingle();

    public static Vector3 Vector(this Random random, float most) => new(random.Between(-most, most), random.Between(-most, most), random.Between(-most, most));

    public static Quaternion Turn(this Random random) => Quaternion.Normalize(new(random.Between(-1, 1), random.Between(-1, 1), random.Between(-1, 1), random.Between(0.05f, 1)));

    public static GizmoPlace Place(this Random random, float most) => new(random.Vector(most), random.Turn(), new(random.Between(0.2f, 3), random.Between(0.2f, 3), random.Between(0.2f, 3)));

    /// <summary>A camera that sees <paramref name="target"/> somewhere near its middle, with perspective or
    /// without.</summary>
    public static GizmoView ViewOf(this Random random, Vector3 target)
    {
        const float width = 1280, height = 720;
        var away = random.Between(2, 40);
        var direction = Vector3.Normalize(random.Vector(1) + new Vector3(0, 0.01f, 0));
        var view = Matrix4x4.CreateLookAt(target + direction * away, target + random.Vector(away * 0.1f), MathF.Abs(direction.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY);
        var projection = random.Next(4) == 0
            ? Matrix4x4.CreateOrthographic(away * width / height, away, 0.1f, 500)
            : Matrix4x4.CreatePerspectiveFieldOfView(random.Between(0.5f, 1.6f), width / height, 0.1f, 500);
        return GizmoView.Space(view, projection, width, height);
    }

    public static GizmoView FlatView(this Random random, Vector2 middle) =>
        GizmoView.Flat(middle.X + random.Between(-20, 20), middle.Y + random.Between(-20, 20), random.Between(0.5f, 4), random.Between(0.5f, 4), random.Next(2) * random.Between(-3, 3), 1280, 720);
}
