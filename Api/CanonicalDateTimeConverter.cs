using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using GsPlugin.Services;

namespace GsPlugin.Api {
    /// <summary>
    /// Serializes a <see cref="DateTime"/> as the exact string
    /// <see cref="GsHashUtils.FormatDateForHash"/> feeds into the snapshot hash:
    /// UTC, second precision, `Z`-suffixed.
    ///
    /// What the plugin hashes is what it sends. System.Text.Json on its own keeps
    /// the <see cref="DateTimeKind"/> and the fraction, so the two would differ.
    ///
    /// Scoped deliberately to the library DTO's date fields via
    /// [JsonConverter] attributes rather than registered globally, so no other
    /// request changes.
    /// </summary>
    internal sealed class CanonicalDateTimeConverter : JsonConverter<DateTime?> {
        public override DateTime? Read(
            ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) {
            if (reader.TokenType == JsonTokenType.Null) {
                return null;
            }

            var raw = reader.GetString();
            if (string.IsNullOrEmpty(raw)) {
                return null;
            }

            return DateTime.Parse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        }

        public override void Write(
            Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options) {
            if (!value.HasValue) {
                writer.WriteNullValue();
                return;
            }

            writer.WriteStringValue(GsHashUtils.FormatDateForHash(value));
        }
    }
}
