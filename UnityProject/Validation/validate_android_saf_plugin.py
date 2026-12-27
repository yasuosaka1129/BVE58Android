#!/usr/bin/env python3
"""Static packaging checks for the Unity Android SAF bridge."""
from pathlib import Path
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
JAVA = ROOT / "UnityProject/Assets/Plugins/Android/com/bve58android/unity/BveSafUnityPlayerActivity.java"
MAIN_MANIFEST = ROOT / "UnityProject/Assets/Plugins/Android/AndroidManifest.xml"
UI = ROOT / "UnityProject/Assets/BVE/Scripts/Runtime/BveScenarioSelectionUI.cs"
DAY_NIGHT = ROOT / "UnityProject/Assets/BVE/Scripts/Runtime/BveDayNightLightingRuntime.cs"
WORLD = ROOT / "UnityProject/Assets/BVE/Scripts/Runtime/BveWorldRuntime.cs"
LOOSE_JAVA = ROOT / "UnityProject/Assets/Plugins/Android/BveSafUnityPlayerActivity.java"
STARTUP_SCENE = ROOT / "UnityProject/Assets/Scenes/BVEStartup.unity"
STARTUP_SCENE_META = ROOT / "UnityProject/Assets/Scenes/BVEStartup.unity.meta"
BUILD_SETTINGS = ROOT / "UnityProject/ProjectSettings/EditorBuildSettings.asset"

def require(condition, message):
    if not condition:
        raise RuntimeError(message)

