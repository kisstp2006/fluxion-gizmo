// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Binary;
using System.IO.Compression;

namespace Fluxion.Gizmos.Tests;

/// <summary>Draws the marks into a picture, for a person to look at.</summary>
internal static class Pictures
{
    private const int Cell = 320, Across = 4, Fine = 3;
    private const string Name = "handles.png";

    public static void Draw(string folder)
    {
        var space = GizmoView.Space(new(4.2f, 3.2f, 7), Quaternion.CreateFromYawPitchRoll(0.54f, -0.37f, 0), 0.75f, Cell, Cell);
        var flat = GizmoView.Flat(0, 0, 1, 1, 0, Cell, Cell);
        var thing = GizmoPlace.At(default);
        var card = GizmoPlace.Flat(default, 0.3f, Vector2.One);
        var cream = new GizmoField("Reach", " m") { Color = GizmoColor.Hex(0xFFDDA6) };
        var box = GizmoBox.Around(default, Vector3.One);
        var sheet = GizmoBox.Flat(new(-80, -50), new(80, 50));
        Vector2 none = new(-100), middle = new(Cell / 2);
        Action<Gizmo> Tool(GizmoPlace place, GizmoTool tool, GizmoBox? round = null) => gizmo => gizmo.Transform([new(place)], new() { Tool = tool, Box = round });
        (GizmoView View, Vector2 From, Vector2 To, Action<Gizmo> Say)[] cells =
        [
            (space, none, none, gizmo =>
            {
                gizmo.Transform([new(thing)], new());
                gizmo.Compass(9, new(270, 50));
            }),
            (space, space.PixelOf(new(0, 1, 0))!.Value, none, Tool(thing, GizmoTool.Move)),
            (space, space.PixelOf(new(1, 0, 0))!.Value, space.PixelOf(new(1.8f, 0, 0))!.Value, Tool(thing, GizmoTool.Move)),
            (space, none, none, Tool(thing, GizmoTool.All)),
            (space, none, none, Tool(thing, GizmoTool.Turn)),
            (flat, middle + new Vector2(93, 0), middle + new Vector2(20, 90), Tool(card, GizmoTool.Turn)),
            (space, none, none, Tool(thing, GizmoTool.Scale)),
            (space, none, none, Tool(thing, GizmoTool.Box, box)),
            (flat, none, none, Tool(card, GizmoTool.Move)),
            (flat, none, none, Tool(card, GizmoTool.Box, sheet)),
            (space, none, none, gizmo => gizmo.Cone(1, new(0, 1.8f, 0), -Vector3.UnitY, new(3.4f, 0.375f), cream, cream)),
            (space, none, none, gizmo =>
            {
                gizmo.Radius(1, default, 1.6f, cream);
                gizmo.Range(2, default, new(1, -1, 1), 1.5f, cream);
                gizmo.Angle(3, default, Vector3.UnitY, Vector3.UnitX, 1.1f, cream);
            }),
        ];

        var (width, height) = (Cell * Across, Cell * ((cells.Length + Across - 1) / Across));
        var pixels = new byte[width * height * 3];
        for (var at = 0; at < cells.Length; at++)
        {
            var (view, from, to, say) = cells[at];
            var gizmo = new Gizmo();
            void Frame(Vector2 pointer, bool down)
            {
                gizmo.Begin(view, new(pointer, down));
                say(gizmo);
                gizmo.End();
            }
            Frame(from, false);
            if (to != none)
            {
                Frame(from, true);
                Frame(to, true);
                Frame(to, true);
            }
            Console.WriteLine($"{at}: {gizmo.Marks.Length} marks, {gizmo.Active?.Part.ToString() ?? "nothing"}, \"{gizmo.Text}\"");
            Paint(gizmo.Marks, pixels, width, at % Across * Cell, at / Across * Cell);
        }
        Directory.CreateDirectory(folder);
        Save(Path.Combine(folder, Name), pixels, width, height);
    }

