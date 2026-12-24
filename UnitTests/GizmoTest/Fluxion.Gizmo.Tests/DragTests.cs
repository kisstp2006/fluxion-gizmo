// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Gizmos.Tests;

internal static class DragTests
{
    private const int Drags = 3000;
    private static readonly Vector3[] Units = [Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ];

    /// <summary>A thing follows the pointer along an arrow, wherever the pointer went in between.</summary>
    public static void MoveFollowsAndNeverDrifts()
    {
        var random = new Random(1);
        var done = 0;
        for (var drag = 0; drag < Drags; drag++)
        {
            var place = random.Place(random.Next(5) == 0 ? 2000 : 20);
            var view = random.ViewOf(place.Position);
            var local = random.Next(2) == 0;
            var axis = random.Next(3);
            var way = local ? Vector3.Transform(Units[axis], place.Rotation) : Units[axis];
            Vector3? landed = null;
            for (var path = 0; path < 2; path++)
            {
                var hand = new Hand(view, new GizmoThing(place)) { Settings = new() { Space = local ? GizmoSpace.Local : GizmoSpace.World } };
                var length = hand.Length(place.Position);
                var travel = length * new Random(drag).Between(-1.5f, 3);
                var target = place.Position + way * (0.5f * length + travel);
                if (!hand.Press(hand.Pixel(place.Position + way * (0.5f * length)), GizmoPart.MoveX + axis)) break;
                var end = hand.Pixel(target);
                if (!float.IsFinite(end.X)) break;
                for (var step = 0; step < 6 * path; step++) hand.Frame(new(random.Between(-200, 1500), random.Between(-200, 900)), true);
                hand.Frame(end, true);
                hand.Release(end);
                Test.That(hand.Phase == GizmoPhase.Finished, "a drag let go is finished");
                var spread = Vector2.Distance(hand.Pixel(place.Position + way * length), hand.Pixel(place.Position)) / hand.Gizmo.Style.Size;
                Test.Near(hand[0].Position, place.Position + way * travel, 0.05 * length / Math.Min(1, spread) + place.Position.Length() * 1e-6, "the thing follows the pointer");
                Test.That(hand[0].Rotation == place.Rotation && hand[0].Scale == place.Scale, "a move only moves");
                Test.That(landed is null || landed == hand[0].Position, "the way there does not count");
                landed = hand[0].Position;
                done++;
            }
        }
        Test.That(done > Drags, $"only {done} drags were made");
    }

    /// <summary>Snapped values are exactly on their steps: from where they began, or on the grid.</summary>
    public static void SnappingLandsOnSteps()
    {
        var random = new Random(2);
        var done = 0;
        double[] steps = [0.25, 0.5, 1, 0.1];
        for (var drag = 0; drag < Drags; drag++)
        {
            var place = random.Place(50);
            var grid = random.Next(2) == 0;
            var step = steps[random.Next(steps.Length)];
            var hand = new Hand(random.ViewOf(place.Position), new GizmoThing(place)) { Settings = new() { Steps = new((float)step, ToGrid: grid) } };
            var length = hand.Length(place.Position);
            var index = random.Next(3);
            var plane = random.Next(2) == 0;
            var hold = plane ? (Units[(index + 1) % 3] + Units[(index + 2) % 3]) * 0.2f : Units[index] * 0.5f;
            var pressed = hand.Pixel(place.Position + hold * length);
            if (!hand.Press(pressed, (plane ? GizmoPart.MoveYZ : GizmoPart.MoveX) + index)) continue;
            hand.Frame(pressed, true);
            Test.That(hand[0] == place, "a press alone moves nothing, not even to the grid");
            hand.Frame(pressed + new Vector2(random.Between(-300, 300), random.Between(-300, 300)), true);
            for (var axis = 0; axis < 3; axis++)
            {
                var (was, now) = ((double)place.Position[axis], hand[0].Position[axis]);
                if (plane == (axis == index))
                {
                    Test.That(now == place.Position[axis], "the other axes keep still");
                    continue;
                }
                var from = grid ? 0 : was;
                Test.That(now == (float)(from + Math.Round((now - from) / step) * step), $"{now} is no step of {step} from {from}");
            }
            done++;
        }
        var flat = GizmoView.Flat(0, 0, 100, 100, 0, 1280, 720);
        for (var tenths = 1; tenths < 60; tenths++)
        {
            var hand = new Hand(flat, new GizmoThing(GizmoPlace.Flat(new(0.013f, 0), 0, Vector2.One))) { Settings = new() { Steps = new(0.1f, ToGrid: true) } };
            Test.That(hand.Press(new(690, 360), GizmoPart.MoveX), "the arrow is found");
            hand.Frame(new(689 + tenths * 10, 360), true);
            Test.That(hand[0].Position.X == (float)(tenths / 10.0), $"{hand[0].Position.X} is not {tenths} tenths as a file would have them");
        }
        Test.That(done > Drags / 3, $"only {done} drags were made");
    }