def main():
    for path in (JAVA, MAIN_MANIFEST, UI):
        require(path.is_file(), f"Missing required Android SAF integration file: {path.relative_to(ROOT)}")
    require(not LOOSE_JAVA.exists(), "Obsolete root-level SAF Java source must not be present")
    for path in (STARTUP_SCENE, STARTUP_SCENE_META, BUILD_SETTINGS):
        require(path.is_file(), f"Missing Unity Android startup scene/build setting: {path.relative_to(ROOT)}")
    scene_meta = STARTUP_SCENE_META.read_text(encoding="utf-8")
    build_settings = BUILD_SETTINGS.read_text(encoding="utf-8")
    require("guid: 5b8a4a1d6f2c4b2e9d3a7c1f0e8b6a42" in scene_meta,
            "Startup scene GUID is missing or mismatched")
    require("Assets/Scenes/BVEStartup.unity" in build_settings and
            "guid: 5b8a4a1d6f2c4b2e9d3a7c1f0e8b6a42" in build_settings and
            "enabled: 1" in build_settings,
            "Startup scene is not enabled in Unity build settings")
    scene_text = STARTUP_SCENE.read_text(encoding="utf-8")
    require("RenderSettings:" in scene_text,
            "Startup scene does not contain valid scene settings")
    require("SceneRoots:" in scene_text and "m_Roots: []" in scene_text,
            "Unity 6 startup scene root metadata is missing")

    require(not (ROOT / "UnityProject/Assets/Plugins/Android/BveSafUnityPlayer.androidlib").exists(),
            "Obsolete nested SAF Android library module must be removed")

    root = ET.parse(MAIN_MANIFEST).getroot()
    android = "{http://schemas.android.com/apk/res/android}"
    tools = "{http://schemas.android.com/tools}"
    activities = root.findall("./application/activity")
    custom = [a for a in activities if a.get(android + "name") ==
              "com.bve58android.unity.BveSafUnityPlayerActivity"]
    require(len(custom) == 1, "Custom SAF Unity activity must be declared exactly once")
    activity = custom[0]
    require(activity.get(android + "exported") == "true", "Launcher activity must set android:exported=true")
    require(activity.get(android + "theme") == "@style/BaseUnityGameActivityTheme",
            "GameActivity launcher must use the GameActivity theme")
    require(any(m.get(android + "name") == "android.app.lib_name" and
                m.get(android + "value") == "game" for m in activity.findall("meta-data")),
            "GameActivity launcher must declare native library name game")
    require(activity.get(android + "launchMode") == "singleTask", "Unexpected SAF activity launch mode")
    require(activity.get(android + "screenOrientation") == "landscape",
            "BVE Android launcher must force landscape orientation")
    require(any(f.find("action").get(android + "name") == "android.intent.action.MAIN"
                for f in activity.findall("intent-filter")), "SAF activity must be the launcher activity")
    require(any(a.get(android + "name") == "com.unity3d.player.UnityPlayerGameActivity"
                and a.get(tools + "node") == "remove" for a in activities),
            "Default Unity activity removal directive is missing")

    java = JAVA.read_text(encoding="utf-8")
    for token in ("extends UnityPlayerGameActivity", "UnityPlayerForGameActivity", "ACTION_OPEN_DOCUMENT_TREE",
                  "takePersistableUriPermission", "OnSafFolderSelected",
                  "OnSafFolderPickerCancelled", "OnSafFolderPickerFailed"):
        require(token in java, f"SAF activity callback implementation missing: {token}")
    for token in ("readDocumentBytes", "BufferedInputStream", "64 * 1024"):
        require(token in java, f"Buffered SAF byte reader is missing: {token}")
    saf_tree_source = (ROOT / "UnityProject/Assets/BVE/Scripts/Scenarios/BveAndroidSafScenarioTree.cs").read_text(encoding="utf-8")
    require('CallStatic<byte[]>("readDocumentBytes", documentUriString)' in saf_tree_source,
            "Unity SAF adapter must use the buffered Java byte reader")
    require('stream.Call<int>("read")' not in saf_tree_source,
            "Per-byte JNI reads must not be used for SAF documents")
    ui = UI.read_text(encoding="utf-8")
    for token in ("openScenariosFolderPicker", "OnSafFolderSelected",
                  "OnSafFolderPickerCancelled", "OnSafFolderPickerFailed"):
        require(token in ui, f"Unity UI bridge method missing: {token}")
    require("Screen.orientation = ScreenOrientation.LandscapeLeft" in ui,
            "Scenario selection UI must request landscape orientation")
    require("選択したシナリオで運転開始" in ui and
            "GetWeightedRandomRouteIndex(" in ui and
            "GetWeightedRandomVehicleIndex(" in ui and
            "scenario, selectionRandom" in ui,
            "Scenario selection must start the selected Scenario with BVE weighted Route/Vehicle candidates")
    require("車両データが未指定です。" not in ui and
            "車両ファイル検索" not in ui and
            "Vehicle.txt を選択してください。" not in ui,
            "Scenario selection must not expose a separate manual Vehicle picker")

    day_night = DAY_NIGHT.read_text(encoding="utf-8")
    world = WORLD.read_text(encoding="utf-8")
    require('transform, "BVE Scenario Selection UI",' in ui and
            "BveRuntimeUiToolkit.ScenarioMenuSortingOrder" in ui and
            "toolkitSettingsPanel.BringToFront()" in ui and
            "toolkitSettingsButton.BringToFront()" in ui,
            "Home settings overlay must be brought above other runtime UI layers")
    require('CreateSettingsButton("時間"' in ui and
            'ShowSettingsTab(settingsScroll, "time")' in ui and
            'dayNightSettings.AddSettingsControls(timePage)' in ui,
            "Time-of-day controls must be hosted in the Settings > Time tab")
    require("public void AddSettingsControls(VisualElement parent)" in day_night and
            "BuildToolkitTimePanel" not in day_night and
            "CreateDocument(" not in day_night,
            "Time controls must not create a separate full-screen UI document")
    require(world.index("AddComponent<BveDayNightLightingRuntime>()") <
            world.index("AddComponent<BveScenarioSelectionUI>()") and
            world.index("AddComponent<BveGraphicsSettingsRuntime>()") <
            world.index("AddComponent<BveScenarioSelectionUI>()"),
            "Settings providers must initialize before the home UI is constructed")

    saf_tree = (ROOT / "UnityProject/Assets/BVE/Scripts/Scenarios/BveAndroidSafScenarioTree.cs").read_text(encoding="utf-8")
    require("Scenarios のフォルダー内容を Android のファイル管理機能から取得できませんでした。" in saf_tree,
            "SAF null-cursor enumeration must report a useful error")

    print("Android SAF plugin packaging and startup scene checks passed.")

if __name__ == "__main__":
    try:
        main()
    except Exception as exc:
        print(f"Android SAF plugin validation failed: {exc}", file=sys.stderr)
        sys.exit(1)
