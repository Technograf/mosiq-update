# Mosiq Player MA — перенос на .NET MAUI (Windows Desktop + Android)

Этот проект — задел для **кроссплатформенной** версии плеера на **.NET MAUI**,
которая покрывает то, что невозможно в текущем UWP-проекте:

- ✅ Полностью десктопная сборка для Windows 10/11 (`net9.0-windows10.0.19041.0`)
- ✅ Сборка для **Android** (`net9.0-android`) — чего UWP не поддерживает в принципе
- ✅ Music Assistant, Google Drive / Dropbox без «вставки ссылки» (OAuth + потоковое воспроизведение)
- ✅ Эквалайзер через `MediaPlaybackItem` + `AudioGraph` (на Windows) / EqualizerEffect (на Android)

## Почему не MAUI прямо внутри этого решения

Текущий код построен на `BackgroundMediaPlayer`, `SystemMediaTransportControls`,
`Windows.Storage.AccessCache` и других API, существующих **только в UWP**.
Прямая смена TFM на `net9.0-windows` сломала бы сотни вызовов, поэтому стратегия такая:

1. Этот репозиторий остаётся стабильным десктопным UWP-приложением (Mobile убран).
2. Новый проект `MosiqPlayerMA` портируется слой за слоем: сначала чистые
   классы (`MusicAssistantClient`, `CloudStorageHelper`, пресеты эквалайзера),
   затем UI.

## Создание проекта (выполнить на машине с Visual Studio 2022 17.10+)

```powershell
dotnet workload install maui
dotnet new maui -n MosiqPlayerMA -o MosiqPlayerMA
cd MosiqPlayerMA
# в .csproj оставить TargetFrameworks:
#   net9.0-android; net9.0-windows10.0.19041.0
dotnet build -f net9.0-windows10.0.19041.0
dotnet build -f net9.0-android
```

## Что переносить первым (не зависит от UWP-API)

| Файл в этом решении | Статус для MAUI |
|---|---|
| `ClassLibrary/Helpers/MusicAssistantClient.cs` | переносится как есть (HttpClient) |
| `ClassLibrary/Helpers/OAuthHelper.cs` | заменить `WebAuthenticationCoreManager` на `WebAuthenticator` MAUI |
| `ClassLibrary/Helpers/EqualizerHelper.cs` | пресеты/DSP переносятся как есть; применение эффекта — AudioGraph (Win) / Media3 Equalizer (Android) |
| `ClassLibrary/Helpers/CloudStorageHelper.cs` | HttpClient-часть переносится; `StorageFile` → `FileSystem` MAUI |
| `BackgroundAudioAgent` | Windows: `IMediaPlayer` + MediaPlaybackSession; Android: foreground service + ExoPlayer/Media3 |
