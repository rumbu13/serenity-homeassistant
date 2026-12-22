using System.Text.Json;
using System.Text.Json.Serialization;
using HomeAssistant.Client.Models.Services;

namespace HomeAssistant.Client.Serialization;

/// <summary>Reads <c>{"number": {...}}</c> as <see cref="HomeAssistantSelector"/> with <c>Type = "number"</c>. Never fails on odd configuration.</summary>
internal sealed class SelectorConverter : JsonConverter<HomeAssistantSelector>
{
    public override HomeAssistantSelector? Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    )
    {
        using JsonDocument document = JsonDocument.ParseValue(ref reader);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        // A selector has exactly one key: its type.
        foreach (JsonProperty selector in document.RootElement.EnumerateObject())
        {
            return new HomeAssistantSelector(selector.Name, ReadConfig(selector.Value, options));
        }

        return null;
    }

    public override void Write(
        Utf8JsonWriter writer,
        HomeAssistantSelector value,
        JsonSerializerOptions options
    )
    {
        writer.WriteStartObject();
        writer.WritePropertyName(value.Type);
        JsonSerializer.Serialize(writer, value.Config, options);
        writer.WriteEndObject();
    }

    private static HomeAssistantSelectorConfig ReadConfig(
        JsonElement config,
        JsonSerializerOptions options
    )
    {
        if (config.ValueKind != JsonValueKind.Object)
        {
            return HomeAssistantSelectorConfig.Empty; // {"boolean": null}
        }

        try
        {
            return config.Deserialize<HomeAssistantSelectorConfig>(options)
                ?? HomeAssistantSelectorConfig.Empty;
        }
        catch (JsonException)
        {
            // Keep everything raw rather than lose the selector.
            return HomeAssistantSelectorConfig.Empty with
            {
                Other = config
                    .EnumerateObject()
                    .ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.Ordinal),
            };
        }
    }
}
