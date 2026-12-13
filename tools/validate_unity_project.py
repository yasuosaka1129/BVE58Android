#!/usr/bin/env python3
"""Static integrity checks for the Unity project (does not replace a Unity build)."""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT / "UnityProject"
errors: list[str] = []


def require_file(relative: str) -> Path | None:
    path = PROJECT / relative
    if not path.is_file():
        errors.append(f"Missing required file: UnityProject/{relative}")
        return None
    return path


def validate_csharp_delimiters(path: Path) -> list[str]:
    """Catch unbalanced C# blocks while ignoring comments and string/char literals."""
    source = path.read_text(encoding="utf-8")
    pairs = {")": "(", "]": "[", "}": "{"}
    stack: list[tuple[str, int]] = []
    issues: list[str] = []
    state = "code"
    line = 1
    index = 0

    while index < len(source):
        char = source[index]
        following = source[index + 1] if index + 1 < len(source) else ""
        if char == "\n":
            line += 1

        if state == "line_comment":
            if char == "\n":
                state = "code"
            index += 1
            continue
        if state == "block_comment":
            if char == "*" and following == "/":
                state = "code"
                index += 2
            else:
                index += 1
            continue
        if state == "string":
            if char == "\\":
                index += 2
            elif char == '"':
                state = "code"
                index += 1
            else:
                index += 1
            continue
        if state == "verbatim_string":
            if char == '"' and following == '"':
                index += 2
            elif char == '"':
                state = "code"
                index += 1
            else:
                index += 1
            continue
        if state == "char":
            if char == "\\":
                index += 2
            elif char == "'":
                state = "code"
                index += 1
            else:
                index += 1
            continue

        if char == "/" and following == "/":
            state = "line_comment"
            index += 2
        elif char == "/" and following == "*":
            state = "block_comment"
            index += 2
        elif source.startswith('$@"', index) or source.startswith('@$"', index):
            state = "verbatim_string"
            index += 3
        elif source.startswith('@"', index):
            state = "verbatim_string"
            index += 2
        elif source.startswith('$"', index):
            state = "string"
            index += 2
        elif char == '"':
            state = "string"
            index += 1
        elif char == "'":
            state = "char"
            index += 1
        elif char in "([{":
            stack.append((char, line))
            index += 1
        elif char in ")]}":
            if not stack or stack[-1][0] != pairs[char]:
                issues.append(f"unmatched {char} at line {line}")
            else:
                stack.pop()
            index += 1
        else:
            index += 1

    if state in ("block_comment", "string", "verbatim_string", "char"):
        issues.append(f"unterminated {state.replace('_', ' ')}")
    for opening, opening_line in stack[-5:]:
        issues.append(f"unclosed {opening} from line {opening_line}")
    return issues


version_file = require_file("ProjectSettings/ProjectVersion.txt")
manifest_file = require_file("Packages/manifest.json")
build_settings_file = require_file("ProjectSettings/EditorBuildSettings.asset")
if version_file:
    version_text = version_file.read_text(encoding="utf-8")
    if not re.search(r"^m_EditorVersion:\s*6000\.0\.32f1\s*$", version_text, re.M):
        errors.append("Unity editor baseline must be 6000.0.32f1.")
if manifest_file:
    try:
        manifest = json.loads(manifest_file.read_text(encoding="utf-8"))
        dependencies = manifest.get("dependencies", {})
        for package, expected in (
            ("com.unity.inputsystem", "1.11.2"),
            ("com.unity.render-pipelines.universal", "17.0.3"),
        ):
            if dependencies.get(package) != expected:
                errors.append(f"Package {package} must be pinned to {expected}.")
    except (json.JSONDecodeError, AttributeError) as exc:
        errors.append(f"Invalid Unity package manifest: {exc}")

map_bootstrap = PROJECT / "Assets/BVE/Scripts/BveMapPreviewBootstrap.cs"
# Track preview meshes must be restricted to the configured visible chainage window.
track_renderer = PROJECT / "Assets/BVE/Scripts/Rendering/BveTrackMeshRenderer.cs"
if not track_renderer.is_file():
    errors.append("Procedural track mesh renderer is missing.")
else:
    renderer_text = track_renderer.read_text(encoding="utf-8")
    if "public float chainageStartMeters" not in renderer_text:
        errors.append("Track mesh renderer has no visible-window chainage origin.")
    if "geometry.SampleAt(chainageStartMeters +" not in renderer_text:
        errors.append("Track mesh samples do not preserve absolute route chainage.")
    if "chainageStartMeters +" not in renderer_text:
        errors.append("Sleeper mesh does not use the visible-window chainage origin.")
    if "runtimeTrackMesh.Clear();" not in renderer_text or "runtimeSleeperMesh.Clear();" not in renderer_text:
        errors.append("Track and sleeper meshes are not reused between visible-window rebuilds.")
    if "trackRenderer.shadowCastingMode = ShadowCastingMode.On;" not in renderer_text:
        errors.append("Procedural track does not explicitly cast realtime shadows.")
    if "trackRenderer.receiveShadows = true;" not in renderer_text:
        errors.append("Procedural track does not explicitly receive realtime shadows.")
    for required in (
        "float footHalfWidth",
        "float webHalfWidth",
        "float headHalfWidth",
        "new Vector2(-footHalfWidth, 0f)",
        "new Vector2(-headHalfWidth, totalHeight)",
        "int sectionCount = profile.Length",
        "triangles.Add(a); triangles.Add(b); triangles.Add(c);",
        "triangles.Add(b); triangles.Add(d); triangles.Add(c);",
        "triangles.Add(firstCenter); triangles.Add(start + next); triangles.Add(start + p);",
    ):
        if required not in renderer_text:
            errors.append("Procedural rail head/web/foot cross-section is incomplete: " + required)

    if ("List<Vector3> vertices = trackVertices;" not in renderer_text or
            "List<int> triangles = trackTriangles;" not in renderer_text or
            "List<Vector2> uv = trackUv;" not in renderer_text or
            "List<Vector3> vertices = sleeperVertices;" not in renderer_text or
            "List<int> triangles = sleeperTriangles;" not in renderer_text or
            "vertices.Clear();" not in renderer_text or
            "triangles.Clear();" not in renderer_text or
            "uv.Clear();" not in renderer_text):
        errors.append("Procedural mesh rebuilds do not reuse and clear their persistent buffers.")
# Imported .x assets create MeshRenderers independently of the bootstrap's
# generated hierarchy, so each renderer must opt into shadow casting itself.
x_model_renderer = PROJECT / "Assets/BVE/Scripts/Rendering/BveXModelRenderer.cs"
if not x_model_renderer.is_file():
    errors.append("BVE .x model renderer is missing.")