    /// <summary>Every handle of every tool: a cancel gives the first places back to the last bit, in the world and in a
    /// parent, and nothing new starts until the button is pressed again.</summary>
    public static void CancelPutsBack()
    {
        var random = new Random(3);
        var parts = new HashSet<GizmoPart>();
        for (var drag = 0; drag < Drags; drag++)
        {
            var flat = random.Next(3) == 0;
            var parent = flat ? GizmoPlace.Flat(new(random.Between(-90, 90), 7), random.Between(-9, 9), new(2, 3)) : random.Place(10);
            var local = flat ? GizmoPlace.Flat(new(random.Between(-90, 90), 5), random.Between(-9, 9), new(0.3f, 1.7f)) : random.Place(10);
            var place = parent.Compose(local);
            var other = place with { Position = place.Position + new Vector3(1.3f, 0.7f, 0) };
            var view = flat ? random.FlatView(new(place.Position.X, place.Position.Y)) : random.ViewOf(place.Position);
            GizmoThing[] things = random.Next(2) == 0 ? [new(place)] : [new(other), new(place)];
            var hand = new Hand(view, [.. things])
            {
                Settings = new()
                {
                    Tool = (GizmoTool)random.Next(1, 6), Space = (GizmoSpace)random.Next(2), Pivot = (GizmoPivot)random.Next(2),
                    Box = GizmoBox.Around(things.Length == 1 ? default : place.Position, new(2, 3, flat ? 0 : 4)),
                },
            };
            var length = hand.Length(place.Position);
            var pressed = hand.Pixel(place.Position) + new Vector2(random.Between(-130, 130), random.Between(-130, 130));
            // The nearest handle on a straight way to the pivot.
            for (var step = 0; step < 24 && hand.Part == null; step++) hand.Frame(pressed = Vector2.Lerp(pressed, hand.Pixel(place.Position), 0.1f), false);
            if (hand.Part is not { } part) continue;
            hand.Frame(pressed, true);
            for (var step = 0; step < 3; step++) hand.Frame(pressed + new Vector2(random.Between(-400, 400), random.Between(-400, 400)), true);
            Test.That(hand.Things.All(thing => float.IsFinite(thing.Place.Position.Length() + thing.Place.Scale.Length() + thing.Place.Rotation.Length())), $"{part} gave no number");
            Test.That(hand.Before.SequenceEqual(things.Select(thing => thing.Place)), "what it was is given beside what it is");
            hand.Frame(pressed + new Vector2(50, 20), true, cancel: true);
            Test.That(hand.Phase == GizmoPhase.Cancelled && hand.Things.SequenceEqual(things), $"{part} was not put back");
            Test.That(hand.Things[^1].Place.Inside(parent, local, place) == local, "nor inside its parent");
            hand.Frame(pressed, true);
            Test.That(!hand.Gizmo.IsDragging, "a button still held starts nothing");
            parts.Add(part);
        }
        Test.That(parts.Count >= 24, $"only {parts.Count} kinds of handle were met: {string.Join(' ', parts)}");
    }

