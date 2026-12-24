// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;

namespace Fluxion.Gizmos;

/// <summary>Handles for the pointer to drag, one for each view. Nothing is registered: between <see cref="Begin"/> and
/// <see cref="End"/> each frame the program names what has handles now, and gets back what the pointer has done to it.
/// After <see cref="End"/> there are lines and triangles to draw and a text to write.
/// <para>A drag is worked out from where it started, never from last frame's value, so nothing drifts and an Esc gives
/// the first value back.</para></summary>
public sealed partial class Gizmo
{
    /// <summary>What wins when several are under the pointer: a small one over a line through it, a line over the area
    /// it borders, an area over the zone round a box's corners. Among equals the nearer wins, then the later
    /// drawn.</summary>
    private enum Rank { Small, Line, Area, Zone }

    private readonly record struct Tint(GizmoHandle Of, GizmoColor Color, float Light, float Alpha, bool Turns);

    private readonly List<GizmoMark> _marks = [];
    /// <summary>One for each mark: which handle it belongs to, so that it gets its colour when the winner is
    /// known.</summary>
    private readonly List<Tint> _tints = [];
    private readonly List<(GizmoHandle Of, GizmoReading Reading)> _said = [];
    private readonly List<GizmoReading> _readings = [];

    private GizmoView _view;
    private GizmoPointer _pointer;
    private bool _open, _wasDown, _pressed;
    /// <summary>Where the button went down.</summary>
    private Vector2 _press;
    /// <summary>And through what: the camera may have gone on by the frame after.</summary>
    private GizmoView _pressView;
    private (GizmoHandle Handle, Rank Rank, double Distance)? _nearest;
    private Drag? _drag;
    private bool _dragSeen;

    public GizmoStyle Style { get; set; } = new();

    /// <summary>What the pointer is on or drags, after <see cref="End"/>.</summary>
    public GizmoHandle? Active { get; private set; }

    public bool IsDragging => _drag != null;

    /// <summary>After <see cref="End"/>: a drag that had begun ended this frame without a last answer, for what it dragged
    /// was not named or not as many as before. What it did last stands, so close its undo step.</summary>
    public bool WasDropped { get; private set; }

    /// <summary>After <see cref="End"/>: the pointer's press belongs to a handle, so the view picks nothing with
    /// it.</summary>
    public bool WantsPointer => Active != null;

    /// <summary>What to draw over the picture, the first lowest, after <see cref="End"/>.</summary>
    public ReadOnlySpan<GizmoMark> Marks => CollectionsMarshal.AsSpan(_marks);

    /// <summary>The values to write beside the pointer: while dragging, and while on a small handle.</summary>
    public ReadOnlySpan<GizmoReading> Readings => CollectionsMarshal.AsSpan(_readings);

    /// <summary>The same in one line; empty for nothing to say.</summary>
    public string Text => string.Join("  ", _readings);

    /// <summary>The top left of that text, in pixels.</summary>
    public Vector2 TextAt => _pointer.At + new Vector2(18, 12) * Style.Scale;

    private float Size => Style.Size * Style.Scale;

    public void Begin(in GizmoView view, in GizmoPointer pointer)
    {
        (_view, _pointer) = (view, pointer);
        _open = view.IsUsable;
        _pressed = pointer.Down && !_wasDown;
        if (_pressed) (_press, _pressView) = (pointer.At, view);
        _wasDown = pointer.Down;
        _nearest = null;
        _dragSeen = WasDropped = false;
        _marks.Clear();
        _tints.Clear();
        _said.Clear();
        _readings.Clear();
        _labels.Clear();
    }