else:
    x_model_text = x_model_renderer.read_text(encoding="utf-8")
    if "renderer.shadowCastingMode = ShadowCastingMode.On;" not in x_model_text:
        errors.append("Imported BVE .x models do not explicitly cast realtime shadows.")
    if "renderer.receiveShadows = true;" not in x_model_text:
        errors.append("Imported BVE .x models do not explicitly receive realtime shadows.")

if map_bootstrap.is_file():
    bootstrap_text = map_bootstrap.read_text(encoding="utf-8")
    if "track.chainageStartMeters = (float)windowStart;" not in bootstrap_text:
        errors.append("Route preview does not set the visible track window start.")
    if "track.lengthMeters = (float)Math.Max(0.1, windowEnd - windowStart);" not in bootstrap_text:
        errors.append("Route preview does not limit generated track meshes to the visible chainage window.")
    if "ConfigureTrackRenderer(mainTrack, geometry, windowStart, windowEnd)" not in bootstrap_text:
        errors.append("Route preview does not configure the main-track mesh.")
    if "ConfigureTrackRenderer(secondaryTrack, entry.Value, windowStart, windowEnd)" not in bootstrap_text:
        errors.append("Route preview does not configure secondary-track meshes.")
    if "UpdateVisibleTrackWindow();" not in bootstrap_text or "TrackWindowRebuildThresholdMeters" not in bootstrap_text:
        errors.append("Visible track mesh does not advance with the simulated train.")
    for required_shadow_setting in (
        "using UnityEngine.Rendering.Universal;",
        "public bool enableRealtimeShadows = true;",
        "public LightShadows realtimeShadowType = LightShadows.Soft;",
        "pipeline.shadowDistance = Mathf.Clamp(realtimeShadowDistanceMeters, 25f, 500f);",
        "pipeline.shadowCascadeCount = Mathf.Clamp(realtimeShadowCascadeCount, 1, 4);",
        "directional.shadows = enableRealtimeShadows ? realtimeShadowType : LightShadows.None;",
        "renderer.shadowCastingMode = enableRealtimeShadows",
        "renderer.receiveShadows = enableRealtimeShadows;",
        "ApplyShadowCastingToGeneratedRenderers();",
    ):
        if required_shadow_setting not in bootstrap_text:
            errors.append("Realtime shadow setup is incomplete: " + required_shadow_setting)

    if "track.Rebuild();" not in bootstrap_text or "trainDynamics.DistanceMeters" not in bootstrap_text:
        errors.append("Moving visible track window is not rebuilt from train chainage.")

# Geometry integration must use all four RK stages for heading, position and grade.
geometry_file = PROJECT / "Assets/BVE/Scripts/Geometry/BveTrackGeometry.cs"
if not geometry_file.is_file():
    errors.append("Track geometry implementation is missing.")
else:
    geometry_text = geometry_file.read_text(encoding="utf-8")
    for required in (
        "double k1 = CurvatureAt(cursor);",
        "double k2 = CurvatureAt(cursor + h * 0.5);",
        "double k4 = CurvatureAt(cursor + h);",
        "(k1 + 2.0 * k2 + 2.0 * k3 + k4) / 6.0",
        "(grade1 + 2.0 * grade2 + 2.0 * grade3 + grade4) / 1000.0",
    ):
        if required not in geometry_text:
            errors.append("Track geometry RK4 integration is incomplete: " + required)

# URP assets are generated by an Editor bootstrap because the package's
# renderer data contains version-specific internal references. The setup must
# enable main-light shadows and assign the pipeline at project and quality level.
urp_setup = PROJECT / "Assets/Editor/BveUrpShadowAssetSetup.cs"
if not urp_setup.is_file():
    errors.append("URP shadow asset setup editor script is missing.")
else:
    urp_setup_text = urp_setup.read_text(encoding="utf-8")
    for required in (
        "[InitializeOnLoad]",
        'MenuItem("BVE/Rendering/Create or Repair URP Shadow Assets")',
        "CreateRendererAsset()",
        "CreatePipelineAsset(renderer)",
        '"m_MainLightShadowsSupported", "m_SupportsMainLightShadows"',
        '"m_SoftShadowsSupported", "m_SupportsSoftShadows"',
        'RequireEnum(serialized, "PerPixel", "m_MainLightRenderingMode");',
        'RequireEnum(serialized, "_2048", "m_MainLightShadowmapResolution");',
        "pipeline.shadowDistance = 140f;",
        "pipeline.shadowCascadeCount = 2;",
        "GraphicsSettings.defaultRenderPipeline = pipeline;",
        "QualitySettings.renderPipeline = pipeline;",
        "pipeline.supportsMainLightShadows",
    ):
        if required not in urp_setup_text:
            errors.append("URP shadow asset setup is incomplete: " + required)
    if not Path(str(urp_setup) + ".meta").is_file():
        errors.append("URP shadow setup script is missing its Unity .meta file.")

if build_settings_file:
    settings = build_settings_file.read_text(encoding="utf-8")
    scene_entries = re.findall(
        r"- enabled:\s*1\s*\n\s*path:\s*(.+?)\s*\n\s*guid:\s*([0-9a-fA-F]{32})",
        settings,
    )
    if not scene_entries:
        errors.append("No enabled scenes found in EditorBuildSettings.asset.")
    for scene_path, expected_guid in scene_entries:
        scene = PROJECT / scene_path.strip()
        meta = Path(str(scene) + ".meta")
        if not scene.is_file():
            errors.append(f"Enabled scene is missing: {scene_path}")
            continue
        if not meta.is_file():
            errors.append(f"Scene .meta file is missing: {scene_path}.meta")
            continue
        match = re.search(r"^guid:\s*([0-9a-fA-F]{32})\s*$", meta.read_text(encoding="utf-8"), re.M)
        if not match or match.group(1).lower() != expected_guid.lower():
            errors.append(f"Scene GUID mismatch: {scene_path}")

for script in (PROJECT / "Assets").rglob("*.cs"):
    if not Path(str(script) + ".meta").is_file():
        errors.append(f"Unity C# script is missing its .meta file: {script.relative_to(PROJECT)}")
    for issue in validate_csharp_delimiters(script):
        errors.append(f"C# delimiter check failed in {script.relative_to(PROJECT)}: {issue}")

guid_to_path: dict[str, str] = {}
for meta in (PROJECT / "Assets").rglob("*.meta"):
    try:
        content = meta.read_text(encoding="utf-8")
    except UnicodeDecodeError:
        continue
    match = re.search(r"^guid:\s*([0-9a-fA-F]{32})\s*$", content, re.M)
    if match:
        guid = match.group(1).lower()
        if guid in guid_to_path:
            errors.append(f"Duplicate asset GUID {guid}: {guid_to_path[guid]} and {meta}")
        guid_to_path[guid] = str(meta.relative_to(PROJECT))

