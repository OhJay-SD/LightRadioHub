using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using LightRadioHub.Models;

namespace LightRadioHub.Services;

public sealed class RadioApiService
{
    private readonly HttpClient _httpClient;

    // You can rotate among de1, nl1, or at1 if one mirror is slow.
    private const string BaseUrl = "https://de1.api.radio-browser.info";

    public RadioApiService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient();
        _httpClient.Timeout = TimeSpan.FromSeconds(15);

        if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
        {
            _httpClient.DefaultRequestHeaders.UserAgent.Add(
                new ProductInfoHeaderValue("LightRadioHub", "0.1"));
        }
    }

    public async Task<IReadOnlyList<RadioStation>> GetStationsByCountryAsync(
        string countryCode,
        CancellationToken cancellationToken = default)


    {
        Console.WriteLine("Starting get of stations");
        if (string.IsNullOrWhiteSpace(countryCode))
            Console.WriteLine("Get String is Null or Empty"); ;
        
        string normalizedCode = countryCode.Trim().ToUpperInvariant();
        string endpoint =
            $"{BaseUrl}/json/stations/bycountrycodeexact/{Uri.EscapeDataString(normalizedCode)}?hidebroken=true";

        Console.WriteLine($"[RadioApi] GET {endpoint}");
        
        List<RadioStation>? stations = await _httpClient.GetFromJsonAsync<List<RadioStation>>(
            endpoint,
            cancellationToken);

        Console.WriteLine($"[RadioApi] Raw count for {normalizedCode}: {stations?.Count ?? -1}");
        
        if (stations is null || stations.Count == 0)
            return [];

        var filtered = stations
            .Where(s => s is not null
                        && !string.IsNullOrWhiteSpace(s.Name)
                        && !string.IsNullOrWhiteSpace(s.UrlResolved))
            .Select(s => new RadioStation
            {
                StationUuid = s.StationUuid?.Trim() ?? string.Empty,
                Name = s.Name!.Trim(),
                UrlResolved = s.UrlResolved!.Trim(),
                CountryCode = s.CountryCode?.Trim() ?? normalizedCode,
                State = s.State?.Trim() ?? string.Empty,
                Tags = s.Tags?.Trim() ?? string.Empty,
                Codec = s.Codec?.Trim() ?? string.Empty,
                Bitrate = s.Bitrate,
                Hls = s.Hls
            })
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        Console.WriteLine($"[RadioApi] Filtered count for {normalizedCode}: {filtered.Count}");
        return filtered;
    }

    public async Task<IReadOnlyList<StateGroup>> GetStationsGroupedByStateAsync(
        string countryCode,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<RadioStation> stations =
            await GetStationsByCountryAsync(countryCode, cancellationToken);

        if (stations.Count == 0)
            return [];

        return stations
            .GroupBy(s => s.DisplayState, StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(g => g.Key == "Unspecified / General" ? 1 : 0)
            .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new StateGroup(
                StateName: g.Key,
                Stations: g.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList()))
            .ToList();
    }
}