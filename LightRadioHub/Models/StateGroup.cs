using System.Collections.Generic;


namespace LightRadioHub.Models
{
	public sealed record StateGroup(string StateName, IReadOnlyList<RadioStation> Stations);
}

