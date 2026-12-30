#nullable enable annotations
using System;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>
    /// Loads images from the web without the UI thread. A <see cref="BitmapImage"/> with a web address
    /// looks up the server's name on the thread that creates it, and a slow lookup then freezes Playnite.
    /// </summary>
    internal static class GsWebImages {
        /// <summary>A stuck lookup blocks its thread, so only a few may run at a time.</summary>
        internal const int MaxDownloads = 6;
        private const int TimeoutMilliseconds = 30_000;
        private static readonly SemaphoreSlim _downloads = new(MaxDownloads, MaxDownloads);

        /// <summary>Reads an address, on a background thread. Replaced in tests.</summary>
        internal static Func<string, Stream> Open { get; set; } = OpenWeb;

        /// <returns>An image any thread can use, or null when there is none.</returns>
        public static async Task<BitmapImage?> LoadAsync(string url, int width) {
            await _downloads.WaitAsync().ConfigureAwait(false);
            try {
                return await Task.Run(() => {
                    using var data = Open(url);
                    return Decode(data, width);
                }).ConfigureAwait(false);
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

        /// <summary>Uses the Windows web cache, as WPF does, so that a cover is not downloaded for every page. HttpClient does not.</summary>
        internal static Stream OpenWeb(string url) {
            var request = WebRequest.CreateHttp(url);
            request.CachePolicy = new RequestCachePolicy(RequestCacheLevel.Default);
            request.Timeout = TimeoutMilliseconds;
            request.ReadWriteTimeout = TimeoutMilliseconds;
            request.UserAgent = "GsPlugin";
            using var response = request.GetResponse();
            using var body = response.GetResponseStream();
            var data = new MemoryStream();
            body.CopyTo(data);
            data.Position = 0;
            return data;
        }
    }
}