# Every MonoBehaviour script reference in Unity YAML scenes/prefabs must resolve
# to a tracked asset GUID, not merely to an existing script filename.
for serialized_asset in list((PROJECT / "Assets").rglob("*.unity")) + list((PROJECT / "Assets").rglob("*.prefab")):
    try:
        serialized_text = serialized_asset.read_text(encoding="utf-8")
    except UnicodeDecodeError:
        errors.append(f"Unity serialized asset is not UTF-8 text: {serialized_asset.relative_to(PROJECT)}")
        continue
    for script_guid in re.findall(
        r"m_Script:\s*\{fileID:\s*11500000,\s*guid:\s*([0-9a-fA-F]{32})",
        serialized_text,
    ):
        if script_guid.lower() not in guid_to_path:
            errors.append(
                f"Unresolved MonoBehaviour script GUID {script_guid} in "
                f"{serialized_asset.relative_to(PROJECT)}"
            )

# Android Storage Access Framework picker integration.
android_plugin = PROJECT / "Assets/Plugins/Android/BVEFilePicker.androidlib"
picker_manifest = android_plugin / "AndroidManifest.xml"
picker_bridge = android_plugin / "src/com/bve/filepicker/BveDocumentPicker.java"
picker_activity = android_plugin / "src/com/bve/filepicker/BveDocumentPickerActivity.java"
picker_controller = PROJECT / "Assets/BVE/Scripts/Import/BveAndroidRouteImportController.cs"
for required in (picker_manifest, picker_bridge, picker_activity, picker_controller):
    if not required.is_file():
        errors.append(f"Android route picker file is missing: {required.relative_to(PROJECT)}")
# Route selection must show relative paths and reflect the actual parser result.
map_bootstrap = PROJECT / "Assets/BVE/Scripts/BveMapPreviewBootstrap.cs"
if map_bootstrap.is_file() and picker_controller.is_file():
    bootstrap_text = map_bootstrap.read_text(encoding="utf-8")
    controller_text = picker_controller.read_text(encoding="utf-8")
    if "TryLoadRoutePreviewFromPath" not in bootstrap_text:
        errors.append("Route bootstrap does not expose a load-result API for the importer.")
    if "LoadScenario(resolvedMapPath, importedPackageRoot)" not in bootstrap_text or "LoadMapFile(resolvedMapPath, importedPackageRoot)" not in bootstrap_text:
        errors.append("Imported route dependencies are not constrained to the installed package root.")
    if 'new BveVehicleParser().Load(route.VehicleFilePath, importedPackageRoot)' not in bootstrap_text:
        errors.append("Imported vehicle references are not constrained to the installed package root.")
    if "string panelAssetRoot = String.IsNullOrEmpty(importedPackageRoot)" not in bootstrap_text or "panelReference.ResolvedPath, panelAssetRoot" not in bootstrap_text:
        errors.append("Imported panel assets are not resolved within the installed package root.")
    vehicle_parser = PROJECT / "Assets/BVE/Scripts/Import/BveVehicleParser.cs"
    if vehicle_parser.is_file():
        vehicle_text = vehicle_parser.read_text(encoding="utf-8")
        if "ResolveRelative(root, declared, allowedRoot)" not in vehicle_text or "ResolveRelative(Path.GetDirectoryName(performanceFile), declaredPath, allowedRoot)" not in vehicle_text:
            errors.append("Vehicle manifest or performance-table dependencies bypass the package-root guard.")
        for required_reference in (
            '"Force", "MaxForce", "Current", "MaxCurrent", "NoLoadCurrent", "Params"',
            "ReadPerformanceFileReferences(result, path, allowedRoot)",
            'Key = sections[sectionIndex] + "." + key',
        ):
            if required_reference not in vehicle_text:
                errors.append("BVE performance dependency inventory is incomplete: " + required_reference)

    # BVE content readers use one header-aware decoder, which resolves BOM/header
    # charsets and shares the CP932 provider. The bounded ZIP first-line scanner keeps
    # its streaming implementation but must still use the same CP932 helper.
    encoding_helper = PROJECT / "Assets/BVE/Scripts/Import/BveTextEncoding.cs"
    encoding_readers = (
        PROJECT / "Assets/BVE/Scripts/Import/BveMapParser.cs",
        PROJECT / "Assets/BVE/Scripts/Import/BveVehicleParser.cs",
        PROJECT / "Assets/BVE/Scripts/Import/BvePanelParser.cs",
        PROJECT / "Assets/BVE/Scripts/Import/BveStructureCommandBuilder.cs",
        PROJECT / "Assets/BVE/Scripts/Import/BveXTextModelReader.cs",
    )
    if not encoding_helper.is_file():
        errors.append("Shared BVE CP932 encoding helper is missing.")
    else:
        helper_text = encoding_helper.read_text(encoding="utf-8")
        if "System.Text.CodePagesEncodingProvider" not in helper_text or "RegisterProvider" not in helper_text:
            errors.append("CP932 helper does not attempt optional CodePages provider registration.")
        if "Encoding.GetEncoding(932)" not in helper_text:
            errors.append("CP932 helper does not request code page 932.")
    for reader_path in encoding_readers:
        if not reader_path.is_file():
            errors.append(f"BVE text reader is missing: {reader_path.relative_to(PROJECT)}")
            continue
        reader_text = reader_path.read_text(encoding="utf-8")
        if ("BveTextEncoding.ReadAllText(" not in reader_text and
                "BveTextEncoding.ReadAllLines(" not in reader_text and
                "return BveTextEncoding.ReadAllLines(" not in reader_text):
            errors.append(f"BVE text reader does not use the shared header-aware decoder: {reader_path.relative_to(PROJECT)}")
        if "Encoding.Default" in reader_text:
            errors.append(f"BVE text reader silently falls back to Encoding.Default: {reader_path.relative_to(PROJECT)}")
    installer_file = PROJECT / "Assets/BVE/Scripts/Import/BveRoutePackageInstaller.cs"
    installer_text = (installer_file.read_text(encoding="utf-8")
                      if installer_file.is_file() else "")
    if "private static string ReadFirstLine(string path)" not in installer_text:
        errors.append("ZIP route candidate detection does not use the shared BVE header reader.")
    if "new UnicodeEncoding" in installer_text:
        errors.append("ZIP candidate detection advertises UTF-16 although downstream BVE parsers do not support it consistently.")
    if "bootstrap.TryLoadRoutePreviewFromPath(path, installDirectory)" not in controller_text:
        errors.append("Android importer does not pass the package root to the route loader.")
    if "path.Substring(installDirectory.Length)" not in controller_text:
        errors.append("Android route candidates are not displayed with their relative folder paths.")
    if "route.Events.Count == 0" in bootstrap_text and "読み込めるイベントがありません" not in bootstrap_text:
        errors.append("Empty route data does not produce a clear load-failure status.")

