// SPDX-License-Identifier: MIT OR Apache-2.0

//! What a gizmo costs a frame, timed: drawing its handles, finding what the
//! pointer is over, and following a drag.
//!
//!   zig build bench                          timings, printed
//!   zig build bench -- --out gizmo.json      and written as fluxion-bench-v1
//!   zig build bench -- --only drag --quick   some of them, five rounds
//!
//! One operation is one frame: the canvas emptied (keeping its memory),
//! `begin`, the gizmos, `end`. The camera, the things and the pointer are the
//! same every run.

const std = @import("std");
const builtin = @import("builtin");
const gizmo_lib = @import("fluxion_gizmo");
const debugdraw = @import("fluxion_debugdraw");
const math = @import("fluxion_math");

const Allocator = std.mem.Allocator;
const Io = std.Io;
const Gizmo = gizmo_lib.Gizmo;
const Camera = gizmo_lib.Camera;
const Pose2D = gizmo_lib.Pose2D;
const Vec2 = math.Vec2;
const Vec3 = math.Vec3;
const Transform = math.Transform;

const lib_name = "gizmo";

const width = 1920;
const height = 1080;

pub fn main(init: std.process.Init) !void {
    const gpa = init.gpa;
    const io = init.io;
    const arena = init.arena.allocator();
    const args = try init.minimal.args.toSlice(arena);

    var options: Options = .{};
    var i: usize = 1;
    while (i < args.len) : (i += 1) {
        const a = args[i];
        const value = if (i + 1 < args.len) args[i + 1] else "";
        if (std.mem.eql(u8, a, "--out")) {
            options.out_path = value;
            i += 1;
        } else if (std.mem.eql(u8, a, "--only")) {
            options.only = value;
            i += 1;
        } else if (std.mem.eql(u8, a, "--rounds")) {
            options.rounds = std.math.clamp(try std.fmt.parseInt(usize, value, 10), 1, max_rounds);
            i += 1;
        } else if (std.mem.eql(u8, a, "--quick")) {
            options.rounds = 5;
        } else {
            std.debug.print("unknown argument: {s}\n", .{a});
            return error.BadArgument;
        }
    }

    var stdout_buffer: [4096]u8 = undefined;
    var stdout: Io.File.Writer = .init(.stdout(), io, &stdout_buffer);
    const out = &stdout.interface;
    defer out.flush() catch {};

    var bench: Bench = .{ .io = io, .arena = arena, .out = out, .options = options };
    try bench.header();

    var scene: Scene = .{ .canvas = .init(gpa), .view_projection = cameraMatrix() };
    defer scene.canvas.deinit();
    const camera = Camera.init(scene.view_projection, .gl, width, height).?;
    const arrow_x = camera.pixelOf(.init(camera.unitsPerPixel(.zero).? * scene.gizmo.style.size * 0.6, 0, 0)).?;

    // Things scattered in front of the camera, for the many-gizmo cases.
    var prng = std.Random.DefaultPrng.init(0x6122_0b0e);
    const things = try arena.alloc(Transform, 100);
    for (things) |*t| t.* = .{
        .translation = .init((prng.random().float(f32) - 0.5) * 20, (prng.random().float(f32) - 0.5) * 10, (prng.random().float(f32) - 0.5) * 20),
        .rotation = .fromAxisAngle(.unit_y, prng.random().float(f32) * std.math.tau),
        .scale = .one,
    };
    const poses = try arena.alloc(Pose2D, 50);
    for (poses, 0..) |*p, k| p.* = .init(.init(@floatFromInt(k % 10), @floatFromInt(k / 10)), 0.1 * @as(f32, @floatFromInt(k)), .one);
    const points = try arena.alloc(Vec2, 200);
    for (points) |*p| p.* = .init((prng.random().float(f32) - 0.5) * 16, (prng.random().float(f32) - 0.5) * 9);

    const away: Vec2 = .init(5, 5);

    // One gizmo, the pointer elsewhere: what a selected thing costs a frame.
    inline for (.{ .{ "transform-move-idle", Gizmo.Tool.move, Gizmo.Space.world }, .{ "transform-rotate-local-idle", Gizmo.Tool.rotate, Gizmo.Space.local }, .{ "transform-all-idle", Gizmo.Tool.all, Gizmo.Space.world } }) |c| {
        var value: Transform = .identity;
        var case: Frames(OneTransform) = .{ .scene = &scene, .call = .{ .value = &value, .options = .{ .tool = c[1], .space = c[2] } }, .pointer = .{ away, away } };
        try bench.run(c[0], &case, .{ .units = 1, .unit_name = "gizmos_s" });
    }
    {
        var value: Transform = .identity;
        var case: Frames(OneTransform) = .{ .scene = &scene, .call = .{ .value = &value, .options = .{ .tool = .all } }, .pointer = .{ arrow_x, arrow_x } };
        try bench.run("transform-all-hover-x", &case, .{ .units = 1, .unit_name = "gizmos_s" });
    }
    {
        // Pressed on the x arrow, then moved back and forth with the button
        // held: the value follows and goes back, so every frame is the same.
        var value: Transform = .identity;
        var case: Frames(OneTransform) = .{ .scene = &scene, .call = .{ .value = &value }, .pointer = .{ arrow_x.add(.init(40, 0)), arrow_x.add(.init(-40, 0)) }, .down = true };
        scene.pointer = arrow_x;
        scene.down = false;
        _ = scene.frame(case.call);
        scene.down = true;
        _ = scene.frame(case.call);
        if (!scene.gizmo.isDragging()) return error.DragDidNotStart;
        try bench.run("transform-move-drag-x", &case, .{ .units = 1, .unit_name = "gizmos_s" });
        if (!scene.gizmo.isDragging()) return error.DragDidNotLast;
        scene.down = false;
        _ = scene.frame(case.call);
    }
    {
        var case: Frames(ManyTransforms) = .{ .scene = &scene, .call = .{ .values = things, .options = .{ .tool = .all } }, .pointer = .{ away, away } };
        try bench.run("transform-all-100-selected-idle", &case, .{ .units = 100, .unit_name = "gizmos_s" });
    }
    {
        var case: Frames(ManyBounds) = .{ .scene = &scene, .call = .{ .poses = poses }, .pointer = .{ away, away } };
        try bench.run("bounds2d-50-idle", &case, .{ .units = 50, .unit_name = "gizmos_s" });
    }
    {
        var case: Frames(ManyPoints) = .{ .scene = &scene, .call = .{ .points = points }, .pointer = .{ away, away } };
        try bench.run("point2d-200-idle", &case, .{ .units = 200, .unit_name = "handles_s" });
    }

    try bench.finish(gpa);
}

