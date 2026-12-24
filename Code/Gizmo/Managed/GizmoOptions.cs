// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Gizmos;

public enum GizmoTool
{
    /// <summary>Only picks: no handles.</summary>
    Select,
    Move,
    Turn,
    Scale,
    /// <summary>A box round the things, dragged by its sides and corners.</summary>
    Box,
    /// <summary>Move, turn and scale at once.</summary>
    All,
}

/// <summary>Whose axes the arrows and the rings follow. Scaling always follows the thing's own.</summary>
public enum GizmoSpace { World, Local }

/// <summary>Where the handles stand and what things turn and grow about: the middle of all, or the origin of
/// <see cref="GizmoSettings.Active"/>.</summary>
public enum GizmoPivot { Middle, Origin }

[Flags]
public enum GizmoAxes { None = 0, X = 1, Y = 2, Z = 4, All = X | Y | Z }

/// <summary>The steps a drag moves in; nought is no step. The program works out what a held key does to them.</summary>
/// <param name="Move">World units.</param>
/// <param name="Turn">Radians.</param>
/// <param name="Scale">A share of the size the drag began with.</param>
/// <param name="ToGrid">Along the world's axes the pivot lands on a multiple of <paramref name="Move"/>, not a whole
/// number of steps from where it began. Along a turned thing's own axes there is no grid.</param>
public readonly record struct GizmoSteps(float Move = 0, float Turn = 0, float Scale = 0, bool ToGrid = false);

public readonly record struct GizmoSettings()
{
    public GizmoTool Tool { get; init; } = GizmoTool.Move;
    public GizmoSpace Space { get; init; }
    public GizmoPivot Pivot { get; init; } = GizmoPivot.Origin;
    public GizmoSteps Steps { get; init; }
    /// <summary>An axis left out is neither moved along, turned about nor scaled along.</summary>
    public GizmoAxes Axes { get; init; } = GizmoAxes.All;
    /// <summary>The place in the list of the thing picked last, whose axes <see cref="GizmoSpace.Local"/> follows; the
    /// last one when it is not given.</summary>
    public int Active { get; init; } = -1;
    /// <summary>The middle of what is seen of the things, if it is known; else the middle of their origins.</summary>
    public Vector3? Middle { get; init; }
    /// <summary>What <see cref="GizmoTool.Box"/> drags: round one thing, in that thing's own space before its scale;
    /// round several, in the world.</summary>
    public GizmoBox? Box { get; init; }
    /// <summary>Off where a turn means nothing: a box is then not turned by its corners.</summary>
    public bool CanTurn { get; init; } = true;
    /// <summary>Written after a distance.</summary>
    public string Unit { get; init; } = " m";
}

/// <summary>The pointer and the keys this frame.</summary>
/// <param name="At">Pixels from the top left of the view.</param>
/// <param name="Down">The button that drags is held.</param>
/// <param name="Over">False while it is over something else: nothing starts, and a drag already going goes on.</param>
/// <param name="Cancel">Puts back what is being dragged: Esc.</param>
/// <param name="Uniform">Scales every axis together, and keeps a box's shape.</param>
/// <param name="Centered">Grows a box about its middle.</param>
/// <param name="OnThing">The pointer is on what is to be moved, which then moves it wherever no handle is nearer.</param>
public readonly record struct GizmoPointer(Vector2 At, bool Down, bool Over = true, bool Cancel = false, bool Uniform = false, bool Centered = false, bool OnThing = false);

/// <summary>What a drag of one of the small handles changes: its name and unit as written beside the pointer, its step
/// and its limits. All are in the value's own measure, and in radians for an angle. A value lands on a multiple of the
/// step; a box grows by whole steps, and its limits are those of its sides' lengths; a point has no limits.</summary>
public readonly record struct GizmoField(string Label = "", string Unit = "", float Step = 0, float Least = 0, float Most = float.MaxValue)
{
    /// <summary>The handle's own colour; <see cref="GizmoStyle.Handle"/> when it is not given.</summary>
    public GizmoColor? Color { get; init; }
    /// <summary>A cone's angle is written from edge to edge, twice what it is from the middle to the edge. It stays as it is in all else.</summary>
    public bool IsWrittenWhole { get; init; }
}

public enum GizmoPhase
{
    Idle,
    /// <summary>The first frame of a drag. The value may have changed already; what it was is given beside it.</summary>
    Started,
    Dragging,
    /// <summary>Let go: the value stays. A quick click may finish without having started.</summary>
    Finished,
    /// <summary>The value is back, to the last bit, to what it was.</summary>
    Cancelled,
}

public enum GizmoPart
{
    None,
    MoveX, MoveY, MoveZ,
    /// <summary>Across the plane square to x, to y and to z.</summary>
    MoveYZ, MoveZX, MoveXY,
    /// <summary>Across the plane that faces the camera.</summary>
    MoveView,
    TurnX, TurnY, TurnZ,
    TurnView,
    ScaleX, ScaleY, ScaleZ, ScaleAll,
    /// <summary>A box's sides: in a flat view y points down and the top is its low side; in space the top is the high
    /// one and the front is towards -z.</summary>
    Left, Right, Top, Bottom, Front, Back,
    TopLeft, TopRight, BottomRight, BottomLeft,
    Inside,
    /// <summary>Just outside a box's corners, where a drag turns it.</summary>
    Around,
    Point, Radius, Reach, Angle,
    /// <summary>The compass's balls, and the plate they are on.</summary>
    LookX, LookY, LookZ, LookAround,
}

/// <summary>What the pointer is on or drags.</summary>
public readonly record struct GizmoHandle(long Id, GizmoPart Part);

/// <summary>One value written beside the pointer.</summary>
public readonly record struct GizmoReading(string Label, double Value, string Unit, int Decimals)
{
    public string Number
    {
        get
        {
            var rounded = Math.Round(Value, Decimals);
            var digits = Math.Abs(rounded).ToString("F" + Decimals, System.Globalization.CultureInfo.InvariantCulture);
            return rounded < 0 ? "\u2212" + digits : digits;
        }
    }

    public override string ToString() => Label.Length > 0 ? $"{Label} {Number}{Unit}" : Number + Unit;
}

/// <summary>What became of a small handle's value this frame.</summary>
/// <param name="Value">What it is now: write it when <paramref name="Changed"/>.</param>
/// <param name="Before">What it was when the drag began, for undo.</param>
public readonly record struct GizmoAnswer<T>(GizmoPhase Phase, GizmoPart Part, T Value, T Before, bool Changed);

/// <summary>What became of the picked things this frame, in the order they were given; good until the next call.</summary>
public readonly ref struct GizmoMove
{
    public GizmoPhase Phase { get; init; }
    public GizmoPart Part { get; init; }
    /// <summary>Some place differs from the one given this frame.</summary>
    public bool Changed { get; init; }
    public ReadOnlySpan<GizmoPlace> Places { get; init; }
    /// <summary>What they were when the drag began, for undo.</summary>
    public ReadOnlySpan<GizmoPlace> Before { get; init; }
}