if picker_manifest.is_file():
    manifest_text = picker_manifest.read_text(encoding="utf-8")
    if "com.bve.filepicker.BveDocumentPickerActivity" not in manifest_text:
        errors.append("Android picker activity is not registered in its library manifest.")
if picker_bridge.is_file() and picker_activity.is_file() and picker_controller.is_file():
    bridge_text = picker_bridge.read_text(encoding="utf-8")
    activity_text = picker_activity.read_text(encoding="utf-8")
    controller_text = picker_controller.read_text(encoding="utf-8")
    if "UnitySendMessage" not in activity_text:
        errors.append("Android picker activity does not return its result to Unity.")
    if "OpenZipPicker" not in bridge_text or "OnZipPicked" not in controller_text:
        errors.append("Android picker bridge/controller callback wiring is incomplete.")
    if "ACTION_OPEN_DOCUMENT" not in activity_text:
        errors.append("Android picker must use the system document picker.")

for scene in (PROJECT / "Assets").rglob("*.unity"):
    text = scene.read_text(encoding="utf-8")
    for guid in re.findall(r"m_Script:\s*\{[^}]*guid:\s*([0-9a-fA-F]{32})", text):
        if guid.lower() not in guid_to_path:
            errors.append(f"Unresolved script GUID {guid} in {scene.relative_to(PROJECT)}")

# Multi-track geometry must retain named BVE track keys and position profiles.
multi_track_builder = PROJECT / "Assets/BVE/Scripts/Geometry/BveTrackGeometryBuilder.cs"
track_geometry = PROJECT / "Assets/BVE/Scripts/Geometry/BveTrackGeometry.cs"
if not multi_track_builder.is_file() or not track_geometry.is_file():
    errors.append("Multi-track geometry builder or runtime model is missing.")
else:
    builder_text = multi_track_builder.read_text(encoding="utf-8")
    geometry_text = track_geometry.read_text(encoding="utf-8")
    for required in (
        "SortedDictionary<string, BveTrackGeometry> BuildAll(",
        "TryGetTrackKey(item.Command, out key)",
        "BuildTrackPositionEvent(",
        "SetOffsetProfileImmediately(lateral, distance, x)",
        "SetOffsetProfileImmediately(vertical, distance, y)",
        "BuildTrackCantEvent(",
        "BuildTrackGaugeProfiles(trackGaugeEvents",
        "if (explicitTrack && !String.Equals(eventKey, key",
        "name == \"x.interpolate\"",
        "x = args.Count > 0 ? args[0] : 0.0;",
        "y = args.Count > 1 ? args[1] : 0.0;",
        "else if (args.Count > 0) y = args[0];",
        "TrackPrefix.Replace(item.Arguments",
        "result.Add(key, Build(trackRoute, integrationStep, lateral, vertical,",
    ):
        if required not in builder_text:
            errors.append("Named multi-track geometry support is incomplete: " + required)
    for required in ("lateralOffsets", "verticalOffsets", "sampled.Position += right * lateral", "if (e.End <= e.Start) return e.EndValue;", "interval.Item2 < interval.Item1"):
        if required not in geometry_text:
            errors.append("Track-relative position sampling is incomplete: " + required)

# Other-track cant interpolation supports BVE half-sine and linear functions.
if multi_track_builder.is_file() and track_geometry.is_file():
    builder_text = multi_track_builder.read_text(encoding="utf-8")
    geometry_text = track_geometry.read_text(encoding="utf-8")
    for required in (
        "ref int interpolationFunction",
        'name == "cant.setfunction"',
        "selected == 0 || selected == 1",
        "UseHalfSineInterpolation = interpolationFunction == 0",
        "currentTrackCant",
        "trackCantFunction",
    ):
        if required not in builder_text:
            errors.append("Other-track cant interpolation support is incomplete: " + required)
    for required in (
        "public bool UseHalfSineInterpolation;",
        "if (e.UseHalfSineInterpolation)",
        "(1.0 - Math.Cos(Math.PI * t)) * 0.5",
        "if (distance > e.End)\n                return e.EndValue;",
    ):
        if required not in geometry_text:
            errors.append("Track profile interpolation function is incomplete: " + required)

# Secondary-track yaw follows the derivative of smooth lateral displacement.
if geometry_file.is_file():
    geometry_text = geometry_file.read_text(encoding="utf-8")
    for required in (
        "ProfileDerivativeAt(lateralOffsets, chainage)",
        "double tangentX = Math.Sin(baseHeading) + Math.Cos(baseHeading) * lateralSlope;",
        "double tangentZ = Math.Cos(baseHeading) - Math.Sin(baseHeading) * lateralSlope;",
        "sampled.HeadingRadians = (float)Math.Atan2(tangentX, tangentZ);",
        "if (e.End <= e.Start || distance > e.End) return 0.0;",
    ):
        if required not in geometry_text:
            errors.append("Secondary-track offset tangent calculation is incomplete: " + required)

# Text .x import must preserve standard nested FrameTransformMatrix hierarchies.
x_reader = PROJECT / "Assets/BVE/Scripts/Import/BveXTextModelReader.cs"
if not x_reader.is_file():
    errors.append("Text DirectX .x model reader is missing.")
else:
    x_reader_text = x_reader.read_text(encoding="utf-8")
    for required in (
        "ReadScope(tokens, 0, tokens.Count, Matrix4x4.identity",
        "FrameTransformMatrix",
        "parentTransform * local",
        "directXMatrix.transpose",
        "transform.inverse.transpose",
        "transform.determinant",
        "ApplyFrameTransform(built, accumulatedTransform",
    ):
        if required not in x_reader_text:
            errors.append("DirectX .x Frame hierarchy support is incomplete: " + required)

# Structures, station/platform assets and repeaters stream around the moving train.
structure_scene_file = PROJECT / "Assets/BVE/Scripts/Rendering/BveStructureSceneRenderer.cs"
x_renderer_file = PROJECT / "Assets/BVE/Scripts/Rendering/BveXModelRenderer.cs"
x_reader_file = PROJECT / "Assets/BVE/Scripts/Import/BveXTextModelReader.cs"
if structure_scene_file.is_file():
    scene_text = structure_scene_file.read_text(encoding="utf-8")
    for required in (
        "LoadedStructureInstanceCount",
        "LoadedSignalModelInstanceCount",
        "structureInstances",
        "GetPlacementIdentity(",
        "RemoveStaleStructureInstances(visibleStructureIds)",
        "ClearSignalInstances()",
        "visibleStructureIds.Add(identity)",
        "structureInstances[identity] = instance",
    ):
        if required not in scene_text:
            errors.append("Incremental BVE structure-instance streaming is incomplete: " + required)

if map_bootstrap.is_file():
    scene_bootstrap_text = map_bootstrap.read_text(encoding="utf-8")
    for required in (
        "private void UpdateVisibleStructureWindow()",
        "UpdateVisibleStructureWindow();",
        "StructureWindowRebuildThresholdMeters",
        "structureSceneRenderer.Build(loadedRouteDocument, loadedTrackGeometry,",
        "structureSceneRenderer.BuildSignals(loadedRouteDocument, routeRuntimeProfile,",
        "lastStructureWindowStartMeters = initialStructureStart;",
        "LoadedStructureInstanceCount",
        "LoadedSignalModelInstanceCount",
        "System.Globalization;",
    ):
        if required not in scene_bootstrap_text:
            errors.append("Moving BVE scenery window is incomplete: " + required)

if x_reader_file.is_file() and x_renderer_file.is_file():
    cache_text = x_reader_file.read_text(encoding="utf-8")
    model_renderer_text = x_renderer_file.read_text(encoding="utf-8")
    for required in (
        "public static BveXModelData LoadCached(string path)",
        "MaximumCachedModels",
        "MaximumCachedVertices",
        "TrimModelCache()",
        "LastWriteTimeUtc.Ticks",
    ):
        if required not in cache_text:
            errors.append("Repeated .x model parse cache is incomplete: " + required)
    if "BveXTextModelReader.LoadCached(modelPath)" not in model_renderer_text:
        errors.append("BVE .x renderer does not use the bounded model parse cache.")

# Structure.PutBetween is parsed and deforms the model across two named track samples.
structure_builder = PROJECT / "Assets/BVE/Scripts/Import/BveStructureCommandBuilder.cs"
structure_data = PROJECT / "Assets/BVE/Scripts/Core/BveRouteData.cs"
x_renderer = PROJECT / "Assets/BVE/Scripts/Rendering/BveXModelRenderer.cs"
structure_renderer = PROJECT / "Assets/BVE/Scripts/Rendering/BveStructureSceneRenderer.cs"
if structure_builder.is_file() and structure_data.is_file() and x_renderer.is_file():
    structure_builder_text = structure_builder.read_text(encoding="utf-8")
    structure_data_text = structure_data.read_text(encoding="utf-8")
    x_renderer_text = x_renderer.read_text(encoding="utf-8")
    structure_renderer_text = structure_renderer.read_text(encoding="utf-8") if structure_renderer.is_file() else ""
    for required in (
        'method.Equals("PutBetween", StringComparison.OrdinalIgnoreCase)',
        "placement.IsBetweenTracks = true",
        "placement.SecondTrackKey",
        "placement.BetweenTracksFlag != 0 && placement.BetweenTracksFlag != 1",
    ):
        if required not in structure_builder_text:
            errors.append("Structure.PutBetween parsing is incomplete: " + required)
    for required in ("IsBetweenTracks", "SecondTrackKey", "BetweenTracksFlag"):
        if required not in structure_data_text:
            errors.append("Structure.PutBetween data model is incomplete: " + required)
    for required in ("DeformBetweenTracks(", "mesh.RecalculateNormals()", "mesh.RecalculateBounds()"):
        if required not in x_renderer_text:
            errors.append("Between-track model deformation is incomplete: " + required)
    for required in ("secondGeometry.SampleAt(", "Vector3.Distance(sample.Position, secondSample.Position)", "placement.BetweenTracksFlag == 0"):
        if required not in structure_renderer_text:
            errors.append("Between-track structure rendering is incomplete: " + required)

# Structure.Put and Repeater placements resolve their own named track geometry.
structure_renderer = PROJECT / "Assets/BVE/Scripts/Rendering/BveStructureSceneRenderer.cs"
if structure_renderer.is_file():
    structure_text = structure_renderer.read_text(encoding="utf-8")
    for required in (
        "IDictionary<string, BveTrackGeometry> trackGeometries",
        "trackGeometries.TryGetValue(trackKey, out geometry)",
        "structureSceneRenderer.Build(route, geometry, loadedTrackGeometries",
    ):
        source = structure_text if required.startswith("IDictionary") or required.startswith("trackGeometries") else ""
        if required.startswith("structureSceneRenderer.Build"):
            source = (PROJECT / "Assets/BVE/Scripts/BveMapPreviewBootstrap.cs").read_text(encoding="utf-8")
        if required not in source:
            errors.append("Multi-track structure placement is incomplete: " + required)

# The preview must assemble all generated per-track meshes and update their visible windows together.
preview_bootstrap = PROJECT / "Assets/BVE/Scripts/BveMapPreviewBootstrap.cs"
if preview_bootstrap.is_file():
    preview_text = preview_bootstrap.read_text(encoding="utf-8")
    for required in (
        "BveTrackGeometryBuilder.BuildAll(route)",
        "loadedTrackGeometries",
        "ConfigureTrackRenderer(secondaryTrack",
        "generatedTrackRenderers.Add(secondaryTrack)",
        "for (int i = 0; i < generatedTrackRenderers.Count; i++)",
    ):
        if required not in preview_text:
            errors.append("Multi-track preview assembly is incomplete: " + required)

# Signal aspect lists are loaded from Signal.Load and attached to placed ground signals.
signal_data = PROJECT / "Assets/BVE/Scripts/Core/BveRouteData.cs"
map_parser = PROJECT / "Assets/BVE/Scripts/Import/BveMapParser.cs"
runtime_profile = PROJECT / "Assets/BVE/Scripts/Simulation/BveRouteRuntimeProfile.cs"
if not signal_data.is_file():
    errors.append("Signal aspect data model is missing.")
if not map_parser.is_file():
    errors.append("BVE map parser is missing.")
if not runtime_profile.is_file():
    errors.append("BVE route runtime profile is missing.")
if signal_data.is_file():
    signal_data_text = signal_data.read_text(encoding="utf-8")
    for required in (
        "class BveSignalAspectDefinition",
        "StructureKeys",
        "GlareStructureKeys",
        "GetStructureKey(int signalIndex)",
        "GetGlareStructureKey(int signalIndex)",
        "SignalAspectListFiles",
        "SignalAspects",
    ):
        if required not in signal_data_text:
            errors.append("Signal aspect data model is incomplete: " + required)
if map_parser.is_file():
    map_parser_text = map_parser.read_text(encoding="utf-8")
    for required in (
        "SignalLoadCall",
        "LoadSignalAspectList(signalFile)",
        "BveTs Signal Aspects List",
        "previousAspect.GlareStructureKeys.Add(glareKey)",
        "route.SignalAspects[key] = aspect",
        "ResolveSafe(Path.GetDirectoryName(sourceFile), signalLoad.Groups[1].Value)",
    ):
        if required not in map_parser_text:
            errors.append("Signal.Load CSV parsing is incomplete: " + required)
if map_parser.is_file():
    signal_csv_text = map_parser.read_text(encoding="utf-8")
    for required in (
        "previousAspect.GlareStructureKeys.Add(glareKey)",
        "aspect.StructureKeys.Add(structureKey)",
        "Keep empty columns",
    ):
        if required not in signal_csv_text:
            errors.append("Signal aspect CSV index preservation is incomplete: " + required)

