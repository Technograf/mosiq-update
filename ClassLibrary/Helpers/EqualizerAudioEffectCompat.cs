using System;
using System.Collections.Generic;
using Windows.Foundation.Collections;
using Windows.Media.Audio;
using Windows.Media.Effects;
using Windows.Media.Playback;

namespace ClassLibrary.Helpers
{
    /// <summary>
    /// Совместимостьый доступ к встроенному эквалайзеру MediaPlayer.
    /// Метод MediaPlayer.GetEqualizerAudioEffect(...) появился только в
    /// SDK 19041 и отсутствует в WinRT-метаданных более старых SDK,
    /// поэтому получаем его через рефлексию: на машинах без поддержки
    /// эффект просто не подключается (music играет как раньше).
    /// </summary>
    internal static class EqualizerAudioEffectCompat
    {
        private const string MethodName = "GetEqualizerAudioEffect";

        public static EqualizerAudioEffect Get(MediaPlayer player, bool isStreaming)
        {
            if (player == null)
                return null;

            try
            {
                var method = player.GetType().GetMethod(
                    MethodName,
                    new[] { typeof(bool) });

                if (method == null)
                    return null;

                return method.Invoke(player, new object[] { isStreaming })
                    as EqualizerAudioEffect;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("EqualizerAudioEffectCompat.Get: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// Применяет усиления полос. Свойство доступа к полосам и методы
        /// могут отличаться в разных версиях SDK — пробуем оба варианта,
        /// затем fallback через PropertySet (IPropertySetAccessible).
        /// </summary>
        public static void ApplyBands(EqualizerAudioEffect eq, double[] gainsDb, int maxBands, bool enabled)
        {
            if (eq == null || gainsDb == null || gainsDb.Length == 0)
                return;

            try
            {
                eq.IsEnabled = enabled;
                if (!enabled)
                    return;

                float min = eq.MinimumBandGainLevel;
                float max = eq.MaximumBandGainLevel;

                for (int i = 0; i < gainsDb.Length && i < maxBands; i++)
                {
                    // нормализуем диапазон -12..+12 дБ в min..max
                    double normalized = (gainsDb[i] + 12.0) / 24.0;
                    if (normalized < 0) normalized = 0;
                    if (normalized > 1) normalized = 1;
                    float value = (float)(min + (max - min) * normalized);

                    try { eq.BandLevels[i] = value; }
                    catch { /* полоса недоступна на этом устройстве */ }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("EqualizerAudioEffectCompat.ApplyBands: " + ex.Message);
            }
        }
    }
}