    /// <summary>A parent, its child and the child's child picked with a stranger: each is carried once.</summary>
    public static void CarriedThingsMoveOnce()
    {
        var random = new Random(4);
        var done = 0;
        for (var drag = 0; drag < Drags; drag++)
        {
            var parent = random.Place(5) with { Scale = new(random.Between(0.5f, 2)) };
            var (child, grandchild) = (random.Place(3), random.Place(3));
            var placed = parent.Compose(child);
            // The child's child stands before its carriers in the list.
            GizmoThing[] things = [new(placed.Compose(grandchild), 2), new(random.Place(5)), new(placed, 3), new(parent)];
            var tool = (GizmoTool)random.Next(1, 4);
            var hand = new Hand(random.ViewOf(parent.Position), [.. things]) { Settings = new() { Tool = tool } };
            var length = hand.Length(parent.Position);
            var hold = tool == GizmoTool.Turn ? (Units[0] + Units[1]) * MathF.Sqrt(0.5f) : (tool == GizmoTool.Scale ? Vector3.Transform(Units[0], parent.Rotation) : Units[0]) * 0.5f;
            var pressed = hand.Pixel(parent.Position + hold * length);
            hand.Frame(pressed, false);
            if (hand.Part is null) continue;
            hand.Uniform = true;
            hand.Frame(pressed, true);
            hand.Frame(pressed + new Vector2(random.Between(-90, 90), random.Between(-90, 90)), true);
            var size = hand[3].Scale.Length() / parent.Scale.Length() * 1e-3 + 2e-3;
            Test.Near(hand[2].Position, hand[3].Compose(child).Position, size, "the child is where its parent takes it");
            Test.Near(hand[0].Position, hand[3].Compose(parent.Compose(child).Compose(grandchild).Under(parent)).Position, size * 5, "and so is its child");
            if (tool == GizmoTool.Move) Test.Near(hand[1].Position - things[1].Place.Position, hand[3].Position - parent.Position, 1e-4, "a stranger moves as far");
            done++;
        }
        Test.That(done > Drags / 3, $"only {done} drags were made");
    }

    /// <summary>A pointer at the horizon, above it or far outside the picture takes nothing out of sight.</summary>
    public static void NothingIsThrownAway()
    {
        var random = new Random(5);
        var done = 0;
        for (var drag = 0; drag < Drags; drag++)
        {
            // A low camera that looks almost along the ground.
            var height = random.Between(0.02f, 1.5f);
            var away = random.Between(3, 12);
            var view = GizmoView.Space(new(0, height, away), Quaternion.CreateFromYawPitchRoll(random.Between(-0.3f, 0.3f), random.Between(-0.1f, 0.05f), 0), 1.1f, 1280, 720);
            var hand = new Hand(view, new GizmoThing(GizmoPlace.At(Vector3.Zero))) { Settings = new() { Axes = random.Next(2) == 0 ? GizmoAxes.X | GizmoAxes.Z : GizmoAxes.All } };
            var length = hand.Length(Vector3.Zero);
            var way = random.Next(2) == 0 ? Vector3.UnitZ * 0.6f : new Vector3(0.2f, 0, 0.2f);
            var pressed = hand.Pixel(way * length);
            hand.Frame(pressed, false);
            if (hand.Part is not (GizmoPart.MoveZ or GizmoPart.MoveZX)) continue;
            hand.Frame(pressed, true);
            for (var step = 0; step < 12; step++)
            {
                var at = step < 8 ? pressed - new Vector2(random.Between(-30, 30), step * 40) : new(random.Between(-5000, 5000), random.Between(-5000, 5000));
                hand.Frame(at, true);
                Test.That(hand[0].Position.Length() < 51 * 2 * Math.Max(away, 20), $"{hand.Part} threw it to {hand[0].Position}");
            }
            hand.Frame(pressed, true);
            Test.Near(hand[0].Position, Vector3.Zero, 1e-4 * away, "and back is back");
            done++;
        }
        Test.That(done > Drags / 20, $"only {done} drags were made");
    }

