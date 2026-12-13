using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Globalization;
using BVE.Unity.Simulation;

namespace BVE.Unity.Import
{
    [Serializable]
    public sealed class BveVehicleFileReference
    {
        public string Key;
        public string DeclaredPath;
        public string ResolvedPath;
        public bool Exists;
        public bool IsWindowsPlugin;
    }

    [Serializable]
    public sealed class BveVehicleParameters
    {
        public float MotorcarWeightKg = 31500f;
        public float TrailerWeightKg = 31500f;
        public int MotorcarCount = 5;
        public int TrailerCount = 5;
        public float MotorcarInertiaFactor = 0.1f;
        public float TrailerInertiaFactor = 0.05f;
        public int PowerNotchCount = 5;
        public int BrakeNotchCount = 8;
        public float MaximumBrakePressurePa = 440000f;
        public float[] BrakePressureRates = new float[0];
        public float SapBcRatio = 0.94f;
        public float SapBcOffsetPa = 30000f;
        public float BpInitialPressurePa = 490000f;
        public float BrakeLeverDelaySeconds = 0.2f;
        public float SapApplySpeed = 500f;
        public float SapReleaseSpeed = 500f;
        public float ErApplySpeed = 500f;
        public float ErReleaseSpeed = 500f;
        public float ErRapidReleaseSpeed = 1000f;
        public float BpApplySpeed = 500f;
        public float BpReleaseSpeed = 500f;
        public float BpRapidReleaseSpeed = 1000f;
        public float BcApplySpeed = 500f;
        public float BcReleaseSpeed = 500f;
        public float BcApplyStartPa = 20000f;
        public float BcApplyStopPa;
        public float BcReleaseStartPa = 20000f;
        public float BcReleaseStopPa;
        public float SapVolumeRatio = 20f;
        public float ErVolumeRatio = 20f;
        public float BpVolumeRatio = 20f;
        public float BcVolumeRatio = 20f;
        public float CompressorLowerPressurePa = 700000f;
        public float CompressorUpperPressurePa = 800000f;
        public float CompressorCompressionSpeedPaPerSecond = 5000f;
        public float DoorCloseTimeSeconds = 5f;
        public float TotalMassKg = 315000f;
        public string BrakeSystemType = String.Empty;
    }

    [Serializable]
    public sealed class BveVehicleSoundEntry
    {
        public string Section;
        public string Key;
        public string DeclaredPath;
        public string ResolvedPath;
        public bool Exists;
    }

    [Serializable]
    public sealed class BveVehicleDocument
    {
        public string VehicleFilePath;
        public string Title;
        public string FormatHeader;
        public readonly List<BveVehicleFileReference> References =
            new List<BveVehicleFileReference>();
        public readonly Dictionary<string, Dictionary<string, string>> PerformanceSections =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, Dictionary<string, string>> ParameterSections =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        public BveVehicleParameters Parameters = new BveVehicleParameters();
        public readonly List<string> Diagnostics = new List<string>();
        public readonly List<BveVehicleSoundEntry> SoundEntries = new List<BveVehicleSoundEntry>();
        public BveVehiclePerformance FallbackPerformance = new BveVehiclePerformance();

        public BveVehicleFileReference FindReference(string key)
        {
            for (int i = 0; i < References.Count; i++)
                if (String.Equals(References[i].Key, key, StringComparison.OrdinalIgnoreCase))
                    return References[i];
            return null;
        }
    }

    /// <summary>
    /// Reads the BVE 5 Vehicle 2.00 manifest and follows its declared file references.
    /// This stage inventories and validates dependencies; it does not execute Windows ATS
    /// plug-ins or claim that panel/sound/performance semantics are fully simulated.
    /// </summary>
    public sealed class BveVehicleParser
    {
        private static readonly string[] KnownVehicleKeys =
        {
            "PerformanceCurve", "Parameters", "Panel", "Sound", "MotorNoise",
            "Ats", "Ats32", "Ats64"
        };

        // BVE 5 vehicle performance files may reference more than the basic Force
        // tables. Inventory every documented table so Android imports do not silently
        // ignore load-compensation, current, or step-parameter dependencies.
        private static readonly string[] PerformanceFileReferenceKeys =
        {
            "Force", "MaxForce", "Current", "MaxCurrent", "NoLoadCurrent", "Params"
        };

        public BveVehicleDocument Load(string vehicleFilePath)
        {
            return Load(vehicleFilePath, null);
        }