// -------------------------------------------------------------------------
// What is timed
// -------------------------------------------------------------------------

fn cameraMatrix() math.Mat4 {
    const projection = math.perspective(.{ .fov_y = math.radians(60), .aspect = @as(f32, width) / height, .near = 0.1, .far = 100, .clip = .gl });
    return projection.mul(math.lookAt(.init(4, 3, 8), .zero, .unit_y, .right));
}

const Scene = struct {
    canvas: debugdraw.Canvas,
    gizmo: Gizmo = .{},
    view_projection: math.Mat4,
    pointer: Vec2 = .zero,
    down: bool = false,
    /// Shapes left on the canvas by the last frame, folded in so they are kept.
    sink: u64 = 0,

    fn frame(self: *Scene, call: anytype) Gizmo.Response {
        self.canvas.clear();
        self.gizmo.begin(.{
            .pen = self.canvas.pen(),
            .view_projection = self.view_projection,
            .clip = .gl,
            .width = width,
            .height = height,
            .pointer = self.pointer,
            .down = self.down,
        });
        const response = call.run(&self.gizmo);
        self.gizmo.end();
        self.sink +%= self.canvas.lines.items.len +% self.canvas.vertices.items.len;
        std.mem.doNotOptimizeAway(self.canvas.lines.items.ptr);
        std.mem.doNotOptimizeAway(self.canvas.vertices.items.ptr);
        return response;
    }
};

