using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiegeSlim.Core;

public static class JsonRead
{
    public static JsonObject? Obj(JsonNode? n) => n as JsonObject;

    public static JsonObject ParseObj(string json)
    {
        var node = JsonNode.Parse(json);
        return node as JsonObject ?? throw new FormatException("Expected a JSON object.");
    }

    public static string? Str(JsonObject? o, string name)
    {
        var n = o?[name];
        if (n is null) return null;
        if (n is JsonValue v)
        {
            if (v.GetValueKind() is JsonValueKind.Null or JsonValueKind.Undefined) return null;
            if (v.TryGetValue<string>(out var s)) return string.IsNullOrWhiteSpace(s) ? null : s;
        }
        var text = n.ToString();
        return string.IsNullOrWhiteSpace(text) || text == "null" ? null : text;
    }

    public static int Int(JsonObject? o, string name, int fallback = 0)
    {
        var n = o?[name];
        if (n is null) return fallback;
        if (n is JsonValue v)
        {
            if (v.TryGetValue<int>(out var i)) return i;
            if (v.TryGetValue<long>(out var l)) return (int)l;
            if (v.TryGetValue<double>(out var d)) return (int)d;
            if (v.TryGetValue<string>(out var s) && int.TryParse(s, out var p)) return p;
        }
        return fallback;
    }

    public static int? IntN(JsonObject? o, string name)
    {
        if (o?[name] is null) return null;
        return Int(o, name);
    }

    public static double? Dbl(JsonObject? o, string name)
    {
        var n = o?[name];
        if (n is null) return null;
        if (n is JsonValue v)
        {
            if (v.TryGetValue<double>(out var d)) return d;
            if (v.TryGetValue<int>(out var i)) return i;
            if (v.TryGetValue<string>(out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var p))
                return p;
        }
        return null;
    }

    public static bool Bool(JsonObject? o, string name)
    {
        var n = o?[name];
        if (n is JsonValue v && v.TryGetValue<bool>(out var b)) return b;
        return false;
    }

    public static JsonArray? Arr(JsonObject? o, string name) => o?[name] as JsonArray;

    public static DateTimeOffset? Time(JsonObject? o, string name)
    {
        var s = Str(o, name);
        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t : null;
    }

    public static string NameOf(JsonNode? node, string fallbackSlug)
    {
        if (node is null) return RankStyle.Humanize(fallbackSlug);
        if (node is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s))
            return s;
        if (node is JsonObject o)
        {
            foreach (var key in new[] { "display", "name", "title", "localized", "en" })
            {
                var child = o[key];
                if (child is null) continue;
                var nested = NameOf(child, "");
                if (!string.IsNullOrWhiteSpace(nested) && nested != "—") return nested;
            }
        }
        return string.IsNullOrWhiteSpace(fallbackSlug) ? "—" : RankStyle.Humanize(fallbackSlug);
    }

    public static IEnumerable<JsonObject> Items(JsonNode? node)
    {
        if (node is JsonArray arr)
        {
            foreach (var item in arr)
                if (item is JsonObject o) yield return o;
            yield break;
        }
        if (node is JsonObject map)
        {
            foreach (var kv in map)
            {
                if (kv.Value is JsonObject o)
                {
                    if (o["slug"] is null && o["id"] is null)
                        o["slug"] = kv.Key;
                    yield return o;
                }
            }
        }
    }
}