        public BveVehicleDocument Load(string vehicleFilePath, string packageRootDirectory)
        {
            var result = new BveVehicleDocument();
            string allowedRoot;
            try
            {
                allowedRoot = String.IsNullOrWhiteSpace(packageRootDirectory)
                    ? String.Empty : Path.GetFullPath(packageRootDirectory);
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add("ERROR: 路線パッケージの基準フォルダが不正です: " + ex.Message);
                return result;
            }
            if (String.IsNullOrWhiteSpace(vehicleFilePath))
            {
                result.Diagnostics.Add("ERROR: 車両ファイルのパスが指定されていません。");
                return result;
            }

            string fullPath;
            try { fullPath = Path.GetFullPath(vehicleFilePath); }
            catch (Exception ex)
            {
                result.Diagnostics.Add("ERROR: 車両ファイルのパスが不正です: " + ex.Message);
                return result;
            }

            result.VehicleFilePath = fullPath;
            if (!File.Exists(fullPath))
            {
                result.Diagnostics.Add("ERROR: 車両ファイルが見つかりません: " + fullPath);
                return result;
            }

            string[] lines;
            try { lines = ReadLines(fullPath); }
            catch (Exception ex)
            {
                result.Diagnostics.Add("ERROR: 車両ファイルを読み込めません: " + ex.Message);
                return result;
            }

            string header = FirstMeaningfulLine(lines);
            result.FormatHeader = header;
            if (String.IsNullOrEmpty(header) ||
                !header.StartsWith("BveTs Vehicle", StringComparison.OrdinalIgnoreCase))
            {
                result.Diagnostics.Add("WARNING: BveTs Vehicle ヘッダーを確認できません。旧形式または未対応形式の可能性があります。");
            }
            else if (!header.StartsWith("BveTs Vehicle 2.00", StringComparison.OrdinalIgnoreCase))
            {
                result.Diagnostics.Add("WARNING: Vehicle 2.00 以外の形式です。対応範囲を確認してください: " + header);
            }

            string root = Path.GetDirectoryName(fullPath);
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = StripComment(lines[i]).Trim();
                if (line.Length == 0 || line.StartsWith("BveTs", StringComparison.OrdinalIgnoreCase))
                    continue;

                int equals = line.IndexOf('=');
                if (equals <= 0)
                {
                    result.Diagnostics.Add("INFO: " + Path.GetFileName(fullPath) + ":" +
                        (i + 1) + " をキー=値として解釈できませんでした。");
                    continue;
                }

                string key = line.Substring(0, equals).Trim();
                string value = Unquote(line.Substring(equals + 1).Trim());
                if (key.Length == 0 || value.Length == 0) continue;
                values[key] = value;
            }

            result.Title = Path.GetFileNameWithoutExtension(fullPath);
            for (int i = 0; i < KnownVehicleKeys.Length; i++)
            {
                string key = KnownVehicleKeys[i];
                string declared;
                if (!values.TryGetValue(key, out declared)) continue;

                bool plugin = key.Equals("Ats", StringComparison.OrdinalIgnoreCase) ||
                    key.Equals("Ats32", StringComparison.OrdinalIgnoreCase) ||
                    key.Equals("Ats64", StringComparison.OrdinalIgnoreCase);
                string resolved = ResolveRelative(root, declared, allowedRoot);
                var reference = new BveVehicleFileReference
                {
                    Key = key,
                    DeclaredPath = declared,
                    ResolvedPath = resolved ?? String.Empty,
                    Exists = resolved != null && File.Exists(resolved),
                    IsWindowsPlugin = plugin
                };
                result.References.Add(reference);

                if (resolved == null)
                    result.Diagnostics.Add("WARNING: 車両参照パスが車両フォルダ外を指すため除外しました: " + key + " = " + declared);
                else if (!reference.Exists)
                    result.Diagnostics.Add("WARNING: 参照ファイルが見つかりません: " + key + " = " + declared);
                if (plugin)
                    result.Diagnostics.Add("NOTICE: " + key + " はWindows用プラグイン参照です。Androidでは直接実行せず、機能別の代替実装が必要です。");
            }

            BveVehicleFileReference performance = result.FindReference("PerformanceCurve");
            if (performance != null && performance.Exists)
                ReadPerformanceManifest(result, performance.ResolvedPath, allowedRoot);

            BveVehicleFileReference sound = result.FindReference("Sound");
            if (sound != null && sound.Exists)
                ReadSoundManifest(result, sound.ResolvedPath, allowedRoot);

            BveVehicleFileReference parameters = result.FindReference("Parameters");
            if (parameters != null && parameters.Exists)
                ReadParameterManifest(result, parameters.ResolvedPath);

            if (result.FindReference("PerformanceCurve") == null)
                result.Diagnostics.Add("WARNING: PerformanceCurve が指定されていません。仮の車両性能値での動作は実車両特性と一致しません。");

            if (result.FindReference("Parameters") == null)
                result.Diagnostics.Add("INFO: Parameters が指定されていません。車両質量・ブレーキ等は未確定です。");

            return result;
        }

        private static void ReadSoundManifest(BveVehicleDocument result, string path,
            string allowedRoot)
        {
            string[] lines;
            try { lines = ReadLines(path); }
            catch (Exception ex)
            {
                result.Diagnostics.Add("WARNING: 車両サウンド定義を読めません: " + ex.Message);
                return;
            }

            string root = Path.GetDirectoryName(path);
            string section = String.Empty;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = StripComment(lines[i]).Trim();
                if (line.Length == 0 || line.StartsWith("BveTs", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    section = line.Substring(1, line.Length - 2).Trim();
                    continue;
                }

                int equals = line.IndexOf('=');
                if (equals <= 0) continue;
                string key = line.Substring(0, equals).Trim();
                string value = Unquote(line.Substring(equals + 1).Trim());
                if (key.Length == 0 || value.Length == 0) continue;
                string extension = Path.GetExtension(value);
                if (!IsSupportedAudioExtension(extension)) continue;

                string resolved = ResolveRelative(root, value, allowedRoot);
                var entry = new BveVehicleSoundEntry
                {
                    Section = section, Key = key, DeclaredPath = value,
                    ResolvedPath = resolved ?? String.Empty,
                    Exists = resolved != null && File.Exists(resolved)
                };
                result.SoundEntries.Add(entry);
                if (resolved == null)
                    result.Diagnostics.Add("WARNING: サウンド参照が許可された車両フォルダ外のため除外しました: " + value);
                else if (!entry.Exists)
                    result.Diagnostics.Add("WARNING: サウンドファイルが見つかりません: " + value);
            }
            result.Diagnostics.Add("INFO: Sound.cfg の音声ファイル参照を " +
                result.SoundEntries.Count + " 件確認しました。再生対応は別途必要です。");
        }

        private static bool IsSupportedAudioExtension(string extension)
        {
            return String.Equals(extension, ".wav", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".ogg", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".aiff", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".aif", StringComparison.OrdinalIgnoreCase);
        }

        private static void ReadParameterManifest(BveVehicleDocument result, string path)
        {
            string[] lines;
            try { lines = ReadLines(path); }
            catch (Exception ex)
            {
                result.Diagnostics.Add("WARNING: 車両パラメーターファイルを読めません: " + ex.Message);
                return;
            }

            string section = String.Empty;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = StripComment(lines[i]).Trim();
                if (line.Length == 0 || line.StartsWith("BveTs", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    section = line.Substring(1, line.Length - 2).Trim();
                    if (!result.ParameterSections.ContainsKey(section))
                        result.ParameterSections.Add(section,
                            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
                    continue;
                }

                int equals = line.IndexOf('=');
                if (equals <= 0) continue;
                string key = line.Substring(0, equals).Trim();
                string value = Unquote(line.Substring(equals + 1).Trim());
                if (key.Length == 0 || value.Length == 0) continue;
                if (!result.ParameterSections.ContainsKey(section))
                    result.ParameterSections.Add(section,
                        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
                result.ParameterSections[section][key] = value;
            }

            var p = result.Parameters;
            p.MotorcarWeightKg = ReadFloat(result, "Dynamics", "MotorcarWeight", p.MotorcarWeightKg);
            p.TrailerWeightKg = ReadFloat(result, "Dynamics", "TrailerWeight", p.TrailerWeightKg);
            p.MotorcarCount = ReadInt(result, "Dynamics", "MotorcarCount", p.MotorcarCount);
            p.TrailerCount = ReadInt(result, "Dynamics", "TrailerCount", p.TrailerCount);
            p.MotorcarInertiaFactor = ReadFloat(result, "Dynamics", "MotorcarInertiaFactor", p.MotorcarInertiaFactor);
            p.TrailerInertiaFactor = ReadFloat(result, "Dynamics", "TrailerInertiaFactor", p.TrailerInertiaFactor);

            string cabSection = result.ParameterSections.ContainsKey("Cab") ? "Cab" :
                (result.ParameterSections.ContainsKey("OneLeverCab") ? "OneLeverCab" : String.Empty);
            if (cabSection.Length > 0)
            {
                p.PowerNotchCount = ReadInt(result, cabSection, "PowerNotchCount", p.PowerNotchCount);
                p.BrakeNotchCount = ReadInt(result, cabSection, "BrakeNotchCount", p.BrakeNotchCount);
            }

            string[] brakeTypes = { "Ecb", "Smee", "Cl" };
            string brakeSection = String.Empty;
            for (int i = 0; i < brakeTypes.Length; i++)
            {
                if (!result.ParameterSections.ContainsKey(brakeTypes[i])) continue;
                brakeSection = brakeTypes[i];
                p.BrakeSystemType = brakeSection;
                p.MaximumBrakePressurePa = ReadFloat(result, brakeSection,
                    "MaximumPressure", p.MaximumBrakePressurePa);
                p.BrakePressureRates = ReadFloatList(result, brakeSection, "PressureRates");
                p.SapBcRatio = ReadFloat(result, brakeSection, "SapBcRatio", p.SapBcRatio);
                p.SapBcOffsetPa = ReadFloat(result, brakeSection, "SapBcOffset", p.SapBcOffsetPa);
                p.BpInitialPressurePa = ReadFloat(result, brakeSection,
                    "BpInitialPressure", p.BpInitialPressurePa);
                p.BrakeLeverDelaySeconds = ReadFloat(result, brakeSection,
                    "LeverDelay", p.BrakeLeverDelaySeconds);
                break;
            }

            p.SapApplySpeed = ReadFloat(result, "Sap", "ApplySpeed", p.SapApplySpeed);
            p.SapReleaseSpeed = ReadFloat(result, "Sap", "ReleaseSpeed", p.SapReleaseSpeed);
            p.SapVolumeRatio = ReadFloat(result, "Sap", "VolumeRatio", p.SapVolumeRatio);
            p.ErApplySpeed = ReadFloat(result, "Er", "ApplySpeed", p.ErApplySpeed);
            p.ErReleaseSpeed = ReadFloat(result, "Er", "ReleaseSpeed", p.ErReleaseSpeed);
            p.ErRapidReleaseSpeed = ReadFloat(result, "Er", "RapidReleaseSpeed", p.ErRapidReleaseSpeed);
            p.ErVolumeRatio = ReadFloat(result, "Er", "VolumeRatio", p.ErVolumeRatio);
            p.BpApplySpeed = ReadFloat(result, "Bp", "ApplySpeed", p.BpApplySpeed);
            p.BpReleaseSpeed = ReadFloat(result, "Bp", "ReleaseSpeed", p.BpReleaseSpeed);
            p.BpRapidReleaseSpeed = ReadFloat(result, "Bp", "RapidReleaseSpeed", p.BpRapidReleaseSpeed);
            p.BpVolumeRatio = ReadFloat(result, "Bp", "VolumeRatio", p.BpVolumeRatio);
            string bcSection = result.ParameterSections.ContainsKey("BcServo") ? "BcServo" :
                (result.ParameterSections.ContainsKey("Bc") ? "Bc" : String.Empty);
            if (bcSection.Length > 0)
            {
                p.BcApplySpeed = ReadFloat(result, bcSection, "ApplySpeed", p.BcApplySpeed);
                p.BcReleaseSpeed = ReadFloat(result, bcSection, "ReleaseSpeed", p.BcReleaseSpeed);
                p.BcApplyStartPa = ReadFloat(result, bcSection, "ApplyStart", p.BcApplyStartPa);
                p.BcApplyStopPa = ReadFloat(result, bcSection, "ApplyStop", p.BcApplyStopPa);
                p.BcReleaseStartPa = ReadFloat(result, bcSection, "ReleaseStart", p.BcReleaseStartPa);
                p.BcReleaseStopPa = ReadFloat(result, bcSection, "ReleaseStop", p.BcReleaseStopPa);
                p.BcVolumeRatio = ReadFloat(result, bcSection, "VolumeRatio", p.BcVolumeRatio);
            }
            p.CompressorLowerPressurePa = ReadFloat(result, "Compressor",
                "LowerPressure", p.CompressorLowerPressurePa);
            p.CompressorUpperPressurePa = ReadFloat(result, "Compressor",
                "UpperPressure", p.CompressorUpperPressurePa);
            p.CompressorCompressionSpeedPaPerSecond = ReadFloat(result, "Compressor",
                "CompressionSpeed", p.CompressorCompressionSpeedPaPerSecond);

            p.DoorCloseTimeSeconds = ReadFloat(result, "Door", "CloseTime", p.DoorCloseTimeSeconds);

            // Reject implausible values before they reach the runtime physics model.
            // The limits are defensive parser bounds, not claims about BVE's full
            // vehicle-parameter specification.
            ValidatePositiveFloat(result, "Dynamics.MotorcarWeight", ref p.MotorcarWeightKg, 1000000f);
            ValidatePositiveFloat(result, "Dynamics.TrailerWeight", ref p.TrailerWeightKg, 1000000f);
            ValidateCount(result, "Dynamics.MotorcarCount", ref p.MotorcarCount, 100);
            ValidateCount(result, "Dynamics.TrailerCount", ref p.TrailerCount, 100);
            ValidateNonNegativeFloat(result, "Dynamics.MotorcarInertiaFactor", ref p.MotorcarInertiaFactor, 10f);
            ValidateNonNegativeFloat(result, "Dynamics.TrailerInertiaFactor", ref p.TrailerInertiaFactor, 10f);
            ValidateCount(result, cabSection.Length == 0 ? "Cab.PowerNotchCount" : cabSection + ".PowerNotchCount",
                ref p.PowerNotchCount, 32, 1);
            ValidateCount(result, cabSection.Length == 0 ? "Cab.BrakeNotchCount" : cabSection + ".BrakeNotchCount",
                ref p.BrakeNotchCount, 32, 1);
            ValidatePositiveFloat(result, "Brake.MaximumPressure", ref p.MaximumBrakePressurePa, 2000000f);
            ValidateNonNegativeFloat(result, "Door.CloseTime", ref p.DoorCloseTimeSeconds, 120f);
            p.SapBcRatio = ValidateParameter(result, "Brake.SapBcRatio", p.SapBcRatio, 0.94f, 0f, 2f, true);
            p.SapBcOffsetPa = ValidateParameter(result, "Brake.SapBcOffset", p.SapBcOffsetPa, 30000f, 0f, 1000000f, true);
            p.BpInitialPressurePa = ValidateParameter(result, "Brake.BpInitialPressure", p.BpInitialPressurePa, 490000f, 10000f, 2000000f, false);
            p.BrakeLeverDelaySeconds = ValidateParameter(result, "Brake.LeverDelay", p.BrakeLeverDelaySeconds, 0.2f, 0f, 10f, true);
            p.SapApplySpeed = ValidateParameter(result, "Sap.ApplySpeed", p.SapApplySpeed, 500f, 0f, 100000f, false);
            p.SapReleaseSpeed = ValidateParameter(result, "Sap.ReleaseSpeed", p.SapReleaseSpeed, 500f, 0f, 100000f, false);
            p.ErApplySpeed = ValidateParameter(result, "Er.ApplySpeed", p.ErApplySpeed, 500f, 0f, 100000f, false);
            p.ErReleaseSpeed = ValidateParameter(result, "Er.ReleaseSpeed", p.ErReleaseSpeed, 500f, 0f, 100000f, false);
            p.ErRapidReleaseSpeed = ValidateParameter(result, "Er.RapidReleaseSpeed", p.ErRapidReleaseSpeed, 1000f, 0f, 100000f, false);
            p.BpApplySpeed = ValidateParameter(result, "Bp.ApplySpeed", p.BpApplySpeed, 500f, 0f, 100000f, false);
            p.BpReleaseSpeed = ValidateParameter(result, "Bp.ReleaseSpeed", p.BpReleaseSpeed, 500f, 0f, 100000f, false);
            p.BpRapidReleaseSpeed = ValidateParameter(result, "Bp.RapidReleaseSpeed", p.BpRapidReleaseSpeed, 1000f, 0f, 100000f, false);
            p.BcApplySpeed = ValidateParameter(result, bcSection + ".ApplySpeed", p.BcApplySpeed, 500f, 0f, 100000f, false);
            p.BcReleaseSpeed = ValidateParameter(result, bcSection + ".ReleaseSpeed", p.BcReleaseSpeed, 500f, 0f, 100000f, false);
            p.BcApplyStartPa = ValidateParameter(result, bcSection + ".ApplyStart", p.BcApplyStartPa, 20000f, 0f, 2000000f, true);
            p.BcApplyStopPa = ValidateParameter(result, bcSection + ".ApplyStop", p.BcApplyStopPa, 0f, 0f, 2000000f, true);
            p.BcReleaseStartPa = ValidateParameter(result, bcSection + ".ReleaseStart", p.BcReleaseStartPa, 20000f, 0f, 2000000f, true);
            p.BcReleaseStopPa = ValidateParameter(result, bcSection + ".ReleaseStop", p.BcReleaseStopPa, 0f, 0f, 2000000f, true);
            if (p.BcApplyStopPa > p.BcApplyStartPa)
                p.BcApplyStopPa = p.BcApplyStartPa;
            if (p.BcReleaseStopPa > p.BcReleaseStartPa)
                p.BcReleaseStopPa = p.BcReleaseStartPa;
            p.SapVolumeRatio = ValidateParameter(result, "Sap.VolumeRatio", p.SapVolumeRatio, 20f, 0.1f, 10000f, false);
            p.ErVolumeRatio = ValidateParameter(result, "Er.VolumeRatio", p.ErVolumeRatio, 20f, 0.1f, 10000f, false);
            p.BpVolumeRatio = ValidateParameter(result, "Bp.VolumeRatio", p.BpVolumeRatio, 20f, 0.1f, 10000f, false);
            p.BcVolumeRatio = ValidateParameter(result, bcSection + ".VolumeRatio", p.BcVolumeRatio, 20f, 0.1f, 10000f, false);
            p.CompressorLowerPressurePa = ValidateParameter(result, "Compressor.LowerPressure", p.CompressorLowerPressurePa, 700000f, 10000f, 3000000f, false);
            p.CompressorUpperPressurePa = ValidateParameter(result, "Compressor.UpperPressure", p.CompressorUpperPressurePa, 800000f, 10000f, 3000000f, false);
            p.CompressorCompressionSpeedPaPerSecond = ValidateParameter(result, "Compressor.CompressionSpeed", p.CompressorCompressionSpeedPaPerSecond, 5000f, 0f, 1000000f, false);
            if (p.CompressorUpperPressurePa < p.CompressorLowerPressurePa)
            {
                result.Diagnostics.Add("WARNING: Compressor.UpperPressure が LowerPressure より低いため、既定の設定に戻します。");
                p.CompressorLowerPressurePa = 700000f;
                p.CompressorUpperPressurePa = 800000f;
            }

            p.TotalMassKg = p.MotorcarWeightKg * p.MotorcarCount +
                p.TrailerWeightKg * p.TrailerCount;
            if (Single.IsNaN(p.TotalMassKg) || Single.IsInfinity(p.TotalMassKg) ||
                p.TotalMassKg <= 0f)
            {
                result.Diagnostics.Add("WARNING: 編成質量を正常に計算できないため、既定の質量を使用します。");
                p.MotorcarWeightKg = 31500f;
                p.TrailerWeightKg = 31500f;
                p.MotorcarCount = 5;
                p.TrailerCount = 5;
                p.TotalMassKg = 315000f;
            }

            // These values are the documented vehicle-level mass and handle counts. Force,
            // pressure dynamics and rotating-mass effects are still not fully simulated.
            result.FallbackPerformance.MassKg = Math.Max(1f, p.TotalMassKg);
            // BVE Dynamics inertia factors model the additional rotational inertia
            // of powered and unpowered vehicles. Keep physical mass separate so
            // grade force remains based on actual weight.
            double effectiveInertialMass =
                (double)p.MotorcarWeightKg * p.MotorcarCount *
                    (1.0 + p.MotorcarInertiaFactor) +
                (double)p.TrailerWeightKg * p.TrailerCount *
                    (1.0 + p.TrailerInertiaFactor);
            if (Double.IsNaN(effectiveInertialMass) ||
                Double.IsInfinity(effectiveInertialMass) ||
                effectiveInertialMass < p.TotalMassKg ||
                effectiveInertialMass > 200000000.0)
            {
                result.Diagnostics.Add("WARNING: 回転慣性を含む有効質量を計算できないため、実質量を使用します。");
                effectiveInertialMass = p.TotalMassKg;
            }
            result.FallbackPerformance.EffectiveInertialMassKg =
                (float)Math.Max(1.0, effectiveInertialMass);
            result.FallbackPerformance.PowerNotches = Math.Max(1, p.PowerNotchCount);
            result.FallbackPerformance.BrakeNotches = Math.Max(1, p.BrakeNotchCount);
            // Preserve zero powered cars for trailer-only consists; the dynamics
            // engine must not invent a motor car when the parsed count is zero.
            result.FallbackPerformance.MotorcarCount = Math.Max(0, Math.Min(100, p.MotorcarCount));
            // Pass the selected BVE brake system and its pressure/valve settings into
            // the pneumatic runtime. The current implementation is a first-pass model.
            result.FallbackPerformance.BrakeSystemType = p.BrakeSystemType;
            result.FallbackPerformance.MaximumBrakePressurePa = p.MaximumBrakePressurePa;
            result.FallbackPerformance.BrakePressureRates = p.BrakePressureRates;
            result.FallbackPerformance.SapBcRatio = p.SapBcRatio;
            result.FallbackPerformance.SapBcOffsetPa = p.SapBcOffsetPa;
            result.FallbackPerformance.BpInitialPressurePa = p.BpInitialPressurePa;
            result.FallbackPerformance.BrakeLeverDelaySeconds = p.BrakeLeverDelaySeconds;
            result.FallbackPerformance.SapApplySpeed = p.SapApplySpeed;
            result.FallbackPerformance.SapReleaseSpeed = p.SapReleaseSpeed;
            result.FallbackPerformance.ErApplySpeed = p.ErApplySpeed;
            result.FallbackPerformance.ErReleaseSpeed = p.ErReleaseSpeed;
            result.FallbackPerformance.ErRapidReleaseSpeed = p.ErRapidReleaseSpeed;
            result.FallbackPerformance.BpApplySpeed = p.BpApplySpeed;
            result.FallbackPerformance.BpReleaseSpeed = p.BpReleaseSpeed;
            result.FallbackPerformance.BpRapidReleaseSpeed = p.BpRapidReleaseSpeed;
            result.FallbackPerformance.BcApplySpeed = p.BcApplySpeed;
            result.FallbackPerformance.BcReleaseSpeed = p.BcReleaseSpeed;
            result.FallbackPerformance.BcApplyStartPa = p.BcApplyStartPa;
            result.FallbackPerformance.BcApplyStopPa = p.BcApplyStopPa;
            result.FallbackPerformance.BcReleaseStartPa = p.BcReleaseStartPa;
            result.FallbackPerformance.BcReleaseStopPa = p.BcReleaseStopPa;
            result.FallbackPerformance.SapVolumeRatio = p.SapVolumeRatio;
            result.FallbackPerformance.ErVolumeRatio = p.ErVolumeRatio;
            result.FallbackPerformance.BpVolumeRatio = p.BpVolumeRatio;
            result.FallbackPerformance.BcVolumeRatio = p.BcVolumeRatio;
            result.FallbackPerformance.CompressorLowerPressurePa = p.CompressorLowerPressurePa;
            result.FallbackPerformance.CompressorUpperPressurePa = p.CompressorUpperPressurePa;
            result.FallbackPerformance.CompressorCompressionSpeedPaPerSecond =
                p.CompressorCompressionSpeedPaPerSecond;
            // Carry the parsed door-close duration into the train runtime so
            // closing and traction interlocking use the selected vehicle's data.
            result.FallbackPerformance.DoorCloseTimeSeconds = p.DoorCloseTimeSeconds;
            result.Diagnostics.Add("INFO: ドア閉時間=" +
                p.DoorCloseTimeSeconds.ToString("0.###", CultureInfo.InvariantCulture) + " 秒。");
            result.Diagnostics.Add("INFO: ブレーキ方式=" +
                (String.IsNullOrEmpty(p.BrakeSystemType) ? "未指定" : p.BrakeSystemType) +
                " / 最大圧力設定値=" +
                p.MaximumBrakePressurePa.ToString("0", CultureInfo.InvariantCulture) + " Pa。");
            result.Diagnostics.Add("INFO: 空気ブレーキ設定: PressureRates=" +
                (p.BrakePressureRates == null || p.BrakePressureRates.Length == 0
                    ? "均等段階（既定）" : p.BrakePressureRates.Length + " 段階") +
                " / BP初期圧=" +
                p.BpInitialPressurePa.ToString("0", CultureInfo.InvariantCulture) +
                " Pa / SAP-BC比=" +
                p.SapBcRatio.ToString("0.###", CultureInfo.InvariantCulture) +
                " / MR圧縮=" +
                p.CompressorLowerPressurePa.ToString("0", CultureInfo.InvariantCulture) + "-" +
                p.CompressorUpperPressurePa.ToString("0", CultureInfo.InvariantCulture) + " Pa。");
            result.Diagnostics.Add("INFO: 車両パラメーターを読み込みました。編成質量=" +
                p.TotalMassKg.ToString("0", CultureInfo.InvariantCulture) + " kg / 力行=" +
                p.PowerNotchCount + " 段 / 常用ブレーキ=" + p.BrakeNotchCount + " 段。");
        }

        private static void ValidatePositiveFloat(BveVehicleDocument result, string key,
            ref float value, float maximum)
        {
            if (Single.IsNaN(value) || Single.IsInfinity(value) || value <= 0f || value > maximum)
            {
                result.Diagnostics.Add("WARNING: " + key + " の値が範囲外のため既定値を使用します。");
                if (key == "Dynamics.MotorcarWeight") value = 31500f;
                else if (key == "Dynamics.TrailerWeight") value = 31500f;
                else if (key == "Brake.MaximumPressure") value = 440000f;
            }
        }

        private static void ValidateNonNegativeFloat(BveVehicleDocument result, string key,
            ref float value, float maximum)
        {
            if (Single.IsNaN(value) || Single.IsInfinity(value) || value < 0f || value > maximum)
            {
                result.Diagnostics.Add("WARNING: " + key + " の値が範囲外のため既定値を使用します。");
                if (key == "Dynamics.MotorcarInertiaFactor") value = 0.1f;
                else if (key == "Dynamics.TrailerInertiaFactor") value = 0.05f;
                else if (key == "Door.CloseTime") value = 5f;
            }
        }

        private static void ValidateCount(BveVehicleDocument result, string key,
            ref int value, int maximum, int minimum = 0)
        {
            if (value < minimum || value > maximum)
            {
                result.Diagnostics.Add("WARNING: " + key + " の値が範囲外のため既定値を使用します。");
                if (key == "Dynamics.MotorcarCount") value = 5;
                else if (key == "Dynamics.TrailerCount") value = 5;
                else if (key.EndsWith("PowerNotchCount", StringComparison.Ordinal)) value = 5;
                else if (key.EndsWith("BrakeNotchCount", StringComparison.Ordinal)) value = 8;
            }
        }

        private static float[] ReadFloatList(BveVehicleDocument result,
            string section, string key)
        {
            Dictionary<string, string> values;
            string raw;
            if (!result.ParameterSections.TryGetValue(section, out values) ||
                !values.TryGetValue(key, out raw) || String.IsNullOrWhiteSpace(raw))
                return new float[0];

            string[] parts = raw.Split(',');
            var parsed = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                float value;
                if (!Single.TryParse(Unquote(parts[i]), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value) ||
                    Single.IsNaN(value) || Single.IsInfinity(value) || value < 0f || value > 1.5f)
                {
                    result.Diagnostics.Add("WARNING: " + section + "." + key +
                        " に不正な値があるため、均等な段階値を使用します。");
                    return new float[0];
                }
                parsed[i] = value;
            }
            return parsed;
        }

        private static float ValidateParameter(BveVehicleDocument result, string key,
            float value, float fallback, float minimum, float maximum, bool allowZero)
        {
            bool invalid = Single.IsNaN(value) || Single.IsInfinity(value) ||
                value > maximum || value < minimum || (!allowZero && value <= 0f);
            if (!invalid) return value;
            result.Diagnostics.Add("WARNING: " + key + " の値が範囲外のため既定値を使用します。");
            return fallback;
        }

        private static float ReadFloat(BveVehicleDocument result, string section, string key, float fallback)
        {
            Dictionary<string, string> values;
            string raw;
            float parsed;
            if (result.ParameterSections.TryGetValue(section, out values) &&
                values.TryGetValue(key, out raw) &&
                Single.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) &&
                !Single.IsNaN(parsed) && !Single.IsInfinity(parsed))
                return parsed;
            return fallback;
        }

