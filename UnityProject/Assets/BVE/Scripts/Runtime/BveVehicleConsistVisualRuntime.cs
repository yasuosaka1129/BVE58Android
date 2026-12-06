using System;
using UnityEngine;

/// <summary>
/// Applies the route poses calculated by BveVehicleRuntimeController to
/// caller-supplied per-car model roots. This does not create or load vehicle
/// assets; the host supplies one already-loaded GameObject per consist car.
/// </summary>
public sealed class BveVehicleConsistVisualRuntime : MonoBehaviour
{
    private BveVehicleRuntimeController controller;
    private GameObject[] carObjects;

    public int ConfiguredCarCount
    {
        get { return carObjects == null ? 0 : carObjects.Length; }
    }

    /// <summary>
    /// Binds one visible model root to each parsed consist car, in front-to-rear
    /// order. Model roots may contain bogies, body meshes and coupler children.
    /// </summary>
    public bool Configure(
        BveVehicleRuntimeController vehicleController,
        GameObject[] visibleCarObjects,
        out string diagnostic)
    {
        diagnostic = string.Empty;
        if (vehicleController == null ||
            vehicleController.ConsistLayout == null)
        {
            diagnostic = "編成レイアウトを持つ車両コントローラーが必要です。";
            return false;
        }
        if (visibleCarObjects == null ||
            visibleCarObjects.Length != vehicleController.ConsistLayout.Cars.Count)
        {
            diagnostic = "3Dモデル数と編成両数が一致しません。";
            return false;
        }
        for (int i = 0; i < visibleCarObjects.Length; i++)
        {
            if (visibleCarObjects[i] == null)
            {
                diagnostic = "編成の " + (i + 1) + " 両目の3Dモデルがありません。";
                return false;
            }
        }

        controller = vehicleController;
        carObjects = (GameObject[])visibleCarObjects.Clone();
        return RefreshPoses(out diagnostic);
    }

    /// <summary>Updates all car roots. Safe to call from LateUpdate or a host loop.</summary>
    public bool RefreshPoses(out string diagnostic)
    {
        diagnostic = string.Empty;
        if (controller == null || carObjects == null)
        {
            diagnostic = "編成3Dモデルが設定されていません。";
            return false;
        }

        // Evaluate all poses first so a partial update cannot leave a consist
        // with only some cars moved when a later car is outside rail coverage.
        var poses = new BveVehiclePose[carObjects.Length];
        for (int i = 0; i < carObjects.Length; i++)
        {
            if (!controller.TryGetConsistCarPose(i, out poses[i], out diagnostic))
            {
                diagnostic = (i + 1) + "両目の配置に失敗しました: " + diagnostic;
                return false;
            }
        }

        for (int i = 0; i < carObjects.Length; i++)
        {
            BveVehiclePose pose = poses[i];
            carObjects[i].transform.position = new Vector3(
                (float)pose.Position.X,
                (float)pose.Position.Y,
                (float)pose.Position.Z);
            carObjects[i].transform.rotation = Quaternion.LookRotation(
                new Vector3(
                    (float)pose.Forward.X,
                    (float)pose.Forward.Y,
                    (float)pose.Forward.Z),
                new Vector3(
                    (float)pose.Up.X,
                    (float)pose.Up.Y,
                    (float)pose.Up.Z));
        }
        return true;
    }

    /// <summary>Unity updates model transforms after the vehicle motion update.</summary>
    private void LateUpdate()
    {
        string ignored;
        RefreshPoses(out ignored);
    }

    public void Clear()
    {
        controller = null;
        carObjects = null;
    }
}
