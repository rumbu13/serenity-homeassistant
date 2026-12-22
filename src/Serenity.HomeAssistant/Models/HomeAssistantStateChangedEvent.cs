using System.Text.Json.Serialization;

namespace HomeAssistant.Client.Models;

/// <summary>The data of a <c>state_changed</c> event.</summary>
/// <param name="EntityId">The entity whose state changed.</param>
/// <param name="OldState">The previous state; <see langword="null"/> when the entity was just added.</param>
/// <param name="NewState">The new state; <see langword="null"/> when the entity was removed.</param>
public sealed record HomeAssistantStateChangedEvent(
    [property: JsonPropertyName("entity_id")] string EntityId,
    [property: JsonPropertyName("old_state")] HomeAssistantEntityState? OldState = null,
    [property: JsonPropertyName("new_state")] HomeAssistantEntityState? NewState = null
);
