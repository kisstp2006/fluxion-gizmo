// SPDX-License-Identifier: MIT OR Apache-2.0
// Drags handles with a made-up pointer, with no window. Arguments are filters on the tests' names; "picture <folder>" draws the handles into
// a PNG there instead, and "speed" times a frame of them.
using Fluxion.Gizmos;
using Fluxion.Gizmos.Tests;

if (args is ["picture", var folder])
{
    Pictures.Draw(folder);
    return 0;
}

if (args is ["speed"])
{
    const int frames = 20_000;
    foreach (var tool in new[] { GizmoTool.Move, GizmoTool.Turn, GizmoTool.All })
    {
        var hand = new Hand(GizmoView.Space(new(4, 3, 8), Quaternion.CreateFromYawPitchRoll(0.45f, -0.3f, 0), 1, 1280, 720), new GizmoThing(GizmoPlace.At(default))) { Settings = new() { Tool = tool } };
        for (var frame = 0; frame < frames; frame++) hand.Frame(new(700, 350), false);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var frame = 0; frame < frames; frame++) hand.Frame(new(700, 350), false);
        Console.WriteLine($"{tool}: {clock.Elapsed.TotalMicroseconds / frames:F1} microseconds a frame");
    }
    return 0;
}

Action[] tests =
[
    DragTests.MoveFollowsAndNeverDrifts, DragTests.SnappingLandsOnSteps, DragTests.CancelPutsBack, DragTests.CarriedThingsMoveOnce,
    DragTests.NothingIsThrownAway, DragTests.TurnsAreCounted, DragTests.ScalingKeepsTheThing, DragTests.BoxHoldsTheFarSide,
    DragTests.BoxInSpaceLandsOnTheGrid, DragTests.PressesAndKeys, DragTests.SizesAreThePictures, DragTests.TheCompassTurnsTheCamera,
    FieldTests.NumbersFollow, FieldTests.ConeAndDialTurnWithThePointer, FieldTests.PointsAndBoxes,
];
var failed = 0;
foreach (var test in tests)
{
    if (args.Length > 0 && !args.Any(filter => test.Method.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))) continue;
    var clock = System.Diagnostics.Stopwatch.StartNew();
    try
    {
        test();
        Console.WriteLine($"ok    {test.Method.Name} ({clock.ElapsedMilliseconds} ms)");
    }
    catch (Exception error)
    {
        failed++;
        Console.WriteLine($"FAIL  {test.Method.Name}: {(error is InvalidOperationException ? error.Message + "\n" + error.StackTrace : error)}");
    }
}
Console.WriteLine(failed == 0 ? "all passed" : $"{failed} failed");
return failed == 0 ? 0 : 1;