    /// <summary>A ring turned round and round counts whole turns, whole steps, and leaves a thing where it is.</summary>
    public static void TurnsAreCounted()
    {
        var random = new Random(6);
        for (var drag = 0; drag < 300; drag++)
        {
            var flat = GizmoPlace.Flat(new(random.Between(-50, 50), 20), random.Between(-7, 7), Vector2.One);
            var view = random.FlatView(new(flat.Position.X, flat.Position.Y));
            var hand = new Hand(view, new GizmoThing(flat)) { Settings = new() { Tool = GizmoTool.Turn, Steps = new(Turn: MathF.PI / 12) } };
            var length = view.UnitsPerPixel(flat.Position) * hand.Gizmo.Style.Size;
            Vector2 At(double radians) => hand.Pixel(flat.Position + new Vector3((float)Math.Cos(radians), (float)Math.Sin(radians), 0) * length);
            var from = random.Between(0, 6);
            Test.That(hand.Press(At(from), GizmoPart.TurnZ), "the ring is found");
            var steps = random.Next(-60, 60);
            for (var step = 0; step < Math.Abs(steps); step++) hand.Frame(At(from + Math.Sign(steps) * step * Math.PI / 12 + 0.02), true);
            hand.Frame(At(from + steps * Math.PI / 12 + 0.02), true);
            Test.Near(hand[0].Angle - flat.Angle, steps * Math.PI / 12, 1e-5, "steps of fifteen degrees, past a whole turn");
            Test.That(hand[0].Position == flat.Position, "turned where it stands");
            Test.That(hand.Gizmo.Text == new GizmoReading("", steps * 15, "\u00B0", 0).ToString(), $"says {hand.Gizmo.Text} for {steps * 15}");
        }
        for (var drag = 0; drag < Drags; drag++)
        {
            GizmoThing[] things = [new(random.Place(6)), new(random.Place(6)), new(random.Place(6))];
            var middle = (things[0].Place.Position + things[1].Place.Position + things[2].Place.Position) / 3;
            var hand = new Hand(random.ViewOf(middle), [.. things]) { Settings = new() { Tool = GizmoTool.Turn, Pivot = GizmoPivot.Middle } };
            var pressed = hand.Pixel(middle) + Vector2.Transform(new(hand.Gizmo.Style.Size * random.Between(0.2f, 1.2f), 0), Matrix3x2.CreateRotation(random.Between(0, 6)));
            hand.Frame(pressed, false);
            if (hand.Part is null) continue;
            hand.Frame(pressed, true);
            for (var step = 0; step < 4; step++) hand.Frame(pressed += new Vector2(random.Between(-60, 60), random.Between(-60, 60)), true);
            for (var thing = 0; thing < 3; thing++)
            {
                Test.Near(Vector3.Distance(hand[thing].Position, middle), Vector3.Distance(things[thing].Place.Position, middle), 1e-4, "turning keeps the distance to the middle");
                Test.Near(hand[thing].Rotation.Length(), 1, 1e-5, "a turn stays a turn");
                var next = (thing + 1) % 3;
                Test.Near(Vector3.Distance(hand[thing].Position, hand[next].Position), Vector3.Distance(things[thing].Place.Position, things[next].Place.Position), 1e-4, "and the things' distances");
            }
        }
    }

