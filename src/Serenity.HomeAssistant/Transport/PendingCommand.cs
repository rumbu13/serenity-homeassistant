using System.Text.Json;

namespace HomeAssistant.Client.Transport;

/// <summary>A command waiting for its result or pong.</summary>
/// <param name="CommandType">The command type, for error messages.</param>
internal sealed record PendingCommand(string CommandType)
{
    /// <summary>Completed with the result, or faulted with the error.</summary>
    public TaskCompletionSource<JsonElement> Completion { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}
