using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// Parsed subset of BveTs Vehicle Parameters 2.01.
/// All source keys are retained; typed values currently cover cab controls and
/// Dynamics, while other sections remain available for later implementation.
/// </summary>
public sealed class BveVehicleParametersDocument
{
    public string SourcePath;
    public string Header;
    public string EncodingName;
    public string FirstCar = "T";
    public bool LoadCompensating = true;
    public string CabSection;
    public string BrakeSystemSection;
    public BveAirBrakeConfiguration AirBrakeConfiguration;

    public int BrakeNotchCount = 8;
    public int PowerNotchCount = 5;
    public int HoldingSpeedNotchCount = 0;

    public double MotorcarWeightKg = 31500.0;
    public double TrailerWeightKg = 31500.0;
    public int MotorcarCount = 5;
    public int TrailerCount = 5;
    public double MotorcarInertiaFactor = 0.1;
    public double TrailerInertiaFactor = 0.05;
    public double CarLengthM = 20.0;
    /// <summary>[Door] CloseTime [s]; 0 when the pack omits it.</summary>
    public double DoorCloseTimeSeconds;
    /// <summary>
    /// [Dynamics] RunningResistanceFactor coefficients in file order;
    /// null when unauthored (running resistance is then zero, never an
    /// estimated substitute).
    /// </summary>
    public double[] RunningResistanceFactors;
    /// <summary>[Dynamics] CurveResistanceFactor; see Has flag.</summary>
    public bool HasCurveResistanceFactor;
    public double CurveResistanceFactor;
    /// <summary>
    /// [ViewPoint] X/Y/Z as authored. Parsed for diagnostics; the cab
    /// camera mapping of these coordinates is not yet determined, so
    /// they are not applied to the camera (reported as unapplied
    /// source data instead of guessing a transform).
    /// </summary>
    public bool HasViewPoint;
    public double ViewPointX;
    public double ViewPointY;
    public double ViewPointZ;

    public readonly Dictionary<string, Dictionary<string, string>> Sections =
        new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Diagnostics = new List<string>();

    public double TotalMassKg
    {
        get
        {
            return MotorcarWeightKg * MotorcarCount +
                TrailerWeightKg * TrailerCount;
        }
    }

    public bool TryCreateMotionConfig(
        out BveVehicleMotionConfig config, out string diagnostic)
    {
        config = null;
        diagnostic = string.Empty;
        double mass = TotalMassKg;
        if (!IsFinite(mass) || mass <= 0.0 || mass > 1000000000.0)
        {
            diagnostic = "Dynamics の編成総質量が不正です。";
            return false;
        }

        config = new BveVehicleMotionConfig
        {
            MassKg = mass,
            PowerNotchCount = PowerNotchCount,
            BrakeNotchCount = BrakeNotchCount,
            MotorcarCount = Math.Max(1, MotorcarCount),
            TotalCarCount = MotorcarCount + TrailerCount,
            RunningResistanceFactors = RunningResistanceFactors,
            HasCurveResistanceFactor = HasCurveResistanceFactor,
            CurveResistanceFactor = CurveResistanceFactor
        };
        diagnostic =
            "Dynamics の編成総質量・抵抗係数と Cab のノッチ数を" +
            "走行設定に反映しました。";
        return true;
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}

/// <summary>
/// Reads the documented INI-like structure of BveTs Vehicle Parameters 2.01.
/// This parser does not claim to implement every pneumatic/electrical subsystem.
/// </summary>
public static class BveVehicleParametersParser
{
    private const int MaximumTextLength = 4 * 1024 * 1024;
    private const int MaximumSections = 128;
    private const int MaximumEntries = 10000;

    private static readonly HashSet<string> KnownSections =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Cab", "OneLeverCab", "ConstantSpeedControl", "MainCircuit",
            "PowerReAdhesion", "Ecb", "Smee", "Cl", "Sap", "Er", "Bp",
            "AirSupplement", "LockoutValve", "Bc", "BcServo", "Brake",
            "BrakeReAdhesion", "Compressor", "Dynamics", "Passengers",
            "Door", "ViewPoint"
        };

