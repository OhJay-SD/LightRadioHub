using LightRadioHub.Services;

namespace LightRadioHub.Models;

public sealed record CountryItem(
	string CountryCode,
	string CountryName,
	string RegionId);