/// One frame an operation, the pointer at one of two places in turn.
fn Frames(comptime Call: type) type {
    return struct {
        scene: *Scene,
        call: Call,
        pointer: [2]Vec2,
        down: bool = false,
        turn: u1 = 0,
        bytes: u64 = 0,

        pub fn run(self: *@This()) !void {
            self.scene.pointer = self.pointer[self.turn];
            self.scene.down = self.down;
            self.turn +%= 1;
            const response = self.scene.frame(self.call);
            std.mem.doNotOptimizeAway(response);
            // What the frame drew, for the renderer to take.
            self.bytes = self.scene.canvas.lines.items.len * @sizeOf(debugdraw.Line) +
                self.scene.canvas.vertices.items.len * @sizeOf(debugdraw.Vertex);
            if (self.scene.canvas.dropped != 0) return error.OutOfMemory;
        }
    };
}

const one_thing: Gizmo.Id = .of("thing");

const OneTransform = struct {
    value: *Transform,
    options: Gizmo.Options = .{},

    fn run(self: OneTransform, gizmo: *Gizmo) Gizmo.Response {
        return gizmo.transform(one_thing, self.value, self.options);
    }
};

const ManyTransforms = struct {
    values: []Transform,
    options: Gizmo.Options = .{},

    fn run(self: ManyTransforms, gizmo: *Gizmo) Gizmo.Response {
        var last: Gizmo.Response = .{};
        for (self.values, 0..) |*value, k| last = gizmo.transform(.of(.{ "thing", k }), value, self.options);
        return last;
    }
};

const ManyBounds = struct {
    poses: []Pose2D,

    fn run(self: ManyBounds, gizmo: *Gizmo) Gizmo.Response {
        var last: Gizmo.Response = .{};
        for (self.poses, 0..) |*pose, k| last = gizmo.bounds2d(.of(.{ "sprite", k }), pose, .sized(.init(0.8, 0.6), .init(0.5, 0.5)), .{});
        return last;
    }
};

const ManyPoints = struct {
    points: []Vec2,

    fn run(self: ManyPoints, gizmo: *Gizmo) Gizmo.Response {
        var last: Gizmo.Response = .{};
        for (self.points, 0..) |*at, k| last = gizmo.point2d(.of(.{ "point", k }), at, .{});
        return last;
    }
};

// -------------------------------------------------------------------------
// Timing and the fluxion-bench-v1 file
// -------------------------------------------------------------------------

const max_rounds = 64;
const min_round_ns = 30 * std.time.ns_per_ms;

const Options = struct {
    out_path: ?[]const u8 = null,
    only: ?[]const u8 = null,
    rounds: usize = 9,
};

/// How a case's figures are worked out from its per-operation time.
const Per = struct {
    /// Things done per operation, for `<unit_name>` a second. Zero: none.
    units: u64 = 0,
    unit_name: []const u8 = "",
};

const Result = struct {
    name: []const u8,
    ns_median: u64,
    ns_p95: u64,
    iters: u64,
    bytes: u64,
    per: Per,
};

