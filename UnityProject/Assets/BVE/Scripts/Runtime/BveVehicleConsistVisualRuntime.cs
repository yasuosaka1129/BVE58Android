using System;
using UnityEngine;

/// <summary>
/// Applies route poses to caller-supplied consist car models and optional
/// bogie/coupler roots. Vehicle assets remain caller-owned; this component
/// does not invent missing model geometry or BVE vehicle model references.
/// </summary>
public sealed class BveVehicleConsistVisualRuntime : MonoBehaviour
{
    private BveVehicleRuntimeController controller;
    private GameObject[] carObjects;
    private GameObject[][] bogieObjects;
    private double[][] bogieOffsetsM;
    private GameObject[] frontCouplerObjects;
    private GameObject[] rearCouplerObjects;
    private bool ownsCarObjects;
    private System.Collections.Generic.List<Mesh> ownedMeshes;
    private System.Collections.Generic.List<Material> ownedMaterials;
    private System.Collections.Generic.List<Texture2D> ownedTextures;

    public int ConfiguredCarCount
    {
        get { return carObjects == null ? 0 : carObjects.Length; }
    }

    public bool HasBogieBindings
    {
        get { return bogieObjects != null; }
    }

    public bool HasCouplerBindings
    {
        get { return frontCouplerObjects != null || rearCouplerObjects != null; }
    }