if runtime_profile.is_file():
    runtime_profile_text = runtime_profile.read_text(encoding="utf-8")
    for required in (
        "route.SignalAspects.TryGetValue(placement.AspectKey",
        "placement.AspectDefinition",
        "TryGetSignalAspect(BveRouteSignalPlacementInfo placement",
        "TryGetSignalStructureKeys(BveRouteSignalPlacementInfo placement",
        "GetStructureKey(signalIndex)",
        "GetGlareStructureKey(signalIndex)",
        "TryGetClearSignalStructureKeys(BveRouteSignalPlacementInfo placement",
        "section.GetClearSignalIndex()",
        "undefined aspect key",
    ):
        if required not in runtime_profile_text:
            errors.append("Ground signal aspect resolution is incomplete: " + required)

# Ground signal scene preview resolves loaded aspect structures and draws them on named tracks.
signal_renderer = PROJECT / "Assets/BVE/Scripts/Rendering/BveStructureSceneRenderer.cs"
preview_bootstrap = PROJECT / "Assets/BVE/Scripts/BveMapPreviewBootstrap.cs"
if not signal_renderer.is_file():
    errors.append("Structure/signal scene renderer is missing.")
else:
    signal_renderer_text = signal_renderer.read_text(encoding="utf-8")
    for required in (
        "BuildSignals(BveRouteDocument route, BveRouteRuntimeProfile profile",
        "profile.GetSignalPlacements()",
        "profile.TryGetCurrentBlockSection(",
        "CreateSignalModel(",
        "BveXModelRenderer",
        "Signal Glare - ",
        "AspectModels",
        "GlareModels",
        "UpdateSignalAspect(int placementSourceOrder, int signalIndex)",
        "placement.Z",
        "placement.RotationZ",
    ):
        if required not in signal_renderer_text:
            errors.append("Ground signal scene preview is incomplete: " + required)
if preview_bootstrap.is_file():
    preview_bootstrap_text = preview_bootstrap.read_text(encoding="utf-8")
    if "structureSceneRenderer.BuildSignals(route, routeRuntimeProfile, geometry" not in preview_bootstrap_text:
        errors.append("Route loading does not invoke the ground signal scene preview.")
    for required in (
        "UpdateVisibleStructureWindow();",
        "private void UpdateVisibleStructureWindow()",
        "StructureWindowRebuildThresholdMeters",
        "structureSceneRenderer.Build(loadedRouteDocument, loadedTrackGeometry,",
        "structureSceneRenderer.BuildSignals(loadedRouteDocument, routeRuntimeProfile,",
        "lastStructureWindowStartMeters = initialStructureStart;",
    ):
        if required not in preview_bootstrap_text:
            errors.append("Moving structure/station scenery window is incomplete: " + required)
    for required in (
        "SetSignalAspectForOccupiedSections(int placementSourceOrder",
        "section.GetSignalIndexForPrecedingTrain(occupiedSectionsAhead)",
        "SetSignalAspectIndex(int placementSourceOrder",
    ):
        if required not in preview_bootstrap_text:
            errors.append("Runtime signal aspect update API is incomplete: " + required)


# Route traffic occupancy is derived from registered forward traffic trains and
# the route's own Section.Begin boundaries; no signal index is hard-coded.
traffic_runtime = PROJECT / "Assets/BVE/Scripts/Simulation/BveRouteTrafficRuntime.cs"
route_profile = PROJECT / "Assets/BVE/Scripts/Simulation/BveRouteRuntimeProfile.cs"
if not traffic_runtime.is_file():
    errors.append("Route traffic occupancy runtime is missing.")
else:
    traffic_text = traffic_runtime.read_text(encoding="utf-8")
    for required in (
        "class BveRouteTrafficRuntime",
        "SetTrainPosition(",
        "SetTrainMotion(",
        "HasAutonomousMotion",
        "MaximumSpeedMetersPerSecond",
        "public void Step(float deltaTime, double routeLengthMeters)",
        "pendingSimulationSeconds = Math.Min(1.0,",
        "double simulationRemaining = Math.Min(0.25, pendingSimulationSeconds);",
        "pendingSimulationSeconds -= simulationRemaining;",
        "while (simulationRemaining > 1e-9)",
        "double dt = Math.Min(0.05, simulationRemaining);",
        "simulationRemaining -= dt;",
        "RemoveTrain(",
        "TryGetOccupiedSectionsAhead(",
        "occupiedSectionsAhead = Math.Max(0,",
        "nearestOccupiedSection - signalSectionIndex);",
        "GetBlockSections()",
        "GetStationStops()",
        "GetNextStoppingStation(",
        "ParsedArrivalTime.Kind == BveStationTimeKind.Pass",
        "DwellRemainingSeconds",
        "station.StoppageSeconds",
        "station.ParsedDepartureTime.Kind == BveStationTimeKind.Terminal",
    ):
        if required not in traffic_text:
            errors.append("Route traffic occupancy implementation is incomplete: " + required)
    if "if (stationRemaining <= 0.0)" not in traffic_text:
        errors.append("AI station overshoot handling does not use its local remaining-distance value.")
    if "if (remaining <= 0.0)" in traffic_text or "if (stationRemaining <= 0.0) return;" in traffic_text:
        errors.append("AI station braking contains an out-of-scope remaining-distance reference.")
if route_profile.is_file():
    profile_text = route_profile.read_text(encoding="utf-8")
    if "public IList<BveRouteBlockSectionInfo> GetBlockSections()" not in profile_text:
        errors.append("Route profile does not expose ordered block boundaries to traffic runtime.")
    if "public IList<BveStationStopInfo> GetStationStops()" not in profile_text:
        errors.append("Route profile does not expose station stop points to traffic runtime.")
if map_bootstrap.is_file():
    bootstrap_text = map_bootstrap.read_text(encoding="utf-8")
    for required in (
        "new BveRouteTrafficRuntime(routeRuntimeProfile)",
        "SetTrafficTrainPosition(",
        "AddTrafficTrain(",
        "routeTrafficRuntime.Step(Time.deltaTime, loadedRouteLengthMeters)",
        "RemoveTrafficTrain(",
        "UpdateTrafficSignalAspects();",
        "routeTrafficRuntime.TryGetOccupiedSectionsAhead(",
        "section.GetSignalIndexForPrecedingTrain(occupiedSectionsAhead)",
        "section.GetClearSignalIndex()",
    ):
        if required not in bootstrap_text:
            errors.append("Traffic occupancy is not connected to live signal updates: " + required)

# Station timetable clock conversion must be shared by route schedule snapshots
# and autonomous traffic dwell handling. These are structural checks, not execution tests.
station_time = PROJECT / "Assets/BVE/Scripts/Core/BveStationTime.cs"
if not station_time.is_file():
    errors.append("Station time value type is missing.")
