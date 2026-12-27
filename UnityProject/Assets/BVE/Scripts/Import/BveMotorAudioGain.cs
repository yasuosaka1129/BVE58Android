using System;
using System.Collections.Generic;

namespace BVE.Unity.Import
{
    /// <summary>
    /// Gain staging for MotorMaster motor noise. The authored tables
    /// alone are far too quiet against this app's rolling noise:
    /// measured on the Hankyu pack (full power notch, table volume x
    /// MasterVolume x WAV RMS) the summed motor level is about
    /// -66..-34 dBFS for the 1000系, -44..-24 for the 9000系,
    /// -43..-23 for the 9300系 and -36..-28 for the 7300系, while
    /// the [Run] loop sits near -40 dBFS at 10 km/h and -26 dBFS
    /// above 60 km/h. A fixed makeup gain cannot fix every vehicle
    /// (the 1000系 needs roughly +20 dB more than the 9000系), so
    /// the makeup is derived per vehicle from the decoded band
    /// RMS/peak levels and the power table, aiming at a target
    /// motor level curve. AudioSource.volume caps at 1.0, so each
    /// motor clip is also pre-amplified at decode time by just
    /// enough to peak-normalize it (soft-knee limited); the source
    /// volume then divides by that clip gain, which preserves the
    /// authored balance between bands while leaving headroom for
    /// table volumes above 1 and positive MasterVolume values.
    /// </summary>
    public static class BveMotorAudioGain
    {
        // Provisional makeup before enough bands have decoded to
        // measure the vehicle (bands decode lowest-index first, so
        // this only covers the first moments after loading starts).
        public const double ProvisionalMakeupDb = 10.0;
        public const double MinimumMakeupDb = 0.0;
        // 24 dB: at 26 dB the 1000系 (the quietest vehicle)
        // reaches -15 dBFS summed RMS at 100 km/h, where its fan
        // band alone peaks near full scale.
        public const double MaximumMakeupDb = 24.0;
        // Predicted summed RMS may not exceed this at any reference
        // speed, however quiet the low-speed bands are.
        public const double MaximumPredictedRmsDb = -19.0;
        // Predicted peak (root-sum-square of band peaks) may not
        // exceed this; the decode-time soft knee absorbs the rest.
        public const double MaximumPredictedPeakDb = -1.0;
        // Clip pre-amplification limits. The upper limit keeps a
        // near-silent band's noise floor from being raised without
        // bound; such a band then simply plays below its table
        // volume because AudioSource.volume caps at 1.
        public const double MinimumClipGain = 0.5;
        public const double MaximumClipGain = 8.0;
        // Soft-knee limiter: linear below the knee, asymptotically
        // approaching the ceiling above it.
        public const double LimiterKnee = 0.7;
        public const double LimiterCeiling = 1.0;

        // Reference speeds and the target summed motor RMS there
        // (full power notch). The curve keeps the motor clearly
        // above the rolling noise at departure, where the VVVF /
        // chopper sound is the dominant cue, and roughly level
        // with it at speed.
        private static readonly double[] ReferenceSpeedsKmh =
            { 5.0, 10.0, 20.0, 40.0, 60.0, 80.0 };
        private static readonly double[] TargetRmsDb =
            { -36.0, -33.0, -30.0, -27.0, -25.0, -24.0 };

        public static double DbToLinear(double db)
        {
            return Math.Pow(10.0, db / 20.0);
        }

        public static double LinearToDb(double linear)
        {
            return linear > 0.0 ? 20.0 * Math.Log10(linear) : -120.0;
        }

        /// <summary>
        /// Makeup gain [dB] for one vehicle, from its power volume
        /// table and the measured RMS/peak [dBFS] of its decoded
        /// bands. MasterVolume is applied in full inside the
        /// prediction, so a vehicle authored quiet (1000系
        /// MasterVolume -15 dB) receives correspondingly more
        /// makeup and one authored hot (6000系 +5.5 dB, which the
        /// previous half-and-clamp handling discarded) less.
        /// Returns the provisional gain when nothing measurable has
        /// decoded yet.
        /// </summary>
        public static double ComputeMakeupDb(
            BveMotorNoiseTables tables,
            IDictionary<int, double> bandRmsDb,
            IDictionary<int, double> bandPeakDb)
        {
            if (tables == null || !tables.HasPowerTable ||
                bandRmsDb == null || bandRmsDb.Count == 0)
                return ProvisionalMakeupDb;
            double masterDb = tables.HasMasterVolume
                ? Math.Max(-30.0, Math.Min(12.0, tables.MasterVolumeDb))
                : 0.0;
            var differences = new List<double>();
            double peakHeadroomDb = double.PositiveInfinity;
            double rmsHeadroomDb = double.PositiveInfinity;
            for (int s = 0; s < ReferenceSpeedsKmh.Length; s++)
            {
                double speed = ReferenceSpeedsKmh[s];
                double rmsPower = 0.0;
                double peakPower = 0.0;
                foreach (KeyValuePair<int, double> band in bandRmsDb)
                {
                    double tableVolume;
                    if (!tables.PowerVolume.TryEvaluate(
                            band.Key, speed, false, out tableVolume) ||
                        tableVolume <= 0.0)
                        continue;
                    double gainDb = masterDb +
                        LinearToDb(tableVolume);
                    rmsPower += Math.Pow(
                        DbToLinear(band.Value + gainDb), 2.0);
                    double peakDb;
                    if (bandPeakDb != null &&
                        bandPeakDb.TryGetValue(band.Key, out peakDb))
                        peakPower += Math.Pow(
                            DbToLinear(peakDb + gainDb), 2.0);
                }
                if (rmsPower <= 0.0)
                    continue;
                double predictedRmsDb = 10.0 * Math.Log10(rmsPower);
                // A reference speed the table leaves essentially
                // silent (authored gaps) must not drag the median.
                if (predictedRmsDb < -75.0)
                    continue;
                differences.Add(TargetRmsDb[s] - predictedRmsDb);
                rmsHeadroomDb = Math.Min(rmsHeadroomDb,
                    MaximumPredictedRmsDb - predictedRmsDb);
                if (peakPower > 0.0)
                    peakHeadroomDb = Math.Min(peakHeadroomDb,
                        MaximumPredictedPeakDb -
                            10.0 * Math.Log10(peakPower));
            }
            if (differences.Count == 0)
                return ProvisionalMakeupDb;
            differences.Sort();
            int middle = differences.Count / 2;
            double makeupDb = differences.Count % 2 == 1
                ? differences[middle]
                : 0.5 * (differences[middle - 1] +
                    differences[middle]);
            makeupDb = Math.Min(makeupDb, rmsHeadroomDb);
            makeupDb = Math.Min(makeupDb, peakHeadroomDb);
            return Math.Max(MinimumMakeupDb,
                Math.Min(MaximumMakeupDb, makeupDb));
        }

        /// <summary>
        /// Notch-to-volume factor. MotorMaster scales volume with
        /// motor current (CurrentVolumeChenge); without a current
        /// model this approximates it: even notch 1 excites the
        /// motor audibly, and the factor saturates at full notch
        /// instead of growing without bound.
        /// </summary>
        public static double PowerNotchFactor(int powerNotch)
        {
            if (powerNotch <= 0) return 0.0;
            return Math.Min(1.0, 0.55 + 0.09 * powerNotch);
        }

        /// <summary>
        /// Electric-brake factor, faded out as the train stops:
        /// regenerative/rheostatic braking cannot hold at a
        /// standstill, so a stopped train with the brake applied
        /// must not hum. Full from 4 km/h up.
        /// </summary>
        public static double BrakeNotchFactor(int brakeNotch,
            double speedKmh)
        {
            if (brakeNotch <= 0 || speedKmh <= 0.0) return 0.0;
            double speedFade = Math.Min(1.0, speedKmh / 4.0);
            return Math.Min(1.0, 0.55 + 0.07 * brakeNotch) *
                speedFade;
        }

        /// <summary>
        /// Prepares one decoded motor clip in place: removes the
        /// per-channel DC offset (the 9000系 fan loop carries
        /// -0.019 DC, which thumps at every loop repeat), crossfades
        /// the loop seam over a few milliseconds, then applies the
        /// peak-normalizing pre-amplification through the soft-knee
        /// limiter. Returns the clip gain actually applied; the
        /// caller divides the source volume by it. RMS/peak of the
        /// original signal are reported for makeup computation.
        /// </summary>
        public static double PrepareMotorSamples(float[] samples,
            int channels, int sampleRate,
            out double rmsDb, out double peakDb)
        {
            rmsDb = -120.0;
            peakDb = -120.0;
            if (samples == null || samples.Length == 0 ||
                channels <= 0)
                return 1.0;
            int frames = samples.Length / channels;
            if (frames <= 0)
                return 1.0;

            // DC removal per channel.
            for (int channel = 0; channel < channels; channel++)
            {
                double sum = 0.0;
                for (int frame = 0; frame < frames; frame++)
                    sum += samples[frame * channels + channel];
                float mean = (float)(sum / frames);
                if (mean != 0f)
                    for (int frame = 0; frame < frames; frame++)
                        samples[frame * channels + channel] -= mean;
            }

            // Loop-seam crossfade: blend the first few milliseconds
            // with the corresponding tail samples so the wrap from
            // the last frame to the first is continuous. Authored
            // loops are already close; this only removes the
            // remaining step (up to 0.038 on the 9000系 fan).
            if (sampleRate > 0 && frames > 64)
            {
                int fade = Math.Min(frames / 4,
                    Math.Max(16, sampleRate * 3 / 1000));
                for (int channel = 0; channel < channels; channel++)
                {
                    for (int i = 0; i < fade; i++)
                    {
                        double t = (double)i / fade;
                        int head = i * channels + channel;
                        int tail = (frames - fade + i) * channels +
                            channel;
                        samples[head] = (float)(
                            samples[head] * t +
                            samples[tail] * (1.0 - t));
                    }
                }
            }

            double power = 0.0;
            double peak = 0.0;
            for (int i = 0; i < samples.Length; i++)
            {
                double value = samples[i];
                power += value * value;
                double magnitude = Math.Abs(value);
                if (magnitude > peak) peak = magnitude;
            }
            rmsDb = LinearToDb(Math.Sqrt(power / samples.Length));
            peakDb = LinearToDb(peak);
            if (peak <= 0.0)
                return 1.0;

            double clipGain = Math.Max(MinimumClipGain,
                Math.Min(MaximumClipGain, 0.89 / peak));
            for (int i = 0; i < samples.Length; i++)
                samples[i] = (float)SoftLimit(
                    samples[i] * clipGain);
            return clipGain;
        }

        /// <summary>
        /// Soft-knee limiter: identity below the knee, smoothly
        /// saturating at the ceiling above it, so pre-amplified
        /// peaks round off instead of clipping flat.
        /// </summary>
        public static double SoftLimit(double value)
        {
            double magnitude = Math.Abs(value);
            if (magnitude <= LimiterKnee)
                return value;
            double excess = magnitude - LimiterKnee;
            double range = LimiterCeiling - LimiterKnee;
            double limited = LimiterKnee +
                range * Math.Tanh(excess / range);
            return value < 0.0 ? -limited : limited;
        }
    }
}