    /// <summary>
    /// Binds one visible model root to each parsed consist car, in front-to-rear
    /// order. Child bogies and couplers may remain part of the car hierarchy.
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
            BveShadowRuntime.ConfigureHierarchy(visibleCarObjects[i]);
        }

        DestroyOwnedCarObjects();
        controller = vehicleController;
        carObjects = (GameObject[])visibleCarObjects.Clone();
        ownsCarObjects = false;
        bogieObjects = null;
        bogieOffsetsM = null;
        frontCouplerObjects = null;
        rearCouplerObjects = null;
        if (RefreshPoses(out diagnostic))
            return true;

        controller = null;
        carObjects = null;
        ownsCarObjects = false;
        return false;
    }

    /// <summary>
    /// Builds a separate Unity hierarchy for every parsed car model and binds
    /// those roots to the current consist. The generated roots are owned by
    /// this runtime and are destroyed by Clear or when replaced.
    /// </summary>
    public bool ConfigureFromModels(
        BveVehicleRuntimeController vehicleController,
        BveXModel[] perCarModels,
        out string diagnostic)
    {
        diagnostic = string.Empty;
        if (vehicleController == null || vehicleController.ConsistLayout == null)
        {
            diagnostic = "編成レイアウトを持つ車両コントローラーが必要です。";
            return false;
        }
        if (perCarModels == null ||
            perCarModels.Length != vehicleController.ConsistLayout.Cars.Count)
        {
            diagnostic = "車両モデル数と編成両数が一致しません。";
            return false;
        }

        GameObject[] roots;
        System.Collections.Generic.List<Mesh> generatedMeshes;
        System.Collections.Generic.List<Material> generatedMaterials;
        System.Collections.Generic.List<string> buildDiagnostics;
        if (!BveVehicleConsistModelFactory.TryCreateCarRoots(
            perCarModels, out roots, out generatedMeshes,
            out generatedMaterials, out buildDiagnostics))
        {
            diagnostic = buildDiagnostics == null
                ? "車両モデルの生成に失敗しました。"
                : string.Join(" | ", buildDiagnostics.ToArray());
            return false;
        }

        if (!Configure(vehicleController, roots, out diagnostic))
        {
            BveVehicleConsistModelFactory.DestroyRoots(roots);
            BveVehicleConsistModelFactory.DestroyResources(
                generatedMeshes, generatedMaterials);
            return false;
        }
        ownsCarObjects = true;
        ownedMeshes = generatedMeshes;
        ownedMaterials = generatedMaterials;
        if (buildDiagnostics != null && buildDiagnostics.Count > 0)
            diagnostic = string.Join(" | ", buildDiagnostics.ToArray());
        return true;
    }

    /// <summary>
    /// Loads explicitly selected per-car text-.x files from the attached
    /// Scenarios tree, builds their Unity hierarchies and binds them to the train.
    /// This is an explicit model-path import, not automatic Vehicle.txt discovery.
    /// </summary>
    public bool ConfigureFromScenarioTree(
        BveVehicleRuntimeController vehicleController,
        IBveScenarioTree scenarioTree,
        string[] scenarioRelativeModelPaths,
        out string diagnostic)
    {
        if (scenarioTree is IBveScenarioSelectiveTree)
        {
            // The asset loader resolves each consist model and texture on
            // demand through SAF's per-directory cache; never enumerate the
            // full Scenarios tree for an explicitly declared train consist.
            return ConfigureFromScenarioTree(
                vehicleController, scenarioTree, scenarioRelativeModelPaths,
                (System.Collections.Generic.ISet<string>)null, out diagnostic);
        }

        System.Collections.Generic.List<string> indexDiagnostics;
        System.Collections.Generic.HashSet<string> index =
            BveVehicleConsistModelAssetLoader.BuildAssetPathIndex(
                scenarioTree, indexDiagnostics = new System.Collections.Generic.List<string>());
        if (indexDiagnostics.Count > 0 && index.Count == 0)
        {
            diagnostic = string.Join(" | ", indexDiagnostics.ToArray());
            return false;
        }
        return ConfigureFromScenarioTree(
            vehicleController, scenarioTree, scenarioRelativeModelPaths,
            index, out diagnostic);
    }

    /// <summary>
    /// Variant for multi-train routes. Pass the scenario-session path index
    /// shared with Structure/FreeObj and other train consists to avoid a full
    /// SAF directory enumeration for each opposing train.
    /// </summary>
    public bool ConfigureFromScenarioTree(
        BveVehicleRuntimeController vehicleController,
        IBveScenarioTree scenarioTree,
        string[] scenarioRelativeModelPaths,
        System.Collections.Generic.ISet<string> indexedPaths,
        out string diagnostic)
    {
        BveVehicleConsistModelAssetSet assets;
        System.Collections.Generic.List<string> loadDiagnostics;
        if (!BveVehicleConsistModelAssetLoader.TryLoad(
            scenarioTree, scenarioRelativeModelPaths, indexedPaths,
            out assets, out loadDiagnostics))
        {
            diagnostic = loadDiagnostics == null
                ? "車両モデル・テクスチャの読み込みに失敗しました。"
                : string.Join(" | ", loadDiagnostics.ToArray());
            return false;
        }

        if (vehicleController == null || vehicleController.ConsistLayout == null ||
            assets.Models.Length != vehicleController.ConsistLayout.Cars.Count)
        {
            BveVehicleConsistModelAssetLoader.DestroyTextures(assets.OwnedTextures);
            diagnostic = "車両モデル数と編成両数が一致しません。";
            return false;
        }

        GameObject[] roots;
        System.Collections.Generic.List<Mesh> generatedMeshes;
        System.Collections.Generic.List<Material> generatedMaterials;
        System.Collections.Generic.List<string> buildDiagnostics;
        if (!BveVehicleConsistModelFactory.TryCreateCarRoots(
            assets.Models, assets.Textures, out roots,
            out generatedMeshes, out generatedMaterials, out buildDiagnostics))
        {
            BveVehicleConsistModelAssetLoader.DestroyTextures(assets.OwnedTextures);
            diagnostic = buildDiagnostics == null
                ? "車両モデルのUnity変換に失敗しました。"
                : string.Join(" | ", buildDiagnostics.ToArray());
            return false;
        }

        if (!Configure(vehicleController, roots, out diagnostic))
        {
            BveVehicleConsistModelFactory.DestroyRoots(roots);
            BveVehicleConsistModelFactory.DestroyResources(
                generatedMeshes, generatedMaterials);
            BveVehicleConsistModelAssetLoader.DestroyTextures(assets.OwnedTextures);
            return false;
        }

        ownsCarObjects = true;
        ownedMeshes = generatedMeshes;
        ownedMaterials = generatedMaterials;
        ownedTextures = assets.OwnedTextures;
        if (loadDiagnostics != null && loadDiagnostics.Count > 0)
            diagnostic = string.Join(" | ", loadDiagnostics.ToArray());
        if (buildDiagnostics != null && buildDiagnostics.Count > 0)
            diagnostic = diagnostic.Length == 0
                ? string.Join(" | ", buildDiagnostics.ToArray())
                : diagnostic + " | " +
                    string.Join(" | ", buildDiagnostics.ToArray());
        return true;
    }

    /// <summary>
    /// Loads an explicit vehicle-model manifest from Scenarios, then imports
    /// the listed per-car models and textures. This avoids guessing model paths
    /// from Vehicle.txt, which has no universal body-model field.
    /// </summary>
    public bool ConfigureFromScenarioManifest(
        BveVehicleRuntimeController vehicleController,
        IBveScenarioTree scenarioTree,
        string manifestRelativePath,
        out string diagnostic)
    {
        return ConfigureFromScenarioManifest(
            vehicleController, scenarioTree, manifestRelativePath,
            null, out diagnostic);
    }

    /// <summary>
    /// Manifest import variant that reuses the route session's Scenarios
    /// index. The index is shared with Structure/FreeObj so a long SAF tree
    /// is not recursively enumerated again when the player train is created.
    /// </summary>
    public bool ConfigureFromScenarioManifest(
        BveVehicleRuntimeController vehicleController,
        IBveScenarioTree scenarioTree,
        string manifestRelativePath,
        System.Collections.Generic.ISet<string> indexedPaths,
        out string diagnostic)
    {
        diagnostic = string.Empty;
        if (scenarioTree == null)
        {
            diagnostic = "Scenarios フォルダーが接続されていません。";
            return false;
        }

        string normalizedManifestPath;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
            manifestRelativePath, out normalizedManifestPath))
        {
            diagnostic = "車両モデル一覧ファイルのパスが不正です。";
            return false;
        }

        byte[] bytes;
        try
        {
            bytes = scenarioTree.ReadAllBytes(normalizedManifestPath);
        }
        catch (Exception ex)
        {
            diagnostic = "車両モデル一覧ファイルを読み込めません: " + ex.Message;
            return false;
        }
        if (bytes == null || bytes.Length == 0 || bytes.Length > 1024 * 1024)
        {
            diagnostic = "車両モデル一覧ファイルが空、または1MBを超えています。";
            return false;
        }

        string text;
        try
        {
            text = BveTextEncodingDecoder.DecodeAuto(bytes, "utf-8");
        }
        catch (Exception ex)
        {
            diagnostic = "車両モデル一覧の文字コードを変換できません: " + ex.Message;
            return false;
        }

        BveVehicleModelManifest manifest =
            BveVehicleModelManifestParser.Parse(normalizedManifestPath, text);
        if (manifest == null || !manifest.IsValid)
        {
            diagnostic = manifest == null
                ? "車両モデル一覧を解析できません。"
                : string.Join(" | ", manifest.Diagnostics.ToArray());
            return false;
        }

        if (indexedPaths == null)
            return ConfigureFromScenarioTree(
                vehicleController, scenarioTree,
                manifest.CarModelPaths.ToArray(), out diagnostic);

        return ConfigureFromScenarioTree(
            vehicleController, scenarioTree,
            manifest.CarModelPaths.ToArray(), indexedPaths, out diagnostic);
    }

    /// <summary>
    /// Finds the DirectX .x animation runtime attached to one imported car.
    /// Caller-owned models without AnimationSets return false, not an error.
    /// </summary>
    public bool TryGetCarAnimationRuntime(
        int carIndex,
        out BveXAnimationRuntime animationRuntime,
        out string diagnostic)
    {
        animationRuntime = null;
        diagnostic = string.Empty;
        if (carObjects == null || carIndex < 0 || carIndex >= carObjects.Length ||
            carObjects[carIndex] == null)
        {
            diagnostic = "車両アニメーションの車両番号が範囲外です。";
            return false;
        }

        animationRuntime =
            carObjects[carIndex].GetComponent<BveXAnimationRuntime>();
        if (animationRuntime == null || !animationRuntime.IsInitialized)
        {
            animationRuntime = null;
            diagnostic = (carIndex + 1) +
                "両目の車両モデルに再生可能な .x AnimationSet がありません。";
            return false;
        }
        return true;
    }

    /// <summary>Starts one parsed .x AnimationSet on the requested consist car.</summary>
    public bool TryPlayCarAnimationSet(
        int carIndex, int animationSetIndex, bool loop, out string diagnostic)
    {
        BveXAnimationRuntime animationRuntime;
        if (!TryGetCarAnimationRuntime(
            carIndex, out animationRuntime, out diagnostic))
            return false;
        return animationRuntime.Play(animationSetIndex, loop, out diagnostic);
    }

    /// <summary>
    /// Starts a named .x AnimationSet on one consist car. The source name is
    /// matched case-insensitively and duplicate names are rejected.
    /// </summary>
    public bool TryPlayCarAnimationSet(
        int carIndex, string animationSetName, bool loop,
        out string diagnostic)
    {
        BveXAnimationRuntime animationRuntime;
        if (!TryGetCarAnimationRuntime(
            carIndex, out animationRuntime, out diagnostic))
            return false;

        int animationSetIndex;
        if (!animationRuntime.TryGetAnimationSetIndex(
            animationSetName, out animationSetIndex))
        {
            diagnostic = "車両" + (carIndex + 1) +
                "両目に一意なAnimationSet '" +
                (animationSetName ?? string.Empty) + "' がありません。";
            return false;
        }
        return animationRuntime.Play(
            animationSetIndex, loop, out diagnostic);
    }

    /// <summary>Stops the selected car's animation while retaining its current pose.</summary>
    public bool TryStopCarAnimation(int carIndex, out string diagnostic)
    {
        BveXAnimationRuntime animationRuntime;
        if (!TryGetCarAnimationRuntime(
            carIndex, out animationRuntime, out diagnostic))
            return false;
        animationRuntime.Stop();
        return true;
    }

    /// <summary>
    /// Optionally binds separately animated bogies and couplers.
    /// Bogie offsets are supplied by the vehicle model in metres from each
    /// car center (+ toward its front); no generic bogie spacing is assumed.
    /// Pass null for any optional group that is not available.
    /// </summary>
    public bool ConfigureRunningGear(
        GameObject[][] perCarBogieObjects,
        double[][] perCarBogieOffsetsM,
        GameObject[] perCarFrontCouplers,
        GameObject[] perCarRearCouplers,
        out string diagnostic)
    {
        diagnostic = string.Empty;
        if (controller == null || carObjects == null)
        {
            diagnostic = "先に編成車両モデルを設定してください。";
            return false;
        }

        int count = carObjects.Length;
        if ((perCarBogieObjects == null) != (perCarBogieOffsetsM == null))
        {
            diagnostic = "台車モデルと台車位置はセットで指定してください。";
            return false;
        }
        if (perCarBogieObjects != null)
        {
            if (perCarBogieObjects.Length != count ||
                perCarBogieOffsetsM.Length != count)
            {
                diagnostic = "台車設定の車両数が編成両数と一致しません。";
                return false;
            }
            for (int car = 0; car < count; car++)
            {
                if (perCarBogieObjects[car] == null ||
                    perCarBogieOffsetsM[car] == null ||
                    perCarBogieObjects[car].Length != perCarBogieOffsetsM[car].Length)
                {
                    diagnostic = (car + 1) + "両目の台車モデル数と位置数が一致しません。";
                    return false;
                }
                for (int bogie = 0; bogie < perCarBogieObjects[car].Length; bogie++)
                {
                    if (perCarBogieObjects[car][bogie] == null ||
                        !IsFiniteOffset(perCarBogieOffsetsM[car][bogie]))
                    {
                        diagnostic = (car + 1) + "両目の台車設定に不正な値があります。";
                        return false;
                    }
                }
            }
        }
        if (!ValidateCouplerArray(perCarFrontCouplers, count, "前側", out diagnostic) ||
            !ValidateCouplerArray(perCarRearCouplers, count, "後側", out diagnostic))
            return false;

        bogieObjects = CloneJagged(perCarBogieObjects);
        bogieOffsetsM = CloneJagged(perCarBogieOffsetsM);
        frontCouplerObjects = CloneArray(perCarFrontCouplers);
        rearCouplerObjects = CloneArray(perCarRearCouplers);
        return RefreshPoses(out diagnostic);
    }

    /// <summary>Updates all bound car, bogie and coupler transforms atomically.</summary>
    public bool RefreshPoses(out string diagnostic)
    {
        diagnostic = string.Empty;
        if (controller == null || carObjects == null)
        {
            diagnostic = "編成3Dモデルが設定されていません。";
            return false;
        }

        int count = carObjects.Length;
        var carPoses = new BveVehiclePose[count];
        var bogiePoses = new BveVehiclePose[count][];
        var frontCouplerPoses = frontCouplerObjects == null
            ? null : new BveVehiclePose[count];
        var rearCouplerPoses = rearCouplerObjects == null
            ? null : new BveVehiclePose[count];

        // Calculate every required transform before applying any of them.
        for (int car = 0; car < count; car++)
        {
            if (!controller.TryGetConsistCarPose(car, out carPoses[car], out diagnostic))
            {
                diagnostic = (car + 1) + "両目の車体配置に失敗しました: " + diagnostic;
                return false;
            }

            if (bogieObjects != null)
            {
                bogiePoses[car] = new BveVehiclePose[bogieObjects[car].Length];
                for (int bogie = 0; bogie < bogiePoses[car].Length; bogie++)
                {
                    if (!controller.TryGetConsistCarFeaturePose(
                        car, bogieOffsetsM[car][bogie], 0.0, 0.0,
                        out bogiePoses[car][bogie], out diagnostic))
                    {
                        diagnostic = (car + 1) + "両目の台車配置に失敗しました: " + diagnostic;
                        return false;
                    }
                }
            }

            double halfLength = controller.ConsistLayout.CarLengthM * 0.5;
            if (frontCouplerPoses != null &&
                !controller.TryGetConsistCarFeaturePose(
                    car, halfLength, 0.0, 0.0,
                    out frontCouplerPoses[car], out diagnostic))
            {
                diagnostic = (car + 1) + "両目の前側連結器配置に失敗しました: " + diagnostic;
                return false;
            }
            if (rearCouplerPoses != null &&
                !controller.TryGetConsistCarFeaturePose(
                    car, -halfLength, 0.0, 0.0,
                    out rearCouplerPoses[car], out diagnostic))
            {
                diagnostic = (car + 1) + "両目の後側連結器配置に失敗しました: " + diagnostic;
                return false;
            }
        }

        for (int car = 0; car < count; car++)
        {
            ApplyPose(carObjects[car], carPoses[car]);
            if (bogieObjects != null)
            {
                for (int bogie = 0; bogie < bogieObjects[car].Length; bogie++)
                    ApplyPose(bogieObjects[car][bogie], bogiePoses[car][bogie]);
            }
            if (frontCouplerObjects != null)
                ApplyPose(frontCouplerObjects[car], frontCouplerPoses[car]);
            if (rearCouplerObjects != null)
                ApplyPose(rearCouplerObjects[car], rearCouplerPoses[car]);
        }
        return true;
    }

    private static bool ValidateCouplerArray(
        GameObject[] values, int count, string label, out string diagnostic)
    {
        diagnostic = string.Empty;
        if (values == null) return true;
        if (values.Length != count)
        {
            diagnostic = label + "連結器の数が編成両数と一致しません。";
            return false;
        }
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] == null)
            {
                diagnostic = (i + 1) + "両目の" + label + "連結器モデルがありません。";
                return false;
            }
        }
        return true;
    }

    private static void ApplyPose(GameObject target, BveVehiclePose pose)
    {
        target.transform.position = new Vector3(
            (float)pose.Position.X, (float)pose.Position.Y, (float)pose.Position.Z);
        target.transform.rotation = Quaternion.LookRotation(
            new Vector3((float)pose.Forward.X, (float)pose.Forward.Y, (float)pose.Forward.Z),
            new Vector3((float)pose.Up.X, (float)pose.Up.Y, (float)pose.Up.Z));
    }

    private static bool IsFiniteOffset(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value) &&
            Math.Abs(value) <= 10000.0;
    }

    private static T[] CloneArray<T>(T[] values)
    {
        return values == null ? null : (T[])values.Clone();
    }

    private static T[][] CloneJagged<T>(T[][] values)
    {
        if (values == null) return null;
        var copy = new T[values.Length][];
        for (int i = 0; i < values.Length; i++)
            copy[i] = values[i] == null ? null : (T[])values[i].Clone();
        return copy;
    }

    /// <summary>Unity updates model transforms after the vehicle motion update.</summary>
    private void LateUpdate()
    {
        string ignored;
        RefreshPoses(out ignored);
    }

    private void DestroyOwnedCarObjects()
    {
        if (ownsCarObjects && carObjects != null)
            BveVehicleConsistModelFactory.DestroyRoots(carObjects);
        if (ownsCarObjects)
            BveVehicleConsistModelFactory.DestroyResources(
                ownedMeshes, ownedMaterials);
        if (ownsCarObjects)
            BveVehicleConsistModelAssetLoader.DestroyTextures(ownedTextures);
        ownedMeshes = null;
        ownedMaterials = null;
        ownedTextures = null;
        ownsCarObjects = false;
    }

    private void OnDestroy()
    {
        Clear();
    }

    public void Clear()
    {
        DestroyOwnedCarObjects();
        controller = null;
        carObjects = null;
        bogieObjects = null;
        bogieOffsetsM = null;
        frontCouplerObjects = null;
        rearCouplerObjects = null;
    }
}
