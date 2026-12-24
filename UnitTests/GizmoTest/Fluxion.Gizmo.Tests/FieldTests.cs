// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Gizmos.Tests;

internal static class FieldTests
{
    private const int Drags = 1500;

    /// <summary>Hovers, presses, wanders, drags to an end and lets go; or cancels. None when the press met something
    /// else.</summary>
    private static T? Drag<T>(GizmoView view, T value, GizmoPart part, Vector2 from, Vector2 to, bool cancel, Func<Gizmo, T, GizmoAnswer<T>> handle) where T : struct, IEquatable<T>
    {
        var gizmo = new Gizmo();
        var first = value;
        GizmoAnswer<T> Frame(Vector2 at, bool down, bool cancelled = false)
        {
            gizmo.Begin(view, new(at, down, Cancel: cancelled));
            var answer = handle(gizmo, value);
            gizmo.End();
            Test.That(answer.Changed == !answer.Value.Equals(value), "changed says so");
            value = answer.Value;
            return answer;
        }
        Frame(from, false);
        if (gizmo.Active?.Part != part) return null;
        Test.That(gizmo.Text.Length > 0, "a small handle says its value when the pointer is on it");
        Frame(from, true);
        Test.That(Frame(from, true).Value.Equals(first), "a press changes nothing");
        Frame((from + to) / 2 + new Vector2(80, -70), true);
        Test.That(Frame(to, true).Before.Equals(first), "what it was is kept");
        if (cancel)
        {
            Test.That(Frame(to, true, true) is { Phase: GizmoPhase.Cancelled } back && back.Value.Equals(first), "a cancel gives it back");
            return null;
        }
        Test.That(Frame(to, false).Phase == GizmoPhase.Finished, "let go");
        return value;
    }

    private static Vector2 Pixel(in GizmoView view, Vector3 at) => view.PixelOf(at) ?? new(float.NaN);

    public static void NumbersFollow()
    {
        var random = new Random(11);
        var (radii, ranges, angles, reaches) = (0, 0, 0, 0);
        var field = new GizmoField("Reach", " m");
        for (var drag = 0; drag < Drags; drag++)
        {
            var middle = random.Vector(5);
            var view = random.ViewOf(middle);
            var units = view.UnitsPerPixel(middle);
            var (size, wanted) = (units * random.Between(60, 200), units * random.Between(5, 250));
            var way = Vector3.Normalize(random.Vector(1) + new Vector3(0.01f, 0, 0));
            var cancel = drag % 5 == 0;

            var near = 0.002 * wanted + units * 0.3;
            if (Drag(view, size, GizmoPart.Radius, Pixel(view, middle + Vector3.UnitX * size), Pixel(view, middle + Vector3.UnitX * wanted), cancel, (gizmo, value) => gizmo.Radius(1, middle, value, field)) is { } radius)
            {
                Test.Near(radius, wanted, near, "a ball's dot goes with the pointer");
                radii++;
            }
            if (Drag(view, size, GizmoPart.Reach, Pixel(view, middle + way * size), Pixel(view, middle + way * wanted), cancel, (gizmo, value) => gizmo.Range(1, middle, way, value, field)) is { } range)
            {
                Test.Near(range, wanted, near, "and so does the end of a range");
                ranges++;
            }

            var cone = new GizmoCone(size, random.Between(0.15f, 1.25f));
            var toward = random.Next(2) == 0 ? way : Vector3.Normalize(way * 0.1f + Vector3.UnitY);
            // The rim's dot is where the drawn cone says.
            var probe = new Gizmo();
            probe.Begin(view, new(default, false));
            probe.Cone(1, middle, toward, cone, field, field);
            probe.End();
            var dots = probe.Marks.ToArray().Where(mark => !mark.IsLine && mark.Color.R == 255).Select(mark => mark.A).Distinct().ToArray();
            if (dots.Length < 2) continue;
            var rim = dots[0];
            if (Drag(view, cone, GizmoPart.Angle, rim, Pixel(view, middle + toward * size * 0.5f), cancel, (gizmo, value) => gizmo.Cone(1, middle, toward, value, field, field with { Most = MathF.PI / 2 })) is { } narrowed)
            {
                Test.That(narrowed.Reach == cone.Reach && narrowed.Angle >= 0 && narrowed.Angle <= MathF.PI / 2, "the rim changes the width alone");
                angles++;
            }
            if (Drag(view, cone, GizmoPart.Reach, Pixel(view, middle + toward * size), Pixel(view, middle + toward * wanted), cancel, (gizmo, value) => gizmo.Cone(1, middle, toward, value, field, field)) is { } reached)
            {
                Test.That(reached.Angle == cone.Angle, "its middle changes how far it goes alone");
                Test.Near(reached.Reach, wanted, near, "with the pointer");
                reaches++;
            }
        }
        Test.That(Math.Min(Math.Min(radii, ranges), Math.Min(angles, reaches)) > Drags / 5, $"too few drags: {radii} {ranges} {angles} {reaches}");
    }