        private static int ReadInt(BveVehicleDocument result, string section, string key, int fallback)
        {
            Dictionary<string, string> values;
            string raw;
            int parsed;
            if (result.ParameterSections.TryGetValue(section, out values) &&
                values.TryGetValue(key, out raw) &&
                Int32.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                return parsed;
            return fallback;
        }

        private static void ReadPerformanceManifest(BveVehicleDocument result, string path, string allowedRoot)
        {
            string[] lines;
            try { lines = ReadLines(path); }
            catch (Exception ex)
            {
                result.Diagnostics.Add("WARNING: 車両性能ファイルを読めません: " + ex.Message);
                return;
            }

            string section = String.Empty;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = StripComment(lines[i]).Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    section = line.Substring(1, line.Length - 2).Trim();
                    if (!result.PerformanceSections.ContainsKey(section))
                        result.PerformanceSections.Add(section,
                            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
                    continue;
                }

                int equals = line.IndexOf('=');
                if (equals <= 0 || section.Length == 0) continue;
                string key = line.Substring(0, equals).Trim();
                string value = Unquote(line.Substring(equals + 1).Trim());
                if (key.Length == 0 || value.Length == 0) continue;
                result.PerformanceSections[section][key] = value;

                // Performance sections also contain numeric tuning values such as
                // jerk limits and control speeds. File references are resolved in a
                // dedicated pass after all sections have been collected.
            }

            ReadPerformanceFileReferences(result, path, allowedRoot);

            BveVehiclePerformanceCurve powerCurve = ReadForceTable(result, path, "Power", allowedRoot);
            if (powerCurve != null)
            {
                result.FallbackPerformance.TractiveForceCurve = powerCurve;
                result.Diagnostics.Add("INFO: 力行引張力テーブルを読み込みました（速度補間・" +
                    powerCurve.ValuesByCurve.Length + " 本の特性曲線）。");
            }

            BveVehiclePerformanceCurve brakeCurve = ReadForceTable(result, path, "Brake", allowedRoot);
            if (brakeCurve != null)
            {
                result.FallbackPerformance.ElectricBrakeForceCurve = brakeCurve;
                result.Diagnostics.Add("INFO: 電気ブレーキ引張力テーブルを読み込みました（速度補間・" +
                    brakeCurve.ValuesByCurve.Length + " 本の特性曲線）。");
            }

            if (!result.PerformanceSections.ContainsKey("Power"))
                result.Diagnostics.Add("WARNING: 性能ファイルに [Power] セクションがありません。");
            if (!result.PerformanceSections.ContainsKey("Brake"))
                result.Diagnostics.Add("INFO: 性能ファイルに [Brake] セクションがありません。");
        }


