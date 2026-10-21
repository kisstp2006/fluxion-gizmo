// SPDX-License-Identifier: BSD-2-Clause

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
    const optimize: std.builtin.OptimizeMode = .ReleaseSmall;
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