    public static void ConeAndDialTurnWithThePointer()
    {
        var view = GizmoView.Space(new(0, 0, 10), Quaternion.Identity, 1, 1280, 720);
        var steps = new GizmoField("Cone", "", MathF.PI / 36, Most: MathF.PI);
        var reach = new GizmoField("Reach", " m", 0.5f);
        var cone = new GizmoCone(3, MathF.PI / 6);
        Vector3 Rim(double half) => new((float)Math.Sin(half) * 3, (float)-Math.Cos(half) * 3 + 1, 0);
        var wider = Drag(view, cone, GizmoPart.Angle, Pixel(view, Rim(Math.PI / 6)), Pixel(view, Rim(0.79)), false, (gizmo, value) => gizmo.Cone(1, new(0, 1, 0), -Vector3.UnitY, value, reach, steps));
        Test.Near(wider!.Value.Angle, Math.PI / 4, 1e-5, "forty-five degrees from its middle, on a step of five");
        var longer = Drag(view, cone, GizmoPart.Reach, Pixel(view, new(0, -2, 0)), Pixel(view, new(0, -8.6f, 0)), false, (gizmo, value) => gizmo.Cone(1, new(0, 1, 0), -Vector3.UnitY, value, reach, steps));
        Test.That(longer!.Value.Reach == 9.5f, $"nine and a half, on a step of a half, not {longer.Value.Reach}");
        // From above its rim is dragged by the near side too.
        var above = GizmoView.Space(new(0, 8, 8), Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 4), 1, 1280, 720);
        var foot = 1 - 3 * MathF.Cos(MathF.PI / 6);
        var nearer = Drag(above, cone, GizmoPart.Angle, Pixel(above, new(0, foot, 1.5f)), Pixel(above, new(0, foot, 1 - foot)), false, (gizmo, value) => gizmo.Cone(1, new(0, 1, 0), -Vector3.UnitY, value, reach, steps));
        Test.Near(nearer!.Value.Angle, Math.PI / 4, 1e-5, "the dot on the near side widens it");
        var probe = new Gizmo();
        for (var frame = 0; frame < 2; frame++)
        {
            probe.Begin(above, new(Pixel(above, new(0, foot, 1.5f)), false));
            probe.Cone(1, new(0, 1, 0), -Vector3.UnitY, cone, reach, steps with { IsWrittenWhole = true });
            probe.End();
        }
        Test.That(probe.Text == "Reach 3.0 m  Cone 60\u00B0", $"from edge to edge, not {probe.Text}");
        var dial = Drag(view, 0f, GizmoPart.Angle, new(640 + 93 * 0.6f, 360), new(640, 360 - 93 * 0.6f), false, (gizmo, value) => gizmo.Angle(1, default, Vector3.UnitZ, Vector3.UnitX, value, steps));
        Test.Near(dial!.Value, Math.PI / 2, 1e-5, "a dial's quarter turn");
    }

    public static void PointsAndBoxes()
    {
        var random = new Random(12);
        var (points, boxes) = (0, 0);
        for (var drag = 0; drag < Drags; drag++)
        {
            var place = random.Place(5);
            var view = random.ViewOf(place.Position);
            var units = view.UnitsPerPixel(place.Position);
            var target = place.Position + new Vector3(random.Between(-90, 90), 0, random.Between(-90, 90)) * units;
            var seen = Math.Abs(Vector3.Dot(Vector3.UnitY, Ray(view, place.Position)));
            if (seen > 0.3 && Drag(view, place.Position, GizmoPart.Point, Pixel(view, place.Position), Pixel(view, target), drag % 5 == 0, (gizmo, value) => gizmo.Point(1, value, new("", " m"), Vector3.UnitY)) is { } point)
            {
                Test.Near(point, target, units, "a point goes across its plane");
                Test.Near(point.Y, place.Position.Y, 1e-5, "and does not leave it");
                points++;
            }

            var half = units * new Vector3(random.Between(70, 140), random.Between(70, 140), random.Between(70, 140));
            var frame = place with { Scale = new(random.Between(0.5f, 2)) };
            var box = GizmoBox.Around(default, half);
            var end = frame.Apply(new(half.X * 1.5f, 0, 0));
            var centered = drag % 2 == 0;
            if (Drag(view, box, GizmoPart.Right, Pixel(view, frame.Apply(new(half.X, 0, 0))), Pixel(view, end), drag % 5 == 0, (gizmo, value) => gizmo.Box(1, frame, value, new("", " m"), centered)) is not { } grown) continue;
            Test.Near(grown.High.X, half.X * 1.5, half.X * 0.02, "a side goes with the pointer");
            Test.Near(grown.Low.X, centered ? -half.X * 1.5 : -half.X, centered ? half.X * 0.02 : 0, "the other is held, or goes the other way");
            Test.That(grown.High.Y == box.High.Y && grown.Low.Z == box.Low.Z, "the rest stays");
            boxes++;
        }
        Test.That(points > Drags / 5 && boxes > Drags / 5, $"too few drags: {points} {boxes}");
        var flat = GizmoView.Flat(0, 0, 2, 2, 0, 800, 600);
        var grid = Drag(flat, new Vector3(3, 4, 0), GizmoPart.Point, new(406, 308), new(453, 341), false, (gizmo, value) => gizmo.Point(1, value, new("", " px", 16)));
        Test.That(grid == new Vector3(32, 16, 0), $"a stepped point is on the grid, not at {grid}");
        var card = GizmoBox.Flat(new(-20, -20), new(20, 20));
        GizmoBox? Sized(float end) => Drag(flat, card, GizmoPart.Right, new(440, 300), new(end, 300), false, (gizmo, value) => gizmo.Box(1, GizmoPlace.Origin, value, new("", " px", Least: 10, Most: 60)));
        Test.That(Sized(700)!.Value.High.X == 40 && Sized(200)!.Value.High.X == -10, "a box keeps to its limits");
        var strange = Drag(flat, 5f, GizmoPart.Radius, new(410, 300), new(500, 300), false, (gizmo, value) => gizmo.Radius(1, default, value, new("", "", Least: 8, Most: 2)));
        Test.That(strange == 8, "limits the wrong way round break nothing");
    }

    private static Vector3 Ray(in GizmoView view, Vector3 at)
    {
        // The way the camera looks at a point: what moves away without moving on the screen.
        var pixel = Pixel(view, at);
        var best = Vector3.UnitZ;
        var least = float.MaxValue;
        for (var a = 0; a < 40; a++)
        {
            for (var b = 0; b < 40; b++)
            {
                var (up, round) = (MathF.PI * a / 39, MathF.PI * b / 39);
                var way = new Vector3(MathF.Sin(up) * MathF.Cos(round), MathF.Cos(up), MathF.Sin(up) * MathF.Sin(round));
                var off = Vector2.Distance(Pixel(view, at + way * 0.1f), pixel);
                if (off < least) (least, best) = (off, way);
            }
        }
        return best;
    }
}
