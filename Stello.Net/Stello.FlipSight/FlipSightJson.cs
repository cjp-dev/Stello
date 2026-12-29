using System.Globalization;
using System.Text.Json;

namespace Stello.FlipSight;

/// <summary>Reads fields the site may leave out, send as null or write in another form (ratings come as text and as numbers).</summary>
internal static class FlipSightJson
{
    public static JsonElement? Get(this JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value)
        && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) ? value : null;

    public static string? Text(this JsonElement element, string name) =>
        element.Get(name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    public static bool? Bool(this JsonElement element, string name) =>
        element.Get(name)?.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null };

    public static double? Number(this JsonElement element, string name) => element.Get(name)?.AsNumber();

    public static long? Integer(this JsonElement element, string name) => element.Get(name)?.AsInteger();

    public static IReadOnlyList<JsonElement> Items(this JsonElement element, string name) =>
        element.Get(name) is { ValueKind: JsonValueKind.Array } value ? [.. value.EnumerateArray()] : [];

    public static double? AsNumber(this JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetDouble(out double number) => number,
        JsonValueKind.String when double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) => number,
        _ => null,
    };

    public static long? AsInteger(this JsonElement value) =>
        value.ValueKind == JsonValueKind.Number ? value.TryGetInt64(out long number) ? number : (long?)value.AsNumber() : null;
}
