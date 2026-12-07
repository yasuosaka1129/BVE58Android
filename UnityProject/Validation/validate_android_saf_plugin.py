#!/usr/bin/env python3
"""Static packaging checks for the Unity Android SAF bridge."""
from pathlib import Path
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
PLUGIN = ROOT / "UnityProject/Assets/Plugins/Android/BveSafUnityPlayer.androidlib"
JAVA = PLUGIN / "src/main/java/com/bve58android/unity/BveSafUnityPlayerActivity.java"
LIB_MANIFEST = PLUGIN / "src/main/AndroidManifest.xml"
MAIN_MANIFEST = ROOT / "UnityProject/Assets/Plugins/Android/AndroidManifest.xml"
GRADLE = PLUGIN / "build.gradle"
UI = ROOT / "UnityProject/Assets/BVE/Scripts/Runtime/BveScenarioSelectionUI.cs"
LOOSE_JAVA = ROOT / "UnityProject/Assets/Plugins/Android/BveSafUnityPlayerActivity.java"
STARTUP_SCENE = ROOT / "UnityProject/Assets/Scenes/BVEStartup.unity"
STARTUP_SCENE_META = ROOT / "UnityProject/Assets/Scenes/BVEStartup.unity.meta"
BUILD_SETTINGS = ROOT / "UnityProject/ProjectSettings/EditorBuildSettings.asset"

def require(condition, message):
    if not condition:
        raise RuntimeError(message)

def main():
    for path in (JAVA, LIB_MANIFEST, MAIN_MANIFEST, GRADLE, UI):
        require(path.is_file(), f"Missing required Android SAF integration file: {path.relative_to(ROOT)}")
    require(not LOOSE_JAVA.exists(), "Loose Java source still exists outside the .androidlib module")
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

    gradle = GRADLE.read_text(encoding="utf-8")
    require("com.android.library" in gradle, "Android plugin must use com.android.library")
    require('namespace "com.bve58android.unity"' in gradle, "Android plugin namespace mismatch")
    require("unity.compileSdkVersion" in gradle, "Android plugin must use Unity compile SDK setting")
    require("implementation project(':unityLibrary')" not in gradle,
            "SAF Android library must not depend on its parent unityLibrary (circular Gradle dependency)")
    require("compileOnly files('../libs/unity-classes.jar')" in gradle,
            "SAF Android library must compile against Unity's generated unity-classes.jar")

    ET.parse(LIB_MANIFEST)
    root = ET.parse(MAIN_MANIFEST).getroot()
    android = "{http://schemas.android.com/apk/res/android}"
    tools = "{http://schemas.android.com/tools}"
    activities = root.findall("./application/activity")
    custom = [a for a in activities if a.get(android + "name") ==
              "com.bve58android.unity.BveSafUnityPlayerActivity"]
    require(len(custom) == 1, "Custom SAF Unity activity must be declared exactly once")
    activity = custom[0]
    require(activity.get(android + "exported") == "true", "Launcher activity must set android:exported=true")
    require(activity.get(android + "launchMode") == "singleTask", "Unexpected SAF activity launch mode")
    require(any(f.find("action").get(android + "name") == "android.intent.action.MAIN"
                for f in activity.findall("intent-filter")), "SAF activity must be the launcher activity")
    require(any(a.get(android + "name") == "com.unity3d.player.UnityPlayerActivity"
                and a.get(tools + "node") == "remove" for a in activities),
            "Default Unity activity removal directive is missing")

    java = JAVA.read_text(encoding="utf-8")
    for token in ("extends UnityPlayerActivity", "ACTION_OPEN_DOCUMENT_TREE",
                  "takePersistableUriPermission", "OnSafFolderSelected",
                  "OnSafFolderPickerCancelled", "OnSafFolderPickerFailed"):
        require(token in java, f"SAF activity callback implementation missing: {token}")
    ui = UI.read_text(encoding="utf-8")
    for token in ("openScenariosFolderPicker", "OnSafFolderSelected",
                  "OnSafFolderPickerCancelled", "OnSafFolderPickerFailed"):
        require(token in ui, f"Unity UI bridge method missing: {token}")

    print("Android SAF plugin packaging and startup scene checks passed.")

if __name__ == "__main__":
    try:
        main()
    except Exception as exc:
        print(f"Android SAF plugin validation failed: {exc}", file=sys.stderr)
        sys.exit(1)
