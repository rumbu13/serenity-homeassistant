using System.Text.Json;
using System.Text.Json.Serialization;
using HomeAssistant.Client.Models.Services;

namespace HomeAssistant.Client.Serialization;

/// <summary>Reads a step given as <c>1</c>, <c>"1"</c> or <c>"any"</c>. Any other value means no stepping.</summary>
internal sealed class StepConverter : JsonConverter<HomeAssistantStep>
{
    public override HomeAssistantStep Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    ) =>
        LenientDoubleConverter.TryRead(ref reader, out double value) && value > 0
            ? HomeAssistantStep.Of(value)
            : HomeAssistantStep.Any;

    public override void Write(
        Utf8JsonWriter writer,
        HomeAssistantStep value,
        JsonSerializerOptions options
    )
    {
        if (value.Value is { } step)
        {
            writer.WriteNumberValue(step);
        }
        else
        {
            writer.WriteStringValue("any");
        }
    }
}
