// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Gizmos;

public readonly record struct GizmoColor(byte R, byte G, byte B, byte A = 255)
{
    /// <summary>0xRRGGBB.</summary>
    public static GizmoColor Hex(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    internal GizmoColor Shown(float light, float alpha) => new((byte)(R * light), (byte)(G * light), (byte)(B * light), (byte)(A * alpha));
}

/// <summary>A line <see cref="Width"/> pixels wide from <see cref="A"/> to <see cref="B"/>, or a filled triangle when
/// the width is nought. Later ones are on top.</summary>
public readonly record struct GizmoMark(Vector2 A, Vector2 B, Vector2 C, float Width, GizmoColor Color)
{
    public bool IsLine => Width > 0;
    /// <summary>It is a slice of a round area about <see cref="A"/>, so that its edge from <see cref="B"/> to <see cref="C"/> can be drawn smooth; the
    /// other two are within the area.</summary>
    public bool IsSlice { get; init; }
}

/// <summary>How the handles look. Every size is in pixels at a scale of one.</summary>
public sealed record GizmoStyle
{
    /// <summary>The interface's scale: 2 at 200 %.</summary>
    public float Scale { get; init; } = 1;
    /// <summary>From the middle to the tip of an arrow.</summary>
    public float Size { get; init; } = 93;
    public float LineWidth { get; init; } = 2.5f;
    public float DotRadius { get; init; } = 5;
    /// <summary>How far round a handle still counts as on it.</summary>
    public float Reach { get; init; } = 6;
    public GizmoColor X { get; init; } = GizmoColor.Hex(0xFF7D7D);
    public GizmoColor Y { get; init; } = GizmoColor.Hex(0xC3EA6B);
    public GizmoColor Z { get; init; } = GizmoColor.Hex(0x7FB4FF);
    public GizmoColor Handle { get; init; } = GizmoColor.Hex(0xFFFFFF);
    /// <summary>What the pointer is on.</summary>
    public GizmoColor Hot { get; init; } = GizmoColor.Hex(0xFFD84D);
    /// <summary>Round the dots, so that they show on a bright picture.</summary>
    public GizmoColor Edge { get; init; } = GizmoColor.Hex(0x101616);
    /// <summary>Under the compass.</summary>
    public GizmoColor Plate { get; init; } = GizmoColor.Hex(0x2C2F34) with { A = 215 };
    public float CompassRadius { get; init; } = 33;
    /// <summary>How much of the other handles shows while one is dragged.</summary>
    public float Others { get; init; } = 0.3f;

    internal GizmoColor Of(int axis) => axis switch { 0 => X, 1 => Y, _ => Z };
}
