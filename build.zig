// SPDX-License-Identifier: MIT OR Apache-2.0

const std = @import("std");

pub fn build(b: *std.Build) void {
    const target = b.standardTargetOptions(.{});
    const optimize = b.standardOptimizeOption(.{});

    const math = b.dependency("fluxion_math", .{ .target = target, .optimize = optimize });
    const debugdraw = b.dependency("fluxion_debugdraw", .{ .target = target, .optimize = optimize });

    const mod = b.addModule("fluxion_gizmo", .{
        .root_source_file = b.path("src/root.zig"),
        .target = target,
        .optimize = optimize,
        .imports = &.{
            .{ .name = "fluxion_math", .module = math.module("fluxion_math") },
            .{ .name = "fluxion_debugdraw", .module = debugdraw.module("fluxion_debugdraw") },
        },
    });

    const test_step = b.step("test", "Run the test suite");
    test_step.dependOn(&b.addRunArtifact(b.addTest(.{
        .name = "fluxion-gizmo-tests",
        .root_module = mod,
    })).step);
    test_step.dependOn(&wasmCheck(b).step);

    // zig build bench [-- --out gizmo.json]: a frame of gizmos - drawing,
    // hovering, dragging - timed. Always optimised, the library and what it
    // draws with too: a debug build's timings say nothing.
    const bench_optimize: std.lang.Optimize = if (optimize == .debug) .fast else optimize;
    const bench_math = b.dependency("fluxion_math", .{ .target = target, .optimize = bench_optimize }).module("fluxion_math");
    const bench_debugdraw = b.dependency("fluxion_debugdraw", .{ .target = target, .optimize = bench_optimize }).module("fluxion_debugdraw");
    const bench_lib = b.createModule(.{
        .root_source_file = b.path("src/root.zig"),
        .target = target,
        .optimize = bench_optimize,
        .imports = &.{
            .{ .name = "fluxion_math", .module = bench_math },
            .{ .name = "fluxion_debugdraw", .module = bench_debugdraw },
        },
    });
    const bench = b.addExecutable(.{
        .name = "fluxion-gizmo-bench",
        .root_module = b.createModule(.{
            .root_source_file = b.path("bench/bench.zig"),
            .target = target,
            .optimize = bench_optimize,
            .imports = &.{
                .{ .name = "fluxion_gizmo", .module = bench_lib },
                .{ .name = "fluxion_debugdraw", .module = bench_debugdraw },
                .{ .name = "fluxion_math", .module = bench_math },
            },
        }),
    });
    const run_bench = b.addRunArtifact(bench);
    run_bench.addPassthruArgs();
    b.step("bench", "Time a frame of gizmos: drawing, hovering and dragging").dependOn(&run_bench.step);

    const docs_lib = b.addLibrary(.{ .name = "fluxion-gizmo", .root_module = mod });
    const install_docs = b.addInstallDirectory(.{
        .source_dir = docs_lib.getEmittedDocs(),
        .install_dir = .prefix,
        .install_subdir = "docs",
    });
    b.step("docs", "Generate API documentation into zig-out/docs").dependOn(&install_docs.step);
}

/// The library built for a browser and never run, so a change that would
/// not compile there fails the suite.
fn wasmCheck(b: *std.Build) *std.Build.Step.Compile {
    const target = b.resolveTargetQuery(.{ .cpu_arch = .wasm32, .os_tag = .freestanding });
    const optimize: std.lang.Optimize = .small;
    const math = b.dependency("fluxion_math", .{ .target = target, .optimize = optimize }).module("fluxion_math");
    const debugdraw = b.dependency("fluxion_debugdraw", .{ .target = target, .optimize = optimize }).module("fluxion_debugdraw");

    const gizmo = b.createModule(.{
        .root_source_file = b.path("src/root.zig"),
        .target = target,
        .optimize = optimize,
        .imports = &.{
            .{ .name = "fluxion_math", .module = math },
            .{ .name = "fluxion_debugdraw", .module = debugdraw },
        },
    });
    const check = b.addExecutable(.{
        .name = "fluxion-gizmo-wasm-check",
        .root_module = b.createModule(.{
            .root_source_file = b.path("src/wasm_check.zig"),
            .target = target,
            .optimize = optimize,
            .imports = &.{
                .{ .name = "fluxion_math", .module = math },
                .{ .name = "fluxion_debugdraw", .module = debugdraw },
                .{ .name = "fluxion_gizmo", .module = gizmo },
            },
        }),
    });
    check.entry = .disabled;
    check.rdynamic = true;
    return check;
}
