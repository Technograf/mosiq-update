using System;
using System.Collections.Generic;
using System.Globalization;
using Windows.Media.Audio;
using Windows.Media.Playback;

namespace ClassLibrary.Helpers
{
    /// <summary>
    /// Управляет эквалайзером фонового плеера.
    /// Параметры (10 полос, дБ) сохраняются в LocalSettings,
    /// поэтому применяются к каждому новому источнику воспроизведения,
    /// включая потоковое воспроизведение (Google Drive / Music Assistant).
    /// Встроенный EqualizerEffect доступен из BackgroundMediaPlayer через
    /// GetEqualizerAudioEffect(...) — фоновое воспроизведение, SMTC и
    /// уведомления при этом не затрагиваются. Если устройство не
    /// поддерживает эффект, музыка играет как раньше (optional-подключение).
    /// </summary>
    public static class EqualizerHelper
    {
        public const int BandsCount = 10;

        /// <summary>Центральные частоты полос, Гц.</summary>
        public static readonly double[] Frequencies =
        {
            31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000
        };

        /// <summary>Готовые пресеты: имя -> усиления 10 полос в дБ (-12..+12).</summary>
        public static readonly KeyValuePair<string, double[]>[] Presets =
        {
            new KeyValuePair<string, double[]>("Flat",      new double[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }),
            new KeyValuePair<string, double[]>("Rock",      new double[] { 6, 4, 1, -1, -1, 2, 4, 5, 5, 4 }),
            new KeyValuePair<string, double[]>("Pop",       new double[] { -1, 1, 3, 4, 3, 0, -1, -1, 0, 1 }),
            new KeyValuePair<string, double[]>("Jazz",      new double[] { 4, 3, 2, 1, -1, -1, 0, 2, 4, 4 }),
            new KeyValuePair<string, double[]>("Classical", new double[] { 5, 4, 3, 2, -1, -1, 0, 2, 4, 5 }),
            new KeyValuePair<string, double[]>("Bass",      new double[] { 8, 7, 6, 3, 1, 0, 0, 0, 0, 0 }),
            new KeyValuePair<string, double[]>("Vocal",     new double[] { -2, -1, 0, 2, 4, 4, 3, 1, 0, -1 }),
            new KeyValuePair<string, double[]>("Treble",    new double[] { 0, 0, 0, -1, -1, 0, 2, 4, 6, 7 }),
            new KeyValuePair<string, double[]>("Loudness",  new double[] { 5, 2, -2, -3, -2, 0, 2, 4, 5, 5 }),
            new KeyValuePair<string, double[]>("Custom",    null),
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

        /// <summary>Имя активного пресета ("Custom", если полосы изменены вручную).</summary>
        public static string ActivePresetName
        {
            get { return ApplicationSettings.EqualizerPresetName; }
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

            object raw = ApplicationSettings.ReadSettingsValue("EqBand" + band.ToString(CultureInfo.InvariantCulture));
            if (raw == null)
                return 0;

            double gain;
            if (double.TryParse(raw.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out gain))
                return gain;

            return 0;
        }

        public static void SetBandGain(int band, double gainDb, bool markCustom = true)
        {
            if (band < 0 || band >= BandsCount)
                return;

            double clamped = Math.Max(-12, Math.Min(12, gainDb));
            ApplicationSettings.SaveSettingsValue(
                "EqBand" + band.ToString(CultureInfo.InvariantCulture),
                clamped.ToString("0.##", CultureInfo.InvariantCulture));

            if (markCustom)
                ApplicationSettings.EqualizerPresetName = "Custom";

            ApplyToCurrentPlayer();
            ParametersChanged?.Invoke(null, EventArgs.Empty);
        }

        /// <summary>
        /// Применяет готовый пресет (Flat, Rock, Pop, Jazz, Classical, Bass, Vocal, ...).
        /// Для "Custom" сохранённые значения полос не меняются.
        /// </summary>
        public static bool ApplyPreset(string presetName)
        {
            if (string.IsNullOrEmpty(presetName))
                return false;

            foreach (var preset in Presets)
            {
                if (!string.Equals(preset.Key, presetName, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (preset.Value != null)
                {
                    for (int i = 0; i < BandsCount && i < preset.Value.Length; i++)
                    {
                        ApplicationSettings.SaveSettingsValue(
                            "EqBand" + i.ToString(CultureInfo.InvariantCulture),
                            preset.Value[i].ToString("0.##", CultureInfo.InvariantCulture));
                    }
                }

                ApplicationSettings.EqualizerPresetName = preset.Key;
                ApplyToCurrentPlayer();
                ParametersChanged?.Invoke(null, EventArgs.Empty);
                return true;
            }

            return false;
        }

        public static void Reset()
        {
            for (int i = 0; i < BandsCount; i++)
            {
                ApplicationSettings.SaveSettingsValue("EqBand" + i.ToString(CultureInfo.InvariantCulture), "0");
            }
            ApplicationSettings.EqualizerPresetName = "Flat";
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
            EqualizerAudioEffect eq = null;
            try
            {
                eq = player.GetEqualizerAudioEffect(false);
            }
            catch
            {
                // аудиограф/устройство недоступны — играем без эквалайзера
            }

            if (eq == null)
                return;

            try
            {
                // у AudioEffect свойство называется Enabled (IsEnabled занято INotifyPropertyChanged)
                eq.Enabled = IsEnabled;

                float min = eq.MinimumBandGainLevel;
                float max = eq.MaximumBandGainLevel;

                for (int i = 0; i < BandsCount && i < eq.BandCount; i++)
                {
                    double gain = GetBandGain(i);
                    // нормализуем диапазон -12..+12 дБ в min..max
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