    public static void ScalingKeepsTheThing()
    {
        var random = new Random(7);
        for (var drag = 0; drag < Drags; drag++)
        {
            var place = random.Place(5);
            var snapped = random.Next(2) == 0;
            var hand = new Hand(random.ViewOf(place.Position), new GizmoThing(place)) { Settings = new() { Tool = GizmoTool.Scale, Steps = new(Scale: snapped ? 0.1f : 0) } };
            var axis = random.Next(3);
            var way = Vector3.Transform(Units[axis], place.Rotation) * hand.Length(place.Position);
            if (!hand.Press(hand.Pixel(place.Position + way), GizmoPart.ScaleX + axis)) continue;
            var wanted = random.Between(-1.5f, 3);
            hand.Frame(hand.Pixel(place.Position + way * wanted), true);
            var factor = (double)hand[0].Scale[axis] / place.Scale[axis];
            if (snapped) Test.Near(factor * 10, Math.Round(factor * 10), 1e-4, "a step of the size");
            Test.That(Math.Abs(factor) >= 0.0009, "never nothing");
            Test.Near(factor, wanted, snapped ? 0.11 : 0.02, "the cube goes with the pointer");
            Test.That(hand[0].Position == place.Position && hand[0].Rotation == place.Rotation, "it stays where it is");
            Test.That(hand[0].Scale[(axis + 1) % 3] == place.Scale[(axis + 1) % 3], "and as high as it was");
        }
        var nought = new Hand(GizmoView.Flat(0, 0, 1, 1, 0, 800, 600), new GizmoThing(GizmoPlace.Flat(default, 0, new(0, 1)))) { Settings = new() { Tool = GizmoTool.Scale } };
        Test.That(nought.Press(new(493, 300), GizmoPart.ScaleX), "the cube is found");
        nought.Frame(new(586, 300), true);
        Test.Near(nought[0].Scale.X, 1, 1e-3, "a size of nought can be got back");
    }

    /// <summary>A box's corner goes with the pointer and the one across from it stays.</summary>
    public static void BoxHoldsTheFarSide()
    {
        var random = new Random(8);
        var box = GizmoBox.Flat(new(-10, -5), new(30, 25));
        for (var drag = 0; drag < Drags; drag++)
        {
            var place = GizmoPlace.Flat(new(random.Between(-50, 50), 9), random.Between(-7, 7), new(random.Between(1.5f, 3) * (random.Next(2) * 2 - 1), random.Between(1.5f, 3)));
            var hand = new Hand(GizmoView.Flat(place.Position.X, place.Position.Y, 3, 3, random.Between(-3, 3), 1280, 720), new GizmoThing(place)) { Settings = new() { Tool = GizmoTool.Box, Box = box, Unit = " px" } };
            Vector3 corner = new(box.High.X, box.High.Y, 0), across = new(box.Low.X, box.Low.Y, 0);
            Test.That(hand.Press(hand.Pixel(place.Apply(corner)), GizmoPart.BottomRight), $"the corner is found, not {hand.Part}");
            var target = hand.Pixel(place.Apply(corner + new Vector3(random.Between(-20, 40), random.Between(-15, 40), 0)));
            hand.Uniform = drag % 3 == 1;
            hand.Centered = drag % 3 == 2;
            hand.Frame(target, true);
            if (hand.Uniform) Test.Near(hand[0].Scale.X / place.Scale.X, hand[0].Scale.Y / place.Scale.Y, 1e-4, "it keeps its shape");
            else Test.Near(Vector2.Distance(hand.Pixel(hand[0].Apply(corner)), target), 0, 0.05, "the corner is under the pointer");
            var held = hand.Centered ? box.Middle : across;
            Test.Near(hand[0].Apply(held), place.Apply(held), 2e-3, "what is across from it stays");
        }
        // Several things in a box of the world grow with it, and their places spread.
        GizmoThing[] two = [new(GizmoPlace.Flat(new(0, 0), 0, Vector2.One)), new(GizmoPlace.Flat(new(100, 50), MathF.PI / 2, Vector2.One))];
        var pair = new Hand(GizmoView.Flat(50, 25, 2, 2, 0, 1280, 720), [.. two]) { Settings = new() { Tool = GizmoTool.Box, Box = GizmoBox.Flat(new(-10, -10), new(110, 60)) } };
        Test.That(pair.Press(pair.Pixel(new(110, 25, 0)), GizmoPart.Right), "the side is found");
        pair.Frame(pair.Pixel(new(230, 25, 0)), true);
        Test.Near(pair[1].Position, new(210, 50, 0), 1e-3, "twice as far from the held side");
        Test.Near(pair[1].Scale, new(1, 2, 1), 1e-3, "and twice as long along the world's x, which is its own y");
        Test.Near(pair[0].Scale, new(2, 1, 1), 1e-3, "as the other along its x");
        // The box round several goes with them, moved and turned.
        pair.Release(default);
        pair.Things = [.. two];
        float Left() => pair.Gizmo.Marks.ToArray().Min(mark => mark.A.X);
        Test.That(pair.Press(pair.Pixel(new(50, 40, 0)), GizmoPart.Inside), "the inside is found");
        var left = Left();
        pair.Frame(pair.Pixel(new(80, 30, 0)), true);
        Test.Near(pair[1].Position, new(130, 40, 0), 1e-3, "all are moved");
        Test.Near(Left() - left, 60, 0.01, "and the box with them");
        pair.Release(default);
        pair.Things = [.. two];
        var zone = pair.Pixel(new(110, 60, 0)) + new Vector2(9);
        Test.That(pair.Press(zone, GizmoPart.Around), "the zone outside a corner is found");
        var centre = pair.Pixel(new(50, 25, 0));
        pair.Frame(centre - (zone - centre), true);
        Test.Near(pair[0].Position, new(100, 50, 0), 1e-3, "half a turn about the middle of the box");
        Test.Near(Left(), left, 0.5, "which takes the box onto itself");
    }