else:
    station_time_text = station_time.read_text(encoding="utf-8")
    for required in (
        "TryGetOffsetSeconds(int originSecondsSinceMidnight",
        "Kind != BveStationTimeKind.ClockTime",
        "SecondsSinceMidnight >= 86400",
        "originSecondsSinceMidnight >= 86400",
        "if (offsetSeconds < 0) offsetSeconds += 86400",
    ):
        if required not in station_time_text:
            errors.append("Station clock offset validation is incomplete: " + required)
if route_profile.is_file():
    profile_text = route_profile.read_text(encoding="utf-8")
    for required in (
        "TryGetArrivalOffsetSeconds(",
        "TryGetDepartureOffsetSeconds(",
        "ParsedArrivalTime.TryGetOffsetSeconds(",
        "ParsedDepartureTime.TryGetOffsetSeconds(",
    ):
        if required not in profile_text:
            errors.append("Station schedule snapshot does not use shared clock conversion: " + required)
if traffic_runtime.is_file():
    traffic_text = traffic_runtime.read_text(encoding="utf-8")
    if "station.ParsedDepartureTime.TryGetOffsetSeconds(" not in traffic_text:
        errors.append("AI station dwell does not use the shared midnight-aware clock conversion.")
    if "SecondsSinceMidnight -" in traffic_text:
        errors.append("AI station dwell contains a duplicate station clock offset calculation.")

# Touch cab controls must expose a separate emergency-brake latch and route it
# through the input router's emergency channel, not only the service-brake notch.
if map_bootstrap.is_file():
    cab_text = map_bootstrap.read_text(encoding="utf-8")
    for required in (
        "private bool touchEmergencyBrake;",
        "touchEmergencyBrake ? \"非常ブレーキ ON（解除）\" : \"非常ブレーキ\"",
        "touchEmergencyBrake = !touchEmergencyBrake;",
        "GUI.enabled = previousGuiEnabled && operationStarted && !operationPaused;",
        "ApplyTouchControls();",
        "touchEmergencyBrake);",
    ):
        if required not in cab_text:
            errors.append("Touch emergency-brake control is incomplete: " + required)


# Cab traction and direction selection are interlocked against open/closing doors
# and neutral reverser in the shared train dynamics layer.
dynamics_file = PROJECT / "Assets/BVE/Scripts/Simulation/BveTrainDynamics.cs"
if dynamics_file.is_file():
    dynamics_text = dynamics_file.read_text(encoding="utf-8")
    for required in (
        "if (requested != 0 && (!DoorsClosed || DoorsClosing))",
        "EmergencyBrakeApplied || !DoorsClosed || DoorsClosing ||",
        "ReverserPosition == 0",
    ):
        if required not in dynamics_text:
            errors.append("Train control interlock is incomplete: " + required)


# Centred power axes (gamepad sticks and many HID joysticks) must read zero
# at their physical centre, not half traction.
router_file = PROJECT / "Assets/BVE/Scripts/Input/BveControllerInputRouter.cs"
if router_file.is_file():
    router_text = router_file.read_text(encoding="utf-8")
    for required in (
        "Power = ReadCenteredPowerAxis(",
        "private float ReadCenteredPowerAxis(float raw, float min, float max, bool invert)",
        "if (centered <= deadZone) return 0f;",
        "return Mathf.Clamp01((centered - deadZone) / (1f - deadZone));",
    ):
        if required not in router_text:
            errors.append("Centred controller power-axis mapping is incomplete: " + required)


# JC-PS201U family can expose separate HID axes instead of a composite stick.
# Keep both primary and alternate axis paths configurable and device-scoped.
if router_file.is_file():
    for required in (
        'joystickPowerAlternatePath = "<Joystick>/y"',
        'joystickBrakeAlternatePath = "<Joystick>/rz"',
        'joystickBrakeSecondAlternatePath = "<Joystick>/z"',
        'string[] paths = { primaryPath, alternatePath };',
        "FindDeviceAxis(device, powerPath, joystickPowerAlternatePath)",
        "FindDeviceAxis(device, brakePath, joystickBrakeAlternatePath)",
        "private InputControl<float> FindDeviceAxis(",
        "candidate.device == device",
        "InputControlPath.TryFindControl<float>(device, relativePath)",
        "GetDeviceRelativeControlPath(paths[i])",
        "private string GetDeviceRelativeControlPath(string path)",
    ):
        if required not in router_text:
            errors.append("JC-PS201U alternate HID axis mapping is incomplete: " + required)


# USB controller diagnostics and runtime axis remapping support 101U/201U
# without assuming that all HID adapters expose identical control names.
if map_bootstrap.is_file():
    bootstrap_text = map_bootstrap.read_text(encoding="utf-8")
    for required in (
        "private bool controllerSettingsVisible;",
        "private void DrawControllerSettingsWindow(float scale)",
        "inputRouter.GetAxisDiagnostics(16)",
        "inputRouter.SetCustomAxisPaths(",
        "inputRouter.ConfigureAxisCalibration(",
        "controllerInvertPowerAxis = GUI.Toggle(",
        "controllerInvertBrakeAxis = GUI.Toggle(",
        "controllerAxisDeadZone = GUI.HorizontalSlider(",
        'SettingsPrefix + "ControllerPowerAxis"',
        'SettingsPrefix + "ControllerBrakeAxis"',
        'SettingsPrefix + "ControllerInvertPower"',
        'SettingsPrefix + "ControllerInvertBrake"',
        'SettingsPrefix + "ControllerDeadZone"',
        'SettingsPrefix + "ControllerPowerAxisMinimum"',
        'SettingsPrefix + "ControllerPowerAxisMaximum"',
        'SettingsPrefix + "ControllerBrakeAxisMinimum"',
        'SettingsPrefix + "ControllerBrakeAxisMaximum"',
        "controllerPowerAxisMinimum = GUI.HorizontalSlider(",
        "controllerPowerAxisMaximum = GUI.HorizontalSlider(",
        "controllerBrakeAxisMinimum = GUI.HorizontalSlider(",
        "controllerBrakeAxisMaximum = GUI.HorizontalSlider(",
        "inputRouter.ConfigureAxisRanges(",
        '"コントローラー設定"',
        '"自動判定に戻す"',
    ):
        if required not in bootstrap_text:
            errors.append("Controller settings UI is incomplete: " + required)


