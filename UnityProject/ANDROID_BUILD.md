# Unity Android APK build

The Unity project targets **Unity 6.0.32f1** and builds a debug-signed ARM64 APK.

## One-time GitHub setup

A Unity Editor license is required for an actual Editor compile and Android build.

1. In Unity Hub, activate the Unity Editor license you are entitled to use.
2. Obtain the license file in ULF format through Unity's normal license-management process.
3. Open this GitHub repository's **Settings → Secrets and variables → Actions**.
4. Create a repository secret named UNITY_LICENSE.
5. Paste the complete contents of the ULF file as the secret value. Do not commit the license file or paste it into an issue or chat.

The workflow deliberately checks for this secret. If it is absent, the workflow reports that Unity compilation and APK creation were skipped; a skipped build must not be interpreted as a successful compile.

## Run the build

Open **Actions → Unity Android APK build → Run workflow** and select feature/controller-input-foundation.

When the license is available, the workflow opens UnityProject with Unity 6000.0.32f1, switches to Android, compiles the project and builds an ARM64 APK.

## Get the APK

After a successful run:

1. Open the completed **Unity Android APK build** workflow run.
2. In **Artifacts**, download BVE58Android-Unity-Android-APK.
3. Extract the artifact ZIP. It contains BVE58Android.apk.

The APK is a development build signed with Unity's default debug key. It is for testing, not Play Store distribution.

## What the build does not prove

A successful APK build proves that Unity compiled and packaged the project. It does not prove that every BVE route, vehicle, sound, controller, signal system or Android device works correctly. Those require route-specific tests and testing on the target Android hardware.