        private static void ReadPerformanceFileReferences(
            BveVehicleDocument result, string performanceFile, string allowedRoot)
        {
            string[] sections = { "Power", "Brake" };
            string root = Path.GetDirectoryName(performanceFile);
            int referenceCount = 0;
            for (int sectionIndex = 0; sectionIndex < sections.Length; sectionIndex++)
            {
                Dictionary<string, string> values;
                if (!result.PerformanceSections.TryGetValue(sections[sectionIndex], out values))
                    continue;

                for (int keyIndex = 0; keyIndex < PerformanceFileReferenceKeys.Length; keyIndex++)
                {
                    string key = PerformanceFileReferenceKeys[keyIndex];
                    string declaredPath;
                    if (!values.TryGetValue(key, out declaredPath) ||
                        String.IsNullOrWhiteSpace(declaredPath))
                        continue;

                    string resolved = ResolveRelative(root, declaredPath, allowedRoot);
                    var reference = new BveVehicleFileReference
                    {
                        Key = sections[sectionIndex] + "." + key,
                        DeclaredPath = declaredPath,
                        ResolvedPath = resolved ?? String.Empty,
                        Exists = resolved != null && File.Exists(resolved),
                        IsWindowsPlugin = false
                    };
                    result.References.Add(reference);
                    referenceCount++;

                    if (resolved == null)
                    {
                        result.Diagnostics.Add("WARNING: 車両性能テーブル参照が許可された車両フォルダ外のため除外しました: [" +
                            sections[sectionIndex] + "] " + key + " = " + declaredPath);
                    }
                    else if (!reference.Exists)
                    {
                        result.Diagnostics.Add("WARNING: 車両性能テーブル参照が見つかりません: [" +
                            sections[sectionIndex] + "] " + key + " = " + declaredPath);
                    }
                }
            }

            result.Diagnostics.Add("INFO: BVE車両性能ファイルのテーブル参照を " +
                referenceCount + " 件確認しました（Force以外のテーブルは依存関係の確認段階です）。");
        }

