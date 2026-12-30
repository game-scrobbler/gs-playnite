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
        internal const int MaxBytes = 20 * 1024 * 1024;

        /// <summary>For a whole image, so that a server that answers in drips does not keep a place.</summary>
        private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);
        private static readonly SemaphoreSlim _downloads = new(MaxDownloads, MaxDownloads);

        /// <summary>Reads an address, on a background thread. Replaced in tests.</summary>
        internal static Func<string, CancellationToken, Stream> Open { get; set; } = OpenWeb;

        /// <returns>An image any thread can use, or null when there is none.</returns>
        public static async Task<BitmapImage?> LoadAsync(string url, int width, CancellationToken cancellationToken) {
            try {
                await _downloads.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) {
                return null;
            }

            try {
                return await Task.Run(() => {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    limit.CancelAfter(_timeout);
                    using var data = Open(url, limit.Token);
                    return Decode(data, width);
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

        /// <summary>Uses the Windows web cache, as WPF does, so that a cover is not downloaded for every page. HttpClient does not.</summary>
        internal static Stream OpenWeb(string url, CancellationToken cancellationToken) {
            var request = WebRequest.CreateHttp(url);
            request.CachePolicy = new RequestCachePolicy(RequestCacheLevel.Default);
            request.UserAgent = "GsPlugin";
            using var stop = cancellationToken.Register(request.Abort);
            using var response = request.GetResponse();
            using var body = response.GetResponseStream();
            return ReadAll(body);
        }

        internal static MemoryStream ReadAll(Stream body) {
            var data = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = body.Read(buffer, 0, buffer.Length)) > 0) {
                if (data.Length + read > MaxBytes) {
                    throw new InvalidDataException("The image is too large");
                }

                data.Write(buffer, 0, read);
            }

            data.Position = 0;
            return data;
        }
    }
}