const Bench = struct {
    io: Io,
    arena: Allocator,
    out: *Io.Writer,
    options: Options,
    results: std.ArrayList(Result) = .empty,

    fn header(self: *Bench) !void {
        try self.out.print("{s:<34}{s:>12}{s:>12}{s:>8}{s:>16}\n", .{ "case", "median", "p95", "spread", "rate" });
    }

    /// Times `case.run()`: once to warm up and size a round, then `rounds`
    /// rounds of at least 30 ms each. The result is per operation.
    fn run(self: *Bench, name: []const u8, case: anytype, per: Per) !void {
        if (self.options.only) |o| if (std.mem.indexOf(u8, name, o) == null) return;
        const start = Io.Timestamp.now(self.io, .awake);
        try case.run();
        const once = @max(nanosSince(self.io, start), 1);
        const reps: u64 = @max(1, min_round_ns / once);

        var samples: [max_rounds]u64 = undefined;
        const rounds = self.options.rounds;
        for (samples[0..rounds]) |*sample| {
            const t = Io.Timestamp.now(self.io, .awake);
            for (0..reps) |_| try case.run();
            sample.* = nanosSince(self.io, t) / reps;
        }
        std.mem.sort(u64, samples[0..rounds], {}, std.sort.asc(u64));
        const p95_index = @min(rounds - 1, (rounds * 95 + 99) / 100 - 1);
        const r: Result = .{
            .name = name,
            .ns_median = @max(samples[rounds / 2], 1),
            .ns_p95 = samples[p95_index],
            .iters = reps * rounds,
            .bytes = case.bytes,
            .per = per,
        };
        try self.results.append(self.arena, r);
        try self.print(r);
    }

    fn print(self: *Bench, r: Result) !void {
        try self.out.print("{s:<34}{d:>9.3} ms{d:>9.3} ms{d:>7.1}%", .{
            r.name, ms(r.ns_median), ms(r.ns_p95), spreadPct(r),
        });
        if (r.per.units != 0) try self.out.print("{d:>14.0} {s}", .{ rate(r), r.per.unit_name });
        try self.out.writeAll("\n");
        try self.out.flush();
    }

    fn finish(self: *Bench, gpa: Allocator) !void {
        const path = self.options.out_path orelse return;
        var j: Io.Writer.Allocating = .init(gpa);
        defer j.deinit();
        const w = &j.writer;
        try w.print("{{\"schema\": \"fluxion-bench-v1\", \"lib\": \"{s}\", \"machine\": {{\"cpu\": \"{s}\", \"arch\": \"{s}\", \"os\": \"{s}\"}}, \"optimize\": \"{s}\", \"rounds\": {d},\n \"results\": [\n", .{
            lib_name, builtin.cpu.model.name, @tagName(builtin.cpu.arch), @tagName(builtin.os.tag), @tagName(builtin.mode), self.options.rounds,
        });
        for (self.results.items, 0..) |r, k| {
            try w.print("  {{\"lib\": \"{s}\", \"case\": \"{s}\", \"better\": \"lower\", \"ns_median\": {d}, \"ns_p95\": {d}, \"bytes\": {d}, \"iters\": {d}, \"extra\": {{\"spread_pct\": {d:.2}", .{
                lib_name, r.name, r.ns_median, r.ns_p95, r.bytes, r.iters, spreadPct(r),
            });
            if (r.per.units != 0) try w.print(", \"{s}\": {d:.0}", .{ r.per.unit_name, rate(r) });
            if (r.bytes != 0) try w.print(", \"gb_s\": {d:.3}", .{@as(f64, @floatFromInt(r.bytes)) / @as(f64, @floatFromInt(r.ns_median))});
            try w.print("}}}}{s}\n", .{if (k + 1 < self.results.items.len) "," else ""});
        }
        try w.writeAll(" ]}\n");
        try Io.Dir.cwd().writeFile(self.io, .{ .sub_path = path, .data = j.written() });
        try self.out.print("wrote {s}\n", .{path});
    }
};

fn nanosSince(io: Io, start: Io.Timestamp) u64 {
    const elapsed = start.durationTo(Io.Timestamp.now(io, .awake));
    return @intCast(elapsed.nanoseconds);
}

fn ms(ns: u64) f64 {
    return @as(f64, @floatFromInt(ns)) / 1e6;
}

fn spreadPct(r: Result) f64 {
    const median: f64 = @floatFromInt(r.ns_median);
    return 100 * (@as(f64, @floatFromInt(r.ns_p95)) - median) / median;
}

fn rate(r: Result) f64 {
    return @as(f64, @floatFromInt(r.per.units)) / (@as(f64, @floatFromInt(r.ns_median)) / 1e9);
}