    private static void Paint(ReadOnlySpan<GizmoMark> marks, byte[] pixels, int width, int left, int top)
    {
        const int size = Cell * Fine;
        var fine = new Vector3[size * size];
        for (var at = 0; at < fine.Length; at++) fine[at] = Vector3.Lerp(new(120, 135, 155), new(60, 66, 70), (float)(at / size) / size);
        foreach (var mark in marks)
        {
            var (a, b, c) = (mark.A * Fine, mark.B * Fine, (mark.IsLine ? mark.B : mark.C) * Fine);
            var reach = mark.Width * Fine / 2;
            var low = Vector2.Clamp(Vector2.Min(a, Vector2.Min(b, c)) - new Vector2(reach), Vector2.Zero, new(size));
            var high = Vector2.Clamp(Vector2.Max(a, Vector2.Max(b, c)) + new Vector2(reach + 1), Vector2.Zero, new(size));
            for (var y = (int)low.Y; y < (int)high.Y; y++)
            {
                for (var x = (int)low.X; x < (int)high.X; x++)
                {
                    var point = new Vector2(x + 0.5f, y + 0.5f);
                    if (!(mark.IsLine ? OnLine(point, a, b, reach) : Inside(point, a, b, c))) continue;
                    ref var under = ref fine[y * size + x];
                    under = Vector3.Lerp(under, new(mark.Color.R, mark.Color.G, mark.Color.B), mark.Color.A / 255f);
                }
            }
        }
        for (var y = 0; y < Cell; y++)
        {
            for (var x = 0; x < Cell; x++)
            {
                var sum = Vector3.Zero;
                for (var part = 0; part < Fine * Fine; part++) sum += fine[(y * Fine + part / Fine) * size + x * Fine + part % Fine];
                sum /= Fine * Fine;
                var at = ((top + y) * width + left + x) * 3;
                (pixels[at], pixels[at + 1], pixels[at + 2]) = ((byte)sum.X, (byte)sum.Y, (byte)sum.Z);
            }
        }
    }

    private static bool OnLine(Vector2 point, Vector2 from, Vector2 to, float reach)
    {
        var along = to - from;
        var share = Vector2.Dot(point - from, along) / Math.Max(along.LengthSquared(), 1e-6f);
        return share is >= 0 and <= 1 && Vector2.Distance(point, from + along * share) <= reach;
    }

    private static bool Inside(Vector2 point, Vector2 a, Vector2 b, Vector2 c)
    {
        static float Side(Vector2 point, Vector2 from, Vector2 to) => (to.X - from.X) * (point.Y - from.Y) - (to.Y - from.Y) * (point.X - from.X);
        var (first, second, third) = (Side(point, a, b), Side(point, b, c), Side(point, c, a));
        return (first >= 0 && second >= 0 && third >= 0) || (first <= 0 && second <= 0 && third <= 0);
    }

    private static void Save(string path, byte[] pixels, int width, int height)
    {
        using var file = File.Create(path);
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        var head = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, width);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), height);
        (head[8], head[9]) = (8, 2);
        Chunk(file, "IHDR", head);
        using var packed = new MemoryStream();
        using (var zip = new ZLibStream(packed, CompressionLevel.Fastest, true))
        {
            for (var row = 0; row < height; row++)
            {
                zip.WriteByte(0);
                zip.Write(pixels, row * width * 3, width * 3);
            }
        }
        Chunk(file, "IDAT", packed.ToArray());
        Chunk(file, "IEND", []);
    }

    private static void Chunk(Stream file, string kind, byte[] data)
    {
        byte[] body = [.. System.Text.Encoding.ASCII.GetBytes(kind), .. data];
        var check = uint.MaxValue;
        foreach (var value in body)
        {
            check ^= value;
            for (var bit = 0; bit < 8; bit++) check = (check >> 1) ^ ((check & 1) != 0 ? 0xEDB88320 : 0);
        }
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        file.Write(body);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~check);
        file.Write(number);
    }
}
