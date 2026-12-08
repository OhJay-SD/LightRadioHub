using System.Text.Json.Serialization;

namespace LightRadioHub.Models;

public sealed class RadioStation
{
	[JsonPropertyName("stationuuid")]
	public string StationUuid { get; init; } = string.Empty;

	[JsonPropertyName("name")]
	public string Name { get; init; } = string.Empty;

	[JsonPropertyName("url_resolved")]
	public string UrlResolved { get; init; } = string.Empty;

	[JsonPropertyName("countrycode")]
	public string CountryCode { get; init; } = string.Empty;

	[JsonPropertyName("state")]
	public string State { get; init; } = string.Empty;

	[JsonPropertyName("tags")]
	public string Tags { get; init; } = string.Empty;

	[JsonPropertyName("codec")]
	public string Codec { get; init; } = string.Empty;

	[JsonPropertyName("bitrate")]
	public int Bitrate { get; init; }

	[JsonPropertyName("hls")]
	public int Hls { get; init; }

	public string DisplayState =>
		string.IsNullOrWhiteSpace(State) ? "Unspecified / General" : State.Trim();
}