    public static bool IsSupportedHeader(string header)
    {
        return string.Equals(header, "BveTs Vehicle Parameters 2.01",
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(header, "BveTs Vehicle Parameters 2.00",
                StringComparison.OrdinalIgnoreCase);
    }

    public static BveVehicleParametersDocument Parse(string sourcePath, string text)
    {
        var result = new BveVehicleParametersDocument
        {
            SourcePath = sourcePath ?? string.Empty
        };
        if (text == null)
        {
            result.Diagnostics.Add("Parameters ファイルの内容が null です。");
            return result;
        }
        if (text.Length > MaximumTextLength)
        {
            result.Diagnostics.Add("Parameters ファイルがサイズ上限を超えています。");
            return result;
        }

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        int headerLine = -1;
        string headerText = string.Empty;
        for (int i = 0; i < lines.Length; i++)
        {
            string candidate = StripComment(lines[i]).Trim().TrimStart('\uFEFF');
            if (candidate.Length == 0) continue;
            headerLine = i;
            headerText = candidate;
            break;
        }

        if (headerLine < 0)
        {
            result.Diagnostics.Add("Parameters ファイルにヘッダーがありません。");
            return result;
        }

        int colon = headerText.IndexOf(':');
        string format = (colon < 0 ? headerText :
            headerText.Substring(0, colon)).Trim().TrimEnd(',');
        if (!IsSupportedHeader(format))
        {
            result.Diagnostics.Add("未対応のParametersヘッダーです: " + headerText);
            return result;
        }
        result.Header = format;
        result.EncodingName = colon < 0 ? "utf-8" :
            headerText.Substring(colon + 1).Trim().TrimEnd(',').Trim();
        if (string.IsNullOrWhiteSpace(result.EncodingName) ||
            result.EncodingName.IndexOfAny(new[] { ' ', '\t' }) >= 0)
        {
            result.Diagnostics.Add("Parameters の文字コード指定が不正です。");
            return result;
        }

        string currentSection = string.Empty;
        int entryCount = 0;
        for (int i = headerLine + 1; i < lines.Length; i++)
        {
            string line = StripComment(lines[i]).Trim();
            if (line.Length == 0) continue;

            if (line.StartsWith("[", StringComparison.Ordinal))
            {
                if (!line.EndsWith("]", StringComparison.Ordinal) || line.Length < 3)
                {
                    result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                        " セクション名の形式が不正です。");
                    currentSection = string.Empty;
                    continue;
                }

                currentSection = line.Substring(1, line.Length - 2).Trim();
                if (currentSection.Length == 0 || currentSection.Length > 128)
                {
                    result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                        " セクション名が空、または長すぎます。");
                    currentSection = string.Empty;
                    continue;
                }
                if (!result.Sections.ContainsKey(currentSection))
                {
                    if (result.Sections.Count >= MaximumSections)
                    {
                        result.Diagnostics.Add("Parameters のセクション数が上限を超えました。");
                        break;
                    }
                    result.Sections.Add(currentSection,
                        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
                }
                if (!KnownSections.Contains(currentSection))
                    result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                        " 未対応セクションを保持しました: " + currentSection);
                continue;
            }

            int equals = line.IndexOf('=');
            if (equals <= 0)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " key=value 形式ではありません。");
                continue;
            }

            string key = line.Substring(0, equals).Trim();
            string value = line.Substring(equals + 1).Trim();
            if (key.Length == 0 || key.Length > 128 || value.Length > 4096)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 項目名または値の長さが不正です。");
                continue;
            }

            Dictionary<string, string> section;
            if (!result.Sections.TryGetValue(currentSection, out section))
            {
                section = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                result.Sections.Add(currentSection, section);
            }
            if (section.ContainsKey(key))
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 重複した項目を無視しました: [" + currentSection + "] " + key);
                continue;
            }
            if (++entryCount > MaximumEntries)
            {
                result.Diagnostics.Add("Parameters の項目数が上限を超えました。");
                break;
            }
            section.Add(key, value);
        }

        ApplyTypedValues(result);
        return result;
    }

    private static void ApplyTypedValues(BveVehicleParametersDocument result)
    {
        string firstCar = Get(result, string.Empty, "FirstCar");
        if (firstCar != null)
        {
            firstCar = firstCar.Trim().ToUpperInvariant();
            if (firstCar == "M" || firstCar == "T") result.FirstCar = firstCar;
            else result.Diagnostics.Add("FirstCar は M または T を指定してください。");
        }

        string loadCompensating = Get(result, string.Empty, "LoadCompensating");
        if (loadCompensating != null)
        {
            bool parsedLoadCompensating;
            if (TryBoolean(loadCompensating, out parsedLoadCompensating))
                result.LoadCompensating = parsedLoadCompensating;
            else
                result.Diagnostics.Add("LoadCompensating は true または false を指定してください。");
        }

        bool hasCab = result.Sections.ContainsKey("Cab");
        bool hasOneLever = result.Sections.ContainsKey("OneLeverCab");
        if (hasCab == hasOneLever)
            result.Diagnostics.Add("Cab または OneLeverCab のどちらか一方を指定してください。");
        else
        {
            result.CabSection = hasCab ? "Cab" : "OneLeverCab";
            ReadInt(result, result.CabSection, "BrakeNotchCount",
                ref result.BrakeNotchCount, 0, 64);
            ReadInt(result, result.CabSection, "PowerNotchCount",
                ref result.PowerNotchCount, 0, 64);
            ReadInt(result, result.CabSection, "HoldingSpeedNotchCount",
                ref result.HoldingSpeedNotchCount, 0, 64);
        }

        string[] brakeSections = { "Ecb", "Smee", "Cl" };
        for (int i = 0; i < brakeSections.Length; i++)
        {
            if (!result.Sections.ContainsKey(brakeSections[i])) continue;
            if (result.BrakeSystemSection != null)
                result.Diagnostics.Add("Ecb / Smee / Cl はいずれか一つだけ指定してください。");
            else result.BrakeSystemSection = brakeSections[i];
        }
        if (result.BrakeSystemSection == null)
            result.Diagnostics.Add("制動方式の Ecb / Smee / Cl が指定されていません。");

        result.AirBrakeConfiguration = BuildAirBrakeConfiguration(result);

        ReadDouble(result, "Dynamics", "MotorcarWeight",
            ref result.MotorcarWeightKg, 0.0, 1000000.0);
        ReadDouble(result, "Dynamics", "TrailerWeight",
            ref result.TrailerWeightKg, 0.0, 1000000.0);
        ReadInt(result, "Dynamics", "MotorcarCount",
            ref result.MotorcarCount, 0, 100);
        ReadInt(result, "Dynamics", "TrailerCount",
            ref result.TrailerCount, 0, 100);
        ReadDouble(result, "Dynamics", "MotorcarInertiaFactor",
            ref result.MotorcarInertiaFactor, 0.0, 100.0);
        ReadDouble(result, "Dynamics", "TrailerInertiaFactor",
            ref result.TrailerInertiaFactor, 0.0, 100.0);
        ReadDouble(result, "Dynamics", "CarLength",
            ref result.CarLengthM, 0.1, 100.0);
        ReadDouble(result, "Door", "CloseTime",
            ref result.DoorCloseTimeSeconds, 0.0, 60.0);
        result.RunningResistanceFactors = ReadDoubleList(
            result, "Dynamics", "RunningResistanceFactor");
        double[] curveFactors = ReadDoubleList(
            result, "Dynamics", "CurveResistanceFactor");
        if (curveFactors != null && curveFactors.Length > 0)
        {
            result.HasCurveResistanceFactor = true;
            result.CurveResistanceFactor = curveFactors[0];
        }
        string viewX = Get(result, "ViewPoint", "X");
        string viewY = Get(result, "ViewPoint", "Y");
        string viewZ = Get(result, "ViewPoint", "Z");
        double parsedView;
        if (viewX != null && viewY != null && viewZ != null &&
            double.TryParse(viewX, NumberStyles.Float,
                CultureInfo.InvariantCulture, out parsedView))
        {
            result.ViewPointX = parsedView;
            if (double.TryParse(viewY, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out parsedView))
            {
                result.ViewPointY = parsedView;
                if (double.TryParse(viewZ, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out parsedView))
                {
                    result.ViewPointZ = parsedView;
                    result.HasViewPoint = true;
                }
            }
        }

        if (result.MotorcarCount + result.TrailerCount <= 0)
            result.Diagnostics.Add("Dynamics の編成車両数が 0 です。");
        if (result.FirstCar == "M" && result.MotorcarCount == 0)
            result.Diagnostics.Add("FirstCar=M ですが MotorcarCount が 0 です。");
        if (result.FirstCar == "T" && result.TrailerCount == 0)
            result.Diagnostics.Add("FirstCar=T ですが TrailerCount が 0 です。");
        if (result.TotalMassKg <= 0.0 || double.IsNaN(result.TotalMassKg) ||
            double.IsInfinity(result.TotalMassKg))
            result.Diagnostics.Add("Dynamics から有効な編成総質量を計算できません。");
    }

    private static BveAirBrakeConfiguration BuildAirBrakeConfiguration(
        BveVehicleParametersDocument document)
    {
        if (document == null || document.BrakeSystemSection == null)
            return null;

        int brakeTypeCount = 0;
        if (document.Sections.ContainsKey("Ecb")) brakeTypeCount++;
        if (document.Sections.ContainsKey("Smee")) brakeTypeCount++;
        if (document.Sections.ContainsKey("Cl")) brakeTypeCount++;
        if (brakeTypeCount != 1 || document.CabSection == null)
        {
            document.Diagnostics.Add(
                "空気ブレーキ設定には Cab / OneLeverCab と Ecb / Smee / Cl をそれぞれ1つだけ指定してください。");
            return null;
        }

        bool isSmee = string.Equals(document.BrakeSystemSection, "Smee",
            StringComparison.OrdinalIgnoreCase);
        bool isAutomatic = string.Equals(document.BrakeSystemSection, "Cl",
            StringComparison.OrdinalIgnoreCase);
        bool invalidSap = document.Sections.ContainsKey("Sap") && !isSmee;
        bool invalidEr = document.Sections.ContainsKey("Er") && !isAutomatic;
        bool invalidBp = document.Sections.ContainsKey("Bp") &&
            !(isSmee || isAutomatic);
        if (invalidSap || invalidEr || invalidBp)
        {
            if (invalidSap)
                document.Diagnostics.Add("[Sap] は [Smee] 方式でのみ使用できます。");
            if (invalidEr)
                document.Diagnostics.Add("[Er] は [Cl] 方式でのみ使用できます。");
            if (invalidBp)
                document.Diagnostics.Add("[Bp] は [Smee] または [Cl] 方式でのみ使用できます。");
            return null;
        }

        int diagnosticsBeforeAirBrakeParsing = document.Diagnostics.Count;
        var config = new BveAirBrakeConfiguration
        {
            Type = string.Equals(document.BrakeSystemSection, "Smee",
                StringComparison.OrdinalIgnoreCase)
                ? BveAirBrakeType.Smee
                : (string.Equals(document.BrakeSystemSection, "Cl",
                    StringComparison.OrdinalIgnoreCase)
                    ? BveAirBrakeType.Automatic : BveAirBrakeType.Ecb),
            BrakeNotchCount = Math.Max(1, document.BrakeNotchCount)
        };

        ReadAirBrakeDouble(document, document.BrakeSystemSection,
            "MaximumPressure", ref config.MaximumPressurePa, 1.0, 2000000.0);
        ReadAirBrakeDouble(document, document.BrakeSystemSection,
            "SapBcRatio", ref config.SapBcRatio, 0.0, 5.0);
        ReadAirBrakeDouble(document, document.BrakeSystemSection,
            "SapBcOffset", ref config.SapBcOffsetPa, 0.0, 2000000.0);
        ReadAirBrakeDouble(document, document.BrakeSystemSection,
            "BpInitialPressure", ref config.BpInitialPressurePa, 1.0, 2000000.0);
        ReadAirBrakeDouble(document, document.BrakeSystemSection,
            "LeverDelay", ref config.LeverDelaySeconds, 0.0, 30.0);
        config.PressureRates = ReadAirBrakeList(
            document, document.BrakeSystemSection, "PressureRates", 0.0, 3.0);

        ReadAirBrakeDouble(document, "Sap", "ApplySpeed",
            ref config.SapApplySpeed, 0.0, 1000000.0);
        ReadAirBrakeDouble(document, "Sap", "ReleaseSpeed",
            ref config.SapReleaseSpeed, 0.0, 1000000.0);
        ReadAirBrakeDouble(document, "Sap", "VolumeRatio",
            ref config.SapVolumeRatio, 0.001, 100000.0);

        ReadAirBrakeDouble(document, "Er", "ApplySpeed",
            ref config.ErApplySpeed, 0.0, 1000000.0);
        ReadAirBrakeDouble(document, "Er", "ReleaseSpeed",
            ref config.ErReleaseSpeed, 0.0, 1000000.0);
        ReadAirBrakeDouble(document, "Er", "RapidReleaseSpeed",
            ref config.ErRapidReleaseSpeed, 0.0, 1000000.0);
        ReadAirBrakeDouble(document, "Er", "VolumeRatio",
            ref config.ErVolumeRatio, 0.001, 100000.0);

        ReadAirBrakeDouble(document, "Bp", "ApplySpeed",
            ref config.BpApplySpeed, 0.0, 1000000.0);
        ReadAirBrakeDouble(document, "Bp", "ReleaseSpeed",
            ref config.BpReleaseSpeed, 0.0, 1000000.0);
        ReadAirBrakeDouble(document, "Bp", "RapidReleaseSpeed",
            ref config.BpRapidReleaseSpeed, 0.0, 1000000.0);
        ReadAirBrakeDouble(document, "Bp", "VolumeRatio",
            ref config.BpVolumeRatio, 0.001, 100000.0);

        bool hasBc = document.Sections.ContainsKey("Bc");
        bool hasBcServo = document.Sections.ContainsKey("BcServo");
        if (hasBc && hasBcServo)
            document.Diagnostics.Add("[Bc] と [BcServo] は同時に指定できません。");
        string bcSection = hasBcServo ? "BcServo" : "Bc";
        ReadAirBrakeDouble(document, bcSection, "ApplySpeed",
            ref config.BcApplySpeed, 0.0, 1000000.0);
        ReadAirBrakeDouble(document, bcSection, "ReleaseSpeed",
            ref config.BcReleaseSpeed, 0.0, 1000000.0);
        ReadAirBrakeDouble(document, bcSection, "VolumeRatio",
            ref config.BcVolumeRatio, 0.001, 100000.0);
        ReadAirBrakeDouble(document, bcSection, "ApplyStart",
            ref config.BcApplyStartPa, 0.0, 2000000.0);
        ReadAirBrakeDouble(document, bcSection, "ApplyStop",
            ref config.BcApplyStopPa, 0.0, 2000000.0);
        ReadAirBrakeDouble(document, bcSection, "ReleaseStart",
            ref config.BcReleaseStartPa, 0.0, 2000000.0);
        ReadAirBrakeDouble(document, bcSection, "ReleaseStop",
            ref config.BcReleaseStopPa, 0.0, 2000000.0);

        ReadAirBrakeDouble(document, "Compressor", "LowerPressure",
            ref config.CompressorLowerPressurePa, 0.0, 2000000.0);
        ReadAirBrakeDouble(document, "Compressor", "UpperPressure",
            ref config.CompressorUpperPressurePa, 1.0, 2000000.0);
        ReadAirBrakeDouble(document, "Compressor", "CompressionSpeed",
            ref config.CompressorCompressionSpeedPaPerSecond, 0.001, 1000000.0);

        bool hasAirSupplement = document.Sections.ContainsKey("AirSupplement");
        bool hasLockoutValve = document.Sections.ContainsKey("LockoutValve");
        if (hasAirSupplement && hasLockoutValve)
            document.Diagnostics.Add("[AirSupplement] と [LockoutValve] は同時に指定できません。");
        if (hasAirSupplement)
            config.BlendMode = BveAirBrakeBlendMode.AirSupplement;
        else if (hasLockoutValve)
            config.BlendMode = BveAirBrakeBlendMode.LockoutValve;
        string blendSection = hasLockoutValve ? "LockoutValve" : "AirSupplement";
        if (hasAirSupplement || hasLockoutValve)
        {
            ReadAirBrakeDouble(document, blendSection, "MaximumPressure",
                ref config.BlendMaximumPressurePa, 0.0, 2000000.0);
            ReadAirBrakeDouble(document, blendSection, "InitialPressure",
                ref config.BlendInitialPressurePa, 0.0, 2000000.0);
            ReadAirBrakeDouble(document, blendSection, "RegenerationLimit",
                ref config.RegenerationLimitKph, 0.0, 1000.0);
            ReadAirBrakeDouble(document, blendSection, "ShoeFriction",
                ref config.AirSupplementShoeFriction, 0.0, 2.0);
        }

        ReadAirBrakeDouble(document, "Brake", "PistonArea",
            ref config.BrakePistonAreaM2, 0.0001, 10.0);
        double[] shoeFriction = ReadAirBrakeList(
            document, "Brake", "ShoeFriction", 0.0, 2.0);
        if (shoeFriction != null)
        {
            if (shoeFriction.Length != 3)
                document.Diagnostics.Add("[Brake] ShoeFriction は a,b,c の3値が必要です。");
            else
            {
                config.BrakeShoeFrictionA = shoeFriction[0];
                config.BrakeShoeFrictionB = shoeFriction[1];
                config.BrakeShoeFrictionC = shoeFriction[2];
            }
        }

        if (document.Diagnostics.Count > diagnosticsBeforeAirBrakeParsing)
            return null;

        string diagnostic;
        if (!config.IsValid(out diagnostic))
        {
            document.Diagnostics.Add("空気ブレーキ設定を使用できません: " + diagnostic);
            return null;
        }
        return config;
    }

    private static void ReadAirBrakeDouble(
        BveVehicleParametersDocument document, string section,
        string key, ref double target, double minimum, double maximum)
    {
        string raw = Get(document, section, key);
        if (raw == null) return;
        double parsed;
        if (!double.TryParse(raw, NumberStyles.Float,
            CultureInfo.InvariantCulture, out parsed) ||
            double.IsNaN(parsed) || double.IsInfinity(parsed) ||
            parsed < minimum || parsed > maximum)
        {
            document.Diagnostics.Add("[" + section + "] " + key +
                " の数値が範囲外、または不正です: " + raw);
            return;
        }
        target = parsed;
    }

    private static double[] ReadAirBrakeList(
        BveVehicleParametersDocument document, string section,
        string key, double minimum, double maximum)
    {
        string raw = Get(document, section, key);
        if (raw == null) return null;
        string[] parts = raw.Split(',');
        if (parts.Length == 0 || parts.Length > 66)
        {
            document.Diagnostics.Add("[" + section + "] " + key +
                " の要素数が不正です。");
            return null;
        }
        var values = new double[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            double parsed;
            if (!double.TryParse(parts[i].Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out parsed) ||
                double.IsNaN(parsed) || double.IsInfinity(parsed) ||
                parsed < minimum || parsed > maximum)
            {
                document.Diagnostics.Add("[" + section + "] " + key +
                    " の値が不正です: " + parts[i]);
                return null;
            }
            values[i] = parsed;
        }
        return values;
    }

    private static string Get(BveVehicleParametersDocument document,
        string sectionName, string key)
    {
        Dictionary<string, string> section;
        string value;
        return document.Sections.TryGetValue(sectionName, out section) &&
            section.TryGetValue(key, out value) ? value : null;
    }

    private static void ReadInt(BveVehicleParametersDocument document,
        string section, string key, ref int target, int minimum, int maximum)
    {
        string value = Get(document, section, key);
        if (value == null) return;
        int parsed;
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture,
            out parsed) || parsed < minimum || parsed > maximum)
            document.Diagnostics.Add("[" + section + "] " + key +
                " の整数値が範囲外、または不正です: " + value);
        else target = parsed;
    }

    private static double[] ReadDoubleList(
        BveVehicleParametersDocument document, string section, string key)
    {
        string raw = Get(document, section, key);
        if (raw == null)
            return null;
        string[] parts = raw.Split(',');
        var values = new List<double>();
        for (int i = 0; i < parts.Length; i++)
        {
            double value;
            if (!double.TryParse(parts[i].Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value) ||
                double.IsNaN(value) || double.IsInfinity(value))
            {
                document.Diagnostics.Add(
                    "[" + section + "] " + key + " の値が不正です: " + raw);
                return null;
            }
            values.Add(value);
        }
        return values.Count == 0 ? null : values.ToArray();
    }

    private static void ReadDouble(BveVehicleParametersDocument document,
        string section, string key, ref double target, double minimum, double maximum)
    {
        string value = Get(document, section, key);
        if (value == null) return;
        double parsed;
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture,
            out parsed) || double.IsNaN(parsed) || double.IsInfinity(parsed) ||
            parsed < minimum || parsed > maximum)
            document.Diagnostics.Add("[" + section + "] " + key +
                " の数値が範囲外、または不正です: " + value);
        else target = parsed;
    }

    private static bool TryBoolean(string value, out bool parsed)
    {
        return bool.TryParse(value.Trim(), out parsed);
    }

    private static string StripComment(string line)
    {
        if (line == null) return string.Empty;
        int hash = line.IndexOf('#');
        int semicolon = line.IndexOf(';');
        int cut = hash < 0 ? semicolon :
            (semicolon < 0 ? hash : Math.Min(hash, semicolon));
        return cut < 0 ? line : line.Substring(0, cut);
    }

    private static string Source(string path, int line)
    {
        return "[" + (string.IsNullOrEmpty(path) ? "Parameters" : path) +
            ":" + line + "]";
    }
}