if router_file.is_file():
    for required in (
        "public void SetCustomAxisPaths(string powerPath, string brakePath)",
        "public void ConfigureAxisCalibration(",
        "deadZone = Mathf.Clamp(axisDeadZone, 0f, 0.3f)",
        "public string GetAxisDiagnostics(int maximumAxes = 12)",
        "foreach (var control in activeDevice.allControls)",
        "if (brakeControl == null)",
        "FindDeviceAxis(device, joystickBrakeSecondAlternatePath, null)",
        "axis.path",
        "axis.ReadValue().ToString(\"0.000\")",
        'powerPath = string.IsNullOrWhiteSpace(customPowerAxisPath)',
        'brakePath = string.IsNullOrWhiteSpace(customBrakeAxisPath)',
    ):
        if required not in router_text:
            errors.append("USB controller diagnostics/remapping is incomplete: " + required)


# Controller axis endpoints must be configurable and guarded against zero-width ranges.
if router_file.is_file():
    for required in (
        "public void ConfigureAxisRanges(",
        "ConfigureRange(powerMinimum, powerMaximum, -1f, 1f",
        "ConfigureRange(brakeMinimum, brakeMaximum, 0f, 1f",
        "high - low < 0.05f",
        "minimum = fallbackMinimum;",
        "maximum = fallbackMaximum;",
    ):
        if required not in router_text:
            errors.append("Controller axis range calibration is incomplete: " + required)




# Import-layer parsers remain independent of UnityEngine so they can be
# exercised with deterministic file-based tests and do not need Unity math APIs.
vehicle_parser_file = PROJECT / "Assets/BVE/Scripts/Import/BveVehicleParser.cs"
if vehicle_parser_file.is_file():
    vehicle_parser_text = vehicle_parser_file.read_text(encoding="utf-8")
    if "Mathf." in vehicle_parser_text:
        errors.append("Vehicle parser references Mathf without a UnityEngine dependency; use System.Math for parser bounds.")

# Vehicle air-brake parameters, runtime pressure states and panel subjects must stay connected.
train_dynamics_file = PROJECT / "Assets/BVE/Scripts/Simulation/BveTrainDynamics.cs"
panel_runtime_file = PROJECT / "Assets/BVE/Scripts/Import/BvePanelRuntime.cs"
if train_dynamics_file.is_file():
    dynamics_text = train_dynamics_file.read_text(encoding="utf-8")
    for required in (
        "public float BrakeCylinderPressurePa { get; private set; }",
        "public float BrakePipePressurePa { get; private set; }",
        "public float MainReservoirPressurePa { get; private set; }",
        "public float StraightAirPipePressurePa { get; private set; }",
        "public float EqualizingReservoirPressurePa { get; private set; }",
        "UpdateAirBrakeSystem(dt, manualBrakeRatio, AutomaticBrakeRatio,",
        "Mathf.Sqrt(oldPa)",
        "Mathf.MoveTowards(currentRoot, targetRoot",
        'String.Equals(type, "Smee", StringComparison.OrdinalIgnoreCase)',
        'String.Equals(type, "Cl", StringComparison.OrdinalIgnoreCase)',
        "vehicle.CompressorCompressionSpeedPaPerSecond * dt",
        "ServiceBrakePressureRatio = Mathf.Clamp(",
        "private float MoveBrakeCylinderPressure(float currentPa, float targetPa, float dt)",
        "vehicle.BcApplyStartPa",
        "vehicle.BcApplyStopPa",
        "vehicle.BcReleaseStartPa",
        "vehicle.BcReleaseStopPa",
    ):
        if required not in dynamics_text:
            errors.append("Vehicle-specific pneumatic brake simulation is incomplete: " + required)

if vehicle_parser_file.is_file():
    for required in (
        'ReadFloatList(result, brakeSection, "PressureRates")',
        'p.BpInitialPressurePa = ReadFloat(result, brakeSection,',
        'ReadFloat(result, "Sap", "ApplySpeed"',
        'ReadFloat(result, "Er", "RapidReleaseSpeed"',
        'ReadFloat(result, "Bp", "RapidReleaseSpeed"',
        'ContainsKey("BcServo")',
        '"ApplyStart", p.BcApplyStartPa',
        '"ApplyStop", p.BcApplyStopPa',
        '"ReleaseStart", p.BcReleaseStartPa',
        '"ReleaseStop", p.BcReleaseStopPa',
        'FallbackPerformance.BcApplyStartPa = p.BcApplyStartPa;',
        'FallbackPerformance.BcReleaseStopPa = p.BcReleaseStopPa;',
        'ReadFloat(result, "Compressor",',
        "FallbackPerformance.BrakePressureRates = p.BrakePressureRates;",
        "FallbackPerformance.CompressorCompressionSpeedPaPerSecond =",
    ):
        if required not in vehicle_parser_text:
            errors.append("Vehicle parameter parser does not transfer brake settings: " + required)

if panel_runtime_file.is_file():
    panel_runtime_text = panel_runtime_file.read_text(encoding="utf-8")
    for required in (
        'else if (key == "bc") value = state.BrakeCylinderPressureKpa;',
        'else if (key == "bp") value = state.BrakePipePressureKpa;',
        'else if (key == "mr") value = state.MainReservoirPressureKpa;',
        'else if (key == "sap") value = state.StraightAirPipePressureKpa;',
        'else if (key == "er") value = state.EqualizingReservoirPressureKpa;',
        "dynamics.BrakeCylinderPressurePa / 1000.0",
        "dynamics.MainReservoirPressurePa / 1000.0",
    ):
        if required not in panel_runtime_text:
            errors.append("BVE panel pressure subjects are not connected to runtime values: " + required)

# Audio loop sources must restart after their state transition stops playback.
# Without the isPlaying check, a clip left assigned by StopLoop() never resumes.
audio_runtime = PROJECT / "Assets/BVE/Scripts/BveVehicleAudioRuntime.cs"
if not audio_runtime.is_file():
    errors.append("Vehicle audio runtime is missing.")
else:
    audio_text = audio_runtime.read_text(encoding="utf-8")
    if "if (source.clip != clip || !source.isPlaying)" not in audio_text:
        errors.append("Vehicle audio loops cannot reliably restart after being stopped.")
    if "private void SetLoopClip(AudioSource source, AudioClip clip)" not in audio_text:
        errors.append("Vehicle audio loop selection helper is missing.")
    if "float lowestThreshold = Single.PositiveInfinity;" not in audio_text:
        errors.append("Run sound fallback does not select the lowest speed threshold deterministically.")
    if "int lowestKey = Int32.MaxValue;" not in audio_text:
        errors.append("Motor sound fallback does not select the lowest notch deterministically.")
    if "CultureInfo.InvariantCulture, out sampleNotch" not in audio_text:
        errors.append("Motor sound notch parsing is not culture invariant.")


if errors:
    print("Unity project integrity check: FAILED")
    for error in errors:
        print(f"- {error}")
    sys.exit(1)

print("Unity project integrity check: PASSED")
print("Checked editor/package settings, enabled scenes, scene GUIDs, and scene script references.")
print("This is a static check only; Unity compilation and Android runtime testing are still required.")
