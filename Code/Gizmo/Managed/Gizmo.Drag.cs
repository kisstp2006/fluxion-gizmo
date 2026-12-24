// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Gizmos;

public sealed partial class Gizmo
{
    /// <summary>A ring's plane that faces the camera less than this is turned by dragging along the ring on the
    /// screen.</summary>
    private const double EdgeOn = 0.2;

    private enum Way { None, Line, Plane, Ring, Edge }

    /// <summary>What is known of a drag from the frame after the press on: where it began, and nothing of the frames
    /// between but how many whole turns were made.</summary>
    private sealed class Drag
    {
        public GizmoHandle Handle;
        public bool Fresh = true;
        public Way Way;
        /// <summary>The line it follows, the normal of the plane, or what it turns about.</summary>
        public Exact3 Origin, Axis;
        /// <summary>Where the press met them.</summary>
        public double Along;
        public Exact3 Met;
        /// <summary>From the middle of a ring to the press.</summary>
        public Exact3 First;
        public Vector2 Tangent;
        /// <summary>The last that was worked out: kept for a frame in which the pointer meets nothing.</summary>
        public double Travel, Turn;
        public Exact3 Slide;

        public GizmoPlace[] Places = [], Before = [];
        public Rig Rig;
        public GizmoBox Box, BoxNow;
        public GizmoPlace Frame;
        public Exact3 Value;
        public double Number, Second;
        public Exact3 Side;
        /// <summary>Of the compass: how far the camera has been told of, and whether it is more than a click.</summary>
        public Vector2 Last;
        public bool Wandered;
    }

    private Drag? DragOf(long id, GizmoPart first, GizmoPart last)
    {
        if (!_open || _drag is not { } drag || drag.Handle.Id != id || drag.Handle.Part < first || drag.Handle.Part > last) return null;
        _dragSeen = true;
        return drag;
    }

    /// <summary>For a press that met nothing it could follow, and a drag whose things are gone.</summary>
    private void Abandon()
    {
        // A fresh one has told nobody anything yet.
        WasDropped |= _drag is { Fresh: false };
        _drag = null;
    }

    private GizmoPhase PhaseOf(Drag drag)
    {
        var phase = _pointer.Cancel ? GizmoPhase.Cancelled : !_pointer.Down ? GizmoPhase.Finished : drag.Fresh ? GizmoPhase.Started : GizmoPhase.Dragging;
        drag.Fresh = false;
        return phase;
    }

    private bool GrabLine(Drag drag, Exact3 origin, Exact3 direction)
    {
        if (_pressView.AlongLine(origin, direction, _press) is not { } along) return false;
        (drag.Way, drag.Origin, drag.Axis, drag.Along) = (Way.Line, origin, direction, along);
        return true;
    }

    /// <summary>How far along its line the pointer has gone since the press.</summary>
    private double Travelled(Drag drag) =>
        drag.Travel = _view.AlongLine(drag.Origin, drag.Axis, _pointer.At) is { } along ? along - drag.Along : drag.Travel;

    private bool GrabPlane(Drag drag, Exact3 origin, Exact3 normal)
    {
        if (_pressView.OnPlane(origin, normal, _press) is not { } met) return false;
        (drag.Way, drag.Origin, drag.Axis, drag.Met) = (Way.Plane, origin, normal, met);
        return true;
    }

    /// <summary>How far across its plane the pointer has gone since the press.</summary>
    private Exact3 Slid(Drag drag) => drag.Slide = _view.OnPlane(drag.Origin, drag.Axis, _pointer.At) is { } met ? met - drag.Met : drag.Slide;

    private bool GrabRing(Drag drag, Exact3 middle, Exact3 axis, double radius)
    {
        (drag.Way, drag.Origin, drag.Axis) = (Way.Ring, middle, axis);
        var toward = _pressView.Toward(middle);
        if (Math.Abs(Exact3.Dot(axis, toward)) > EdgeOn)
        {
            if (_pressView.OnPlane(middle, axis, _press) is not { } met || (met - middle).Direction is not { } first) return false;
            drag.First = first;
            return true;
        }
        var ring = Ring.Facing(middle, axis, radius, toward);
        if (NearestToPress(ring) is not { } near || Exact3.Cross(axis, near - middle).Direction is not { } onward) return false;
        if (!_pressView.Segment(near, near + onward * (radius * 0.1), out var from, out var to) || from == to) return false;
        (drag.Way, drag.Tangent) = (Way.Edge, Vector2.Normalize(to - from));
        drag.First = (near - middle).Direction ?? ring.Across;
        return true;
    }

    /// <summary>Radians since the press. The whole turns are counted, the rest is measured from the press each
    /// time.</summary>
    private double Turned(Drag drag)
    {
        if (drag.Way == Way.Edge) return drag.Turn = Vector2.Dot(_pointer.At - _press, drag.Tangent) / Size;
        if (_view.OnPlane(drag.Origin, drag.Axis, _pointer.At) is not { } met || (met - drag.Origin).Direction is not { } now) return drag.Turn;
        var angle = Exact3.AngleBetween(drag.First, now, drag.Axis);
        return drag.Turn = angle + Math.Round((drag.Turn - angle) / Math.Tau) * Math.Tau;
    }
}
