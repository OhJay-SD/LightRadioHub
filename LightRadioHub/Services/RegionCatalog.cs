using System;
using System.Collections.Generic;
using System.Linq;
using LightRadioHub.Models;

namespace LightRadioHub.Services;

public sealed class RegionCatalog
{
	private static readonly IReadOnlyList<CountryItem> AllCountries =
	[
		new("LV", "Latvia", "Europe"),
		new("DE", "Germany", "Europe"),
		new("SE", "Sweden", "Europe"),
		new("BR", "Brazil", "South America"),
		new("AR", "Argentina", "South America"),
		new("CL", "Chile", "South America")
	];

	
	
	// Should be instanced. These statics are only while this is a WIP, will need revising later.
	public static IReadOnlyList<string> GetRegions() =>
		AllCountries
			.Select(c => c.RegionId)
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToArray();

	public static IReadOnlyList<CountryItem> GetCountries(string? regionId)
	{
		if (string.IsNullOrWhiteSpace(regionId))
		{
			return Array.Empty<CountryItem>();
		}
		
		return AllCountries
			.Where(c => string.Equals(c.RegionId, regionId, StringComparison.OrdinalIgnoreCase))
			.OrderBy(c => c.CountryName)
			.ToArray();
	}
}