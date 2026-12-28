using System;

namespace BVE.Unity.Import
{
    /// <summary>
    /// Motor-noise gain staging from authored data only: MotorMaster
    /// table volume x MasterVolume x the WAV's own level. The previous
    /// per-vehicle makeup gain (up to +24 dB), departure floor, notch
    /// factors and coasting factors were estimates and are removed
    /// (2026-12-28 instruction), even though some vehicles will sound
    /// quieter than before.
    ///
    /// The one retained transformation is clip pre-amplification with
    /// exact volume compensation: AudioSource.volume caps at 1.0, so
    /// each clip is peak-normalized at decode time and the source
    /// volume divides by the same gain, preserving the authored
    /// balance. The scaling is linear (no limiter), so the waveform
    /// shape is unchanged; DC removal and the loop-seam crossfade
    /// remain as click repairs and are reported as retained.
    /// </summary>
    public static class BveMotorAudioGain
    {
        // Upper bound for clip pre-amplification so a near-silent
        // band's noise floor is not raised without bound; such a band
        // then plays below its table volume because
        // AudioSource.volume caps at 1.
        public const double MaximumClipGain = 8.0;

        public static double DbToLinear(double db)
        {
            return Math.Pow(10.0, db / 20.0);
        }

        public static double LinearToDb(double linear)
        {
            return linear > 0.0 ? 20.0 * Math.Log10(linear) : -120.0;
        }

        /// <summary>
        /// Prepares one decoded motor clip in place: removes the
        /// per-channel DC offset, crossfades the loop seam over a few
        /// milliseconds, then applies linear peak-normalizing
        /// pre-amplification. Returns the clip gain actually applied;
        /// the caller divides the source volume by it. RMS/peak of the
        /// original signal are reported for diagnostics.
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

            double clipGain = Math.Min(MaximumClipGain, 0.89 / peak);
            for (int i = 0; i < samples.Length; i++)
                samples[i] = (float)(samples[i] * clipGain);
            return clipGain;
        }
    }
}
