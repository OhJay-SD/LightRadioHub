namespace RadioHub.Models
{
	public sealed record StateGroup(string StateName, IReadOnlyList<RadioStation> Stations);
}

