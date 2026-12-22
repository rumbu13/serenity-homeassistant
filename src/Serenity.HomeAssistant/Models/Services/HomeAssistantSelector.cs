using System.Text.Json.Serialization;
using HomeAssistant.Client.Serialization;

namespace HomeAssistant.Client.Models.Services;

/// <summary>
/// A service field selector, e.g. <c>{"number": {"min": 0, "max": 100}}</c>. Home Assistant has dozens of selector
/// types, but their configurations share a small set of keys, so every selector is read into the same
/// <see cref="HomeAssistantSelectorConfig"/>; keys without a typed property are kept in <see cref="HomeAssistantSelectorConfig.Other"/>.
/// </summary>
/// <param name="Type">The selector type: <c>number</c>, <c>select</c>, <c>entity</c>, <c>text</c>, ...</param>
/// <param name="Config">The configuration; <see cref="HomeAssistantSelectorConfig.Empty"/> when the selector has none (<c>{"boolean": null}</c>).</param>
[JsonConverter(typeof(SelectorConverter))]
public sealed record HomeAssistantSelector(string Type, HomeAssistantSelectorConfig Config);