        private static BveVehiclePerformanceCurve ReadForceTable(
            BveVehicleDocument result, string performanceFile, string sectionName, string allowedRoot)
        {
            Dictionary<string, string> section;
            string declaredPath;
            if (!result.PerformanceSections.TryGetValue(sectionName, out section) ||
                !section.TryGetValue("Force", out declaredPath)) return null;

            string tablePath = ResolveRelative(Path.GetDirectoryName(performanceFile), declaredPath, allowedRoot);
            if (tablePath == null || !File.Exists(tablePath)) return null;

            string[] lines;
            try { lines = ReadLines(tablePath); }
            catch (Exception ex)
            {
                result.Diagnostics.Add("WARNING: " + sectionName + " Force テーブルを読み込めません: " + ex.Message);
                return null;
            }

            var speeds = new List<float>();
            var columns = new List<List<float>>();
            bool headerSeen = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i] ?? String.Empty;
                int comment = line.IndexOf('#');
                if (comment >= 0) line = line.Substring(0, comment);
                line = line.Trim();
                if (line.Length == 0) continue;
                if (!headerSeen)
                {
                    headerSeen = true;
                    if (!line.StartsWith("BveTs Vehicle Performance Table", StringComparison.OrdinalIgnoreCase))
                    {
                        result.Diagnostics.Add("WARNING: 性能テーブルのヘッダーが不正です: " + tablePath);
                        return null;
                    }
                    continue;
                }

