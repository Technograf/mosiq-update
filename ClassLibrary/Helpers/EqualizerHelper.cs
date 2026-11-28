using System;
using System.Globalization;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace ClassLibrary.Helpers
{
    /// <summary>
    /// Управляет эквалайзером фонового плеера.
    /// Параметры (10 полос, дБ) сохраняются в настройках приложения,
    /// поэтому применяются к каждому новому источнику воспроизведения,
    /// включая потоковое воспроизведение (Google Drive / Music Assistant).
    /// </summary>
    public static class EqualizerHelper
    {
        public const int BandsCount = 10;

        /// <summary>Центральные частоты полос, Гц.</summary>
        public static readonly double[] Frequencies =
        {
            31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000
        };

        public static event EventHandler ParametersChanged;

        public static bool IsEnabled
        {
            get { return ApplicationSettings.EqualizerEnabled; }
            set
            {
                ApplicationSettings.EqualizerEnabled = value;
                ApplyToCurrentPlayer();
                ParametersChanged?.Invoke(null, EventArgs.Empty);
            }
        }

        /// <summary>Общее усиление, дБ (-12..+12).</summary>
        public static double MasterGain
        {
            get { return ApplicationSettings.EqualizerMasterGain; }
            set
            {
                double clamped = Math.Max(-12, Math.Min(12, value));
                ApplicationSettings.EqualizerMasterGain = clamped;
                ApplyToCurrentPlayer();
                ParametersChanged?.Invoke(null, EventArgs.Empty);
            }
        }

        /// <summary>Усиление полосы, дБ (-12..+12).</summary>
        public static double GetBandGain(int band)
        {
            if (band < 0 || band >= BandsCount)
                return 0;

            string raw = ApplicationSettings.ReadSettingsValue("EqBand" + band.ToString(CultureInfo.InvariantCulture)) as string;
            double gain;
            if (raw != null && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out gain))
                return gain;

            return 0;
        }

        public static void SetBandGain(int band, double gainDb)
        {
            if (band < 0 || band >= BandsCount)
                return;

            double clamped = Math.Max(-12, Math.Min(12, gainDb));
            ApplicationSettings.SaveSettingsValue(
                "EqBand" + band.ToString(CultureInfo.InvariantCulture),
                clamped.ToString("0.##", CultureInfo.InvariantCulture));

            ApplyToCurrentPlayer();
            ParametersChanged?.Invoke(null, EventArgs.Empty);
        }

        public static void Reset()
        {
            for (int i = 0; i < BandsCount; i++)
            {
                ApplicationSettings.SaveSettingsValue("EqBand" + i.ToString(CultureInfo.InvariantCulture), "0");
            }
            MasterGain = 0;
        }

        /// <summary>
        /// Подписывается на создание новых источников, чтобы эквалайзер
        /// применялся автоматически при каждом переключении трека.
        /// Вызывается один раз при старте приложения.
        /// </summary>
        public static void Attach(MediaPlayer player)
        {
            if (player == null)
                return;

            player.SourceChanged -= OnSourceChanged;
            player.SourceChanged += OnSourceChanged;
            Apply(player);
        }

        private static void OnSourceChanged(MediaPlayer sender, object args)
        {
            Apply(sender);
        }

        public static void ApplyToCurrentPlayer()
        {
            try
            {
                var player = BackgroundMediaPlayer.Current;
                if (player != null)
                    Apply(player);
            }
            catch
            {
                // фоновый плеер ещё не запущен — параметры применятся позже
            }
        }

        private static void Apply(MediaPlayer player)
        {
            var eq = player.GetEqualizerAudioEffect(false);
            if (eq == null)
                return;

            eq.Enabled = IsEnabled;

            if (!eq.IsParameterAvailable(EqualizerAudioEffectParams.MasterGainLevel))
                return;

            try
            {
                eq.MasterGainLevel = (float)MasterGain;

                float min = eq.MinimumBandGainLevel;
                float max = eq.MaximumBandGainLevel;

                for (int i = 0; i < BandsCount; i++)
                {
                    double gain = GetBandGain(i);
                    // нормализуем диапазон -12..+12 дБ в 0..1
                    double normalized = (gain + 12.0) / 24.0;
                    float value = (float)(min + (max - min) * Math.Max(0, Math.Min(1, normalized)));
                    eq.SetBandGainLevel(i, value);
                }
            }
            catch
            {
                // устройство может не поддерживать какие-то полосы
            }
        }
    }
}
