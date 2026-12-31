using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;

namespace GsPlugin {
    /// <summary>
    /// Members of newer .NET versions that the native dashboard uses and .NET Framework 4.6.2
    /// lacks, so its code can stay the same as in the Playnite 11 plugin.
    /// </summary>
    internal static class GsNetPolyfills {
        public static readonly HttpMethod Patch = new HttpMethod("PATCH");

        [SuppressMessage("Security", "S2245:Using pseudorandom number generators (PRNGs) is security-sensitive", Justification = "Only picks which suggested questions the chat shows.")]
        public static readonly Random Random = new Random();

        public static double Clamp(double value, double min, double max) => Math.Max(min, Math.Min(max, value));

        public static void Deconstruct<TKey, TValue>(this KeyValuePair<TKey, TValue> pair, out TKey key, out TValue value) {
            key = pair.Key;
            value = pair.Value;
        }

        public static TValue GetValueOrDefault<TKey, TValue>(this IReadOnlyDictionary<TKey, TValue> values, TKey key) =>
            values.GetValueOrDefault(key, default);

        public static TValue GetValueOrDefault<TKey, TValue>(this IReadOnlyDictionary<TKey, TValue> values, TKey key, TValue fallback) =>
            values.TryGetValue(key, out var value) ? value : fallback;

        public static bool TryAdd<TKey, TValue>(this Dictionary<TKey, TValue> values, TKey key, TValue value) {
            if (values.ContainsKey(key)) {
                return false;
            }

            values.Add(key, value);
            return true;
        }

        public static HashSet<T> ToHashSet<T>(this IEnumerable<T> items) => new HashSet<T>(items);

        public static IEnumerable<T> Append<T>(this IEnumerable<T> items, T last) => items.Concat(new[] { last });

        public static IEnumerable<T> Prepend<T>(this IEnumerable<T> items, T first) => new[] { first }.Concat(items);

        public static IEnumerable<T> OrderDescending<T>(this IEnumerable<T> items) => items.OrderByDescending(i => i);

        /// <summary>Like the original, the first of equals, and the default for no items.</summary>
        public static T MaxBy<T, TKey>(this IEnumerable<T> items, Func<T, TKey> key) => items.OrderByDescending(key).FirstOrDefault();

        public static T MinBy<T, TKey>(this IEnumerable<T> items, Func<T, TKey> key) => items.OrderBy(key).FirstOrDefault();

        public static IEnumerable<T[]> Chunk<T>(this IEnumerable<T> items, int size) =>
            items.Select((item, index) => (item, index)).GroupBy(p => p.index / size, p => p.item).Select(g => g.ToArray());

        public static void Shuffle<T>(this Random random, T[] items) {
            for (var i = items.Length - 1; i > 0; i--) {
                var other = random.Next(i + 1);
                (items[i], items[other]) = (items[other], items[i]);
            }
        }

        /// <summary>
        /// The IANA name of a Windows time zone, such as "Europe/Berlin", or null when it has
        /// none or Windows is older than version 1903, which added icu.dll.
        /// </summary>
        public static string IanaTimeZone(string windowsId) {
            try {
                var name = new StringBuilder(128);
                var status = 0;
                var length = ucal_getTimeZoneIDForWindowsID(windowsId, windowsId.Length, null, name, name.Capacity, ref status);
                return status <= 0 && length > 0 ? name.ToString() : null;
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException) {
                return null;
            }
        }

        [DllImport("icu.dll", CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
        private static extern int ucal_getTimeZoneIDForWindowsID(
            string windowsId, int length, [MarshalAs(UnmanagedType.LPStr)] string region, StringBuilder id, int capacity, ref int status);

        public static bool Contains(this string text, string value, StringComparison comparison) => text.IndexOf(value, comparison) >= 0;
    }
}

// The compiler finds these types only by their real namespaces.
#pragma warning disable SA1403
namespace System {
    /// <summary>Lets the compiler accept "^1" as an index.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal readonly struct Index {
        private readonly int _value;

        public Index(int value, bool fromEnd = false) {
            _value = fromEnd ? ~value : value;
        }

        public static implicit operator Index(int value) => new Index(value);

        public int GetOffset(int length) => _value < 0 ? length + _value + 1 : _value;
    }

    /// <summary>Lets the compiler accept "1.." as a part of a string.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal readonly struct Range {
        public Range(Index start, Index end) {
            Start = start;
            End = end;
        }

        public Index Start { get; }
        public Index End { get; }

        public static Range StartAt(Index start) => new Range(start, new Index(0, true));

        public static Range EndAt(Index end) => new Range(new Index(0), end);
    }
}

namespace System.Runtime.CompilerServices {
    /// <summary>Lets the compiler accept init-only properties and records.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal static class IsExternalInit { }
}