    /// <summary>A side in space, on the world's grid.</summary>
    public static void BoxInSpaceLandsOnTheGrid()
    {
        var hand = new Hand(GizmoView.Space(new(4, 3, 8), Quaternion.CreateFromYawPitchRoll(0.45f, -0.3f, 0), 1, 1280, 720), new GizmoThing(GizmoPlace.At(new(0.1f, 0, 0)) with { Scale = new(2, 1, 1) }))
        {
            Settings = new() { Tool = GizmoTool.Box, Box = new(-Vector3.One / 2, Vector3.One / 2), Steps = new(0.5f, ToGrid: true) },
        };
        var right = new Vector3(1.1f, 0, 0);
        Test.That(hand.Press(hand.Pixel(right), GizmoPart.Right), $"the side is found, not {hand.Part}");
        hand.Frame(hand.Pixel(right + new Vector3(1, 0, 0)), true);
        Test.Near(hand[0].Apply(new(0.5f, 0, 0)), new(2, 0, 0), 1e-5, "the side is on the grid");
        Test.Near(hand[0].Apply(new(-0.5f, 0, 0)), new(-0.9f, 0, 0), 1e-5, "the other is where it was");
        Test.That(hand.Gizmo.Text.StartsWith("X 2.9 m"), hand.Gizmo.Text);
    }

    public static void PressesAndKeys()
    {
        var hand = new Hand(GizmoView.Flat(0, 0, 1, 1, 0, 800, 600), new GizmoThing(GizmoPlace.Flat(default, 0, Vector2.One)));
        hand.Frame(new(10, 10), true);
        Test.That(!hand.Gizmo.WantsPointer, "a press on nothing is the view's");
        hand.Frame(new(450, 300), true);
        Test.That(!hand.Gizmo.IsDragging, "a button held on the way starts nothing");
        hand.Frame(new(450, 300), false);
        Test.That(hand.Part == GizmoPart.MoveX, "the arrow is found in the same frame");
        hand.Over = false;
        hand.Frame(new(450, 300), true);
        Test.That(!hand.Gizmo.IsDragging, "nor one that belongs to something else");
        hand.Over = true;
        hand.Frame(new(450, 300), false);
        hand.Frame(new(450, 300), true);
        hand.Over = false;
        hand.Release(new(460, 300));
        Test.That(hand.Phase == GizmoPhase.Finished && hand[0].Position.X == 10, "a press, a move and a release in three frames count in full");
        hand.Over = true;
        hand.Frame(new(410, 300), false);
        Test.That(hand.Part == GizmoPart.MoveView, "the dot wins over the line");
        hand.Frame(new(410, 300), true);
        hand.View = GizmoView.Flat(50, 0, 1, 1, 0, 800, 600);
        hand.Frame(new(410, 300), true);
        Test.Near(hand[0].Position.X, 60, 1e-3, "a view that slides on takes what is held along");
        var other = new GizmoThing(GizmoPlace.Flat(new(7, 7), 0, Vector2.One));
        hand.Id = 5;
        hand.Things = [other];
        hand.Frame(new(430, 300), true);
        Test.That(!hand.Gizmo.IsDragging && hand.Gizmo.WasDropped && hand[0] == other.Place, "other things under another id are not dragged on");
        hand.Frame(new(430, 300), true);
        Test.That(!hand.Gizmo.WasDropped, "which is said once");
        foreach (var view in new[] { hand.View, GizmoView.Space(new(0, 0, 9), Quaternion.Identity, 1, 800, 600) })
        {
            hand.View = view;
            hand.Things = [new(GizmoPlace.At(new(float.NaN, 1, 0)))];
            hand.Frame(new(400, 300), false);
            Test.That(hand.Part == null && hand.Gizmo.Marks.IsEmpty, "a thing that is nowhere has no handles");
        }
        hand.Things = [];
        hand.Frame(new(410, 300), true);
        Test.That(!hand.Gizmo.IsDragging && hand.Gizmo.Marks.IsEmpty, "with nothing picked there is nothing to drag");
    }

