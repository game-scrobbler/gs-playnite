using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Windows.Media.Imaging;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>
    /// Loads images from the web without the UI thread. A <see cref="BitmapImage"/> with a web address
    /// looks up the server's name on the thread that creates it, and a slow lookup then freezes Playnite.
    /// </summary>
    internal static class GsWebImages {
        internal const int MaxDownloads = 6;
        internal const int MaxBytes = 20 * 1024 * 1024;

        private static readonly SemaphoreSlim _downloads = new(MaxDownloads, MaxDownloads);

        /// <summary>The timeout is for a whole image, so that a server that answers in drips does not keep a place.</summary>
        private static readonly HttpClient _http = CreateClient();

        /// <summary>Images that are still in use, so that a refresh does not download the page's covers again.</summary>
        internal static ConcurrentDictionary<(string url, int width), WeakReference<BitmapImage>> InUse { get; } = new();

        /// <summary>Reads an address, on a background thread. Replaced in tests.</summary>
        internal static Func<string, CancellationToken, Task<Stream>> Open { get; set; } = OpenWeb;

        /// <returns>An image any thread can use, or null when there is none.</returns>
        public static async Task<BitmapImage?> LoadAsync(string url, int width, CancellationToken cancellationToken) {
            if (InUse.TryGetValue((url, width), out var known) && known.TryGetTarget(out var ready)) {
                return ready;
            }

            try {
                await _downloads.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) {
                return null;
            }

            try {
                return await Task.Run(async () => {
                    using var data = await Open(url, cancellationToken).ConfigureAwait(false);
                    var image = Decode(data, width);
                    InUse[(url, width)] = new WeakReference<BitmapImage>(image);
                    return image;
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested) {
                return null;
            }
            catch (Exception ex) {
                GsLogger.Warn($"Could not load a dashboard image: {ex.Message}");
                return null;
            }
            finally {
                _downloads.Release();
            }
        }

        internal static BitmapImage Decode(Stream data, int width) {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = width;
            image.StreamSource = data;
            image.EndInit();
            image.Freeze();
            return image;
        }

        internal static async Task<Stream> OpenWeb(string url, CancellationToken cancellationToken) =>
            new MemoryStream(await _http.GetByteArrayAsync(url, cancellationToken).ConfigureAwait(false));

        private static HttpClient CreateClient() {
            // Connections are renewed, because Playnite can run for days and an address can change.
            var client = new HttpClient(new SocketsHttpHandler { UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) {
                Timeout = TimeSpan.FromSeconds(30),
                MaxResponseContentBufferSize = MaxBytes
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("GsPlugin");
            return client;
        }
    }
}