                // Keep malformed or unexpectedly huge third-party tables from consuming
                // excessive memory on Android. These are parser safety limits, not BVE
                // format limits; ordinary vehicle tables are far smaller.
                if (line.Length > 16384)
                {
                    result.Diagnostics.Add("WARNING: 性能テーブル " + (i + 1) + " 行目が長すぎます: " + tablePath);
                    return null;
                }
                if (speeds.Count >= 10000)
                {
                    result.Diagnostics.Add("WARNING: 性能テーブルのデータ行数が上限（10000行）を超えています: " + tablePath);
                    return null;
                }

                string[] cells = line.Split(',');
                if (cells.Length < 2)
                {
                    result.Diagnostics.Add("WARNING: 性能テーブル " + (i + 1) + " 行目の列数が不足しています。");
                    return null;
                }
                if (columns.Count == 0 && cells.Length - 1 > 32)
                {
                    result.Diagnostics.Add("WARNING: 性能テーブルの特性曲線数が上限（32本）を超えています: " + tablePath);
                    return null;
                }
                float speed;
                if (!Single.TryParse(cells[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out speed) ||
                    Single.IsNaN(speed) || Single.IsInfinity(speed) || speed < 0f ||
                    (speeds.Count > 0 && speed <= speeds[speeds.Count - 1]))
                {
                    result.Diagnostics.Add("WARNING: 性能テーブルの速度は0以上の昇順数値である必要があります: " + tablePath);
                    return null;
                }
                if (columns.Count == 0)
                    for (int c = 1; c < cells.Length; c++) columns.Add(new List<float>());
                if (cells.Length != columns.Count + 1)
                {
                    result.Diagnostics.Add("WARNING: 性能テーブルの列数が行ごとに一致しません: " + tablePath);
                    return null;
                }
                for (int c = 1; c < cells.Length; c++)
                {
                    float value;
                    if (!Single.TryParse(cells[c].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                        Single.IsNaN(value) || Single.IsInfinity(value) || value < 0f)
                    {
                        result.Diagnostics.Add("WARNING: 性能テーブルに不正な引張力があります: " + tablePath + ":" + (i + 1));
                        return null;
                    }
                    columns[c - 1].Add(value);
                }
                speeds.Add(speed);
            }

            if (speeds.Count < 2 || columns.Count == 0)
            {
                result.Diagnostics.Add("WARNING: 性能テーブルに有効なデータ行が2行以上ありません: " + tablePath);
                return null;
            }
            var valuesByCurve = new float[columns.Count][];
            for (int c = 0; c < columns.Count; c++) valuesByCurve[c] = columns[c].ToArray();
            return new BveVehiclePerformanceCurve(speeds.ToArray(), valuesByCurve);
        }