    /// <summary>A click on a ball looks from there, or from behind when it is seen from there; a drag turns.</summary>
    public static void TheCompassTurnsTheCamera()
    {
        Vector2 middle = new(700, 60);
        var gizmo = new Gizmo();
        GizmoLook Frame(in GizmoView view, Vector2 at, bool down)
        {
            gizmo.Begin(view, new(at, down));
            var look = gizmo.Compass(9, middle);
            gizmo.End();
            return look;
        }
        var front = GizmoView.Space(new(0, 0, 9), Quaternion.Identity, 1, 800, 600);
        Frame(front, middle, false);
        Test.That(gizmo.Active?.Part == GizmoPart.LookZ && gizmo.WantsPointer, "z points at the camera");
        Test.That(gizmo.Labels.Length == 3 && gizmo.Labels[^1].Text == "Z", "its letter is on top");
        Frame(front, middle, true);
        Test.That(Frame(front, middle, false).From == -Vector3.UnitZ, "the front again is the back");
        Vector2 right = middle + new Vector2(24, 0), above = middle - new Vector2(0, 24);
        Frame(front, right, true);
        Test.That(Frame(front, right, false) is { From: var side, Phase: GizmoPhase.Finished } && side == Vector3.UnitX, "from the right");
        Frame(front, above, true);
        Frame(front, above, true);
        var turned = Frame(front, above + new Vector2(10, 3), true).Turned + Frame(front, above + new Vector2(50, -20), true).Turned;
        var last = Frame(front, above + new Vector2(60, 0), false);
        Test.That(turned + last.Turned == new Vector2(60, 0) && last.From == null, "a drag turns by all it went, and is no click");
        var aside = GizmoView.Space(new(0, 0, 9), Quaternion.CreateFromYawPitchRoll(MathF.PI / 4, 0, 0), 1, 800, 600);
        Frame(aside, default, false);
        Test.That(gizmo.Labels.Length == 3, "all three show aslant");
        var behind = GizmoView.Space(new(0, 0, -9), Quaternion.CreateFromYawPitchRoll(MathF.PI, 0, 0), 1, 800, 600);
        Frame(behind, middle, true);
        Test.That(Frame(behind, middle, false).From == Vector3.UnitZ, "and from behind it is the front");
    }

    public static void SizesAreThePictures()
    {
        foreach (var scale in new[] { 1f, 2f })
        {
            foreach (var away in new[] { 2f, 50f, 900f })
            {
                var hand = new Hand(GizmoView.Space(new(0, 0, away), Quaternion.Identity, 1, 1280, 720), new GizmoThing(GizmoPlace.At(default)));
                hand.Gizmo.Style = hand.Gizmo.Style with { Scale = scale };
                hand.Frame(default, false);
                var (right, top) = (0f, float.MaxValue);
                foreach (var mark in hand.Gizmo.Marks) (right, top) = (Math.Max(right, mark.A.X), Math.Min(top, mark.A.Y));
                Test.Near(right - 640, 93 * scale, 0.5, "the arrow is as long from any distance");
                Test.Near(360 - top, 93 * scale, 0.5, "and as high");
            }
        }
    }
}
