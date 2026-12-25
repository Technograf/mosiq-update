using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Windows.Web.Http;
using Windows.Web.Http.Headers;
using Newtonsoft.Json.Linq;

namespace ClassLibrary.Helpers
{
    /// <summary>
    /// Клиент HTTP API Music Assistant (https://music-assistant.io).
    /// Подключение выполняется только по адресу сервера (хост:порт) —
    /// никаких ссылок на отдельные треки вставлять не требуется.
    /// </summary>
    public class MusicAssistantClient
    {
        private static MusicAssistantClient current;
        public static MusicAssistantClient Current
        {
            get
            {
                if (current == null)
                    current = new MusicAssistantClient();

                return current;
            }
        }

        private readonly HttpClient http = new HttpClient();

        public string BaseUrl { get; private set; } = string.Empty;
        public bool IsConnected { get; private set; }
        public string ServerVersion { get; private set; } = string.Empty;

        public async Task<bool> ConnectAsync(string host, int port = 8095, string apiKey = null)
        {
            if (string.IsNullOrWhiteSpace(host))
                return false;

            host = host.Trim();
            if (!host.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !host.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                host = "http://" + host;
            }

            if (!host.Contains(":"))
            {
                host += ":" + port.ToString(CultureInfo.InvariantCulture);
            }

            BaseUrl = host.TrimEnd('/');

            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                ApplicationSettings.MAServerApiKey = apiKey.Trim();
            }

            try
            {
                var info = await GetJsonAsync("/info");
                ServerVersion = info != null ? (string)info["version"] ?? string.Empty : string.Empty;
                IsConnected = true;
                ApplicationSettings.MAServerUrl = BaseUrl;
                ApplicationSettings.IsMAConnected = true;
                return true;
            }
            catch
            {
                IsConnected = false;
                return false;
            }
        }

        public void Disconnect()
        {
            IsConnected = false;
            ServerVersion = string.Empty;
            ApplicationSettings.IsMAConnected = false;
        }

        public async Task<List<MaTrack>> GetTracksAsync(int limit = 100)
        {
            var result = new List<MaTrack>();
            try
            {
                var json = await GetJsonAsync("/api/items/library/tracks?limit=" + limit.ToString(CultureInfo.InvariantCulture));
                if (json == null)
                    return result;

                foreach (var item in EnumerateArray(json))
                {
                    result.Add(MaTrack.FromJson(item));
                }
            }
            catch
            {
                // сеть недоступна / сервер вернул ошибку — возвращаем пустой список
            }

            return result;
        }

        public async Task<List<MaPlaylist>> GetPlaylistsAsync()
        {
            var result = new List<MaPlaylist>();
            try
            {
                var json = await GetJsonAsync("/api/playlists");
                if (json == null)
                    return result;

                foreach (var item in EnumerateArray(json))
                {
                    result.Add(MaPlaylist.FromJson(item));
                }
            }
            catch
            {
            }

            return result;
        }

        /// <summary>
        /// Возвращает URL потока для воспроизведения трека напрямую (без скачивания).
        /// </summary>
        public string GetStreamUrl(string trackId)
        {
            if (string.IsNullOrEmpty(BaseUrl) || string.IsNullOrEmpty(trackId))
                return string.Empty;

            // прокси-эндпоинт MA: /stream/access?url=<абсолютный URL потока>&access_token=...
            string streamUrl = BaseUrl + "/api/library/tracks/"
                             + Uri.EscapeDataString(trackId) + "/stream";

            return BaseUrl + "/stream/access?access_token="
                 + Uri.EscapeDataString(ApplicationSettings.MAServerApiKey ?? string.Empty)
                 + "&url=" + Uri.EscapeDataString(streamUrl);
        }

        public async Task<bool> OpenStreamIntoAsync(string trackId, IHttpRequestStream stream)
        {
            var url = GetStreamUrl(trackId);
            if (string.IsNullOrEmpty(url) || stream == null)
                return false;

            using (var request = new HttpRequestMessage(HttpMethod.Get, new Uri(url)))
            {
                ApplyAuth(request);
                var response = await http.SendRequestAsync(request, HttpProgressOptions.None);
                if (!response.IsSuccessStatusCode)
                    return false;

                await response.Content.WriteToStreamAsync(stream);
                return true;
            }
        }

        private async Task<Newtonsoft.Json.Linq.JToken> GetJsonAsync(string relativeUrl)
        {
            if (string.IsNullOrEmpty(BaseUrl))
                return null;

            using (var request = new HttpRequestMessage(HttpMethod.Get, new Uri(BaseUrl + relativeUrl)))
            {
                ApplyAuth(request);
                var response = await http.SendRequestAsync(request);
                if (!response.IsSuccessStatusCode)
                    return null;

                string text = await response.Content.ReadAsStringAsync();
                return Newtonsoft.Json.Linq.JToken.Parse(text);
            }
        }

        private void ApplyAuth(HttpRequestMessage request)
        {
            string key = ApplicationSettings.MAServerApiKey;
            if (!string.IsNullOrWhiteSpace(key))
            {
                request.Headers.Authorization =
                    new HttpCredentialsHeaderValue("Bearer", key.Trim());
            }
        }

        /// <summary>
        /// JToken не имеет метода AsArray — приводим к JArray безопасно.
        /// Сервер может вернуть как массив, так и объект {"items": [...]}.
        /// </summary>
        private static IEnumerable<JToken> EnumerateArray(JToken json)
        {
            var array = json as JArray;
            if (array != null)
                return array;

            var inner = (json != null ? json["items"] : null)
                     ?? (json != null ? json["tracks"] : null)
                     ?? (json != null ? json["playlists"] : null);
            return inner as JArray ?? new JArray();
        }
    }

    public class MaTrack
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Album { get; set; }
        public int DurationSeconds { get; set; }

        internal static MaTrack FromJson(Newtonsoft.Json.Linq.JToken json)
        {
            return new MaTrack
            {
                Id = (string)json["item_id"] ?? (string)json["id"] ?? string.Empty,
                Title = (string)json["title"] ?? (string)json["name"] ?? string.Empty,
                Artist = (string)json["artist"] ?? (string)json["album_artist"] ?? string.Empty,
                Album = (string)json["album"] ?? string.Empty,
                DurationSeconds = (int?)json["duration"] ?? 0,
            };
        }
    }

    public class MaPlaylist
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int TracksCount { get; set; }

        internal static MaPlaylist FromJson(Newtonsoft.Json.Linq.JToken json)
        {
            return new MaPlaylist
            {
                Id = (string)json["item_id"] ?? (string)json["id"] ?? string.Empty,
                Name = (string)json["name"] ?? (string)json["title"] ?? string.Empty,
                TracksCount = (int?)json["count"] ?? ((Newtonsoft.Json.Linq.JArray)json["items"])?.Count ?? 0,
            };
        }
    }
}