        private static string ResolveRelative(string baseDirectory, string relative, string allowedRoot)
        {
            try
            {
                if (String.IsNullOrWhiteSpace(baseDirectory) || String.IsNullOrWhiteSpace(relative))
                    return null;
                string normalized = relative.Replace('\\', Path.DirectorySeparatorChar)
                    .Replace('/', Path.DirectorySeparatorChar);
                if (Path.IsPathRooted(normalized)) return null;
                string resolved = Path.GetFullPath(Path.Combine(baseDirectory, normalized));
                if (!String.IsNullOrEmpty(allowedRoot))
                {
                    string root = Path.GetFullPath(allowedRoot).TrimEnd(
                        Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    string prefix = root + Path.DirectorySeparatorChar;
                    bool sameRoot = String.Equals(resolved, root, StringComparison.OrdinalIgnoreCase);
                    bool insideRoot = resolved.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
                    if (!sameRoot && !insideRoot) return null;
                }
                return resolved;
            }
            catch { return null; }
        }

        private static string[] ReadLines(string path)
        {
            return BveTextEncoding.ReadAllLines(path);
        }

        private static string FirstMeaningfulLine(string[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                string line = StripComment(lines[i]).Trim();
                if (line.Length > 0) return line;
            }
            return String.Empty;
        }

        private static string StripComment(string line)
        {
            if (line == null) return String.Empty;
            bool quoted = false;
            char quote = '\0';
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quoted)
                {
                    if (c == quote) quoted = false;
                }
                else if (c == '"' || c == '\'')
                {
                    quoted = true;
                    quote = c;
                }
                else if (c == '#' || c == ';')
                    return line.Substring(0, i);
            }
            return line;
        }

        private static string Unquote(string value)
        {
            if (value == null) return String.Empty;
            value = value.Trim();
            if (value.Length >= 2 &&
                ((value[0] == '"' && value[value.Length - 1] == '"') ||
                 (value[0] == '\'' && value[value.Length - 1] == '\'')))
                return value.Substring(1, value.Length - 2).Trim();
            return value;
        }
    }
}