    /// <summary>Settles what the pointer is on, starts dragging it if it was pressed, and colours the marks. A drag
    /// whose handle was not named this frame is dropped.</summary>
    public void End()
    {
        if (!_dragSeen) Abandon();
        if (!_pointer.Down || _pointer.Cancel) _drag = null;
        if (_drag == null && _pressed && !_pointer.Cancel && _nearest is { } pressed) _drag = new Drag { Handle = pressed.Handle };
        Active = _drag?.Handle ?? _nearest?.Handle;
        for (var at = 0; at < _marks.Count; at++) _marks[at] = _marks[at] with { Color = Shown(_tints[at]) };
        foreach (var (of, reading) in _said)
        {
            if (of == Active) _readings.Add(reading);
        }
        _open = false;
    }

    private GizmoColor Shown(in Tint tint)
    {
        var hot = Active == tint.Of && tint.Turns;
        var other = _drag is { } drag && drag.Handle.Id == tint.Of.Id && drag.Handle != tint.Of && tint.Of.Part is not GizmoPart.None and < GizmoPart.LookX;
        return (hot ? Style.Hot : tint.Color).Shown(tint.Light, tint.Alpha * (other ? Style.Others : 1));
    }

    private void Offer(GizmoHandle handle, Rank rank, double distance)
    {
        if (!_pointer.Over || !(distance <= Style.Reach * Style.Scale)) return;
        if (_nearest is { } best && (rank > best.Rank || (rank == best.Rank && distance > best.Distance))) return;
        _nearest = (handle, rank, distance);
    }

    /// <summary>The pointer is still where it went down and nothing has been done yet, not even a step to the grid.</summary>
    private bool IsStill(Drag drag) => drag.Fresh && _pointer.At == _press && _view == _pressView;

    private double Away(double x, double y) => Math.Sqrt((x - _pointer.At.X) * (x - _pointer.At.X) + (y - _pointer.At.Y) * (y - _pointer.At.Y));

    private static float ToSegment(Vector2 point, Vector2 from, Vector2 to)
    {
        var along = to - from;
        var length = along.LengthSquared();
        var share = length > 0 ? Math.Clamp(Vector2.Dot(point - from, along) / length, 0, 1) : 0;
        return Vector2.Distance(point, from + along * share);
    }

    /// <summary>Nought inside a polygon with no dents, whichever way round it goes; else how far from its edges.</summary>
    private static float ToPolygon(Vector2 point, ReadOnlySpan<Vector2> corners)
    {
        var (nearest, left, right) = (float.MaxValue, false, false);
        for (var at = 0; at < corners.Length; at++)
        {
            var (from, to) = (corners[at], corners[(at + 1) % corners.Length]);
            nearest = Math.Min(nearest, ToSegment(point, from, to));
            var side = (to.X - from.X) * (point.Y - from.Y) - (to.Y - from.Y) * (point.X - from.X);
            left |= side < 0;
            right |= side > 0;
        }
        return left && right ? nearest : 0;
    }

    private static float Smooth(double low, double high, double value)
    {
        var share = Math.Clamp((value - low) / (high - low), 0, 1);
        return (float)(share * share * (3 - 2 * share));
    }

    /// <summary>The nearest multiple of a step. A step of 0.1 is taken for a tenth, not for the float next to it, so that
    /// what is written into a file is 1.3 and not 1.3000001.</summary>
    private static double Stepped(double value, float step)
    {
        const int decimals = 6;
        if (!(step > 0)) return value;
        var exact = Math.Round((double)step, decimals);
        if ((float)exact != step) exact = step;
        return Math.Round(value / exact, MidpointRounding.AwayFromZero) * exact;
    }

    /// <summary>Decimals that tell one pixel of a drag from the next, or one step.</summary>
    private int DecimalsFor(Exact3 at, float step)
    {
        const int most = 4;
        var units = step > 0 ? step : _view.UnitsAt(at);
        for (var decimals = 0; decimals < most; decimals++)
        {
            var scaled = units * Math.Pow(10, decimals);
            if (step > 0 ? Math.Abs(scaled - Math.Round(scaled)) < 1e-3 : scaled >= 0.5) return decimals;
        }
        return most;
    }
}
