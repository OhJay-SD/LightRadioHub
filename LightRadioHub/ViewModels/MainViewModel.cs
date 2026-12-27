using System;
using System.IO;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightRadioHub.Models;
using LightRadioHub.Services;


namespace LightRadioHub.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly Random _rng = new();
    private readonly RadioApiService _radioApi = new();
    private CancellationTokenSource? _countryLoadCts;

    // Session caches so revisiting a region or country reuses its sample
    private readonly Dictionary<string, List<RadioStation>> _regionSampleCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<RadioStation>> _countrySampleCache = new(StringComparer.OrdinalIgnoreCase);

    // Master stations loaded per country during the session so state/city picks
    // filter locally without extra network round-trips.
    private readonly Dictionary<string, List<RadioStation>> _countryStationsCache =
        new(StringComparer.OrdinalIgnoreCase);

    // Session Sample & Filtering Helpers
    private List<RadioStation> PickRandomSample(IReadOnlyList<RadioStation> source, int count)
    {
        if (source.Count == 0)
            return new List<RadioStation>();

        return source
            .OrderBy(_ => _rng.Next())
            .Take(Math.Min(count, source.Count))
            .ToList();
    }

    private void ReplaceDisplayedStations(IEnumerable<RadioStation> stations)
    {
        DisplayedStations.Clear();
        foreach (var station in stations)
        {
            DisplayedStations.Add(station);
        }
    }

    public MainWindowViewModel()
    {
        // Populate initial top-level regions from your catalog
        foreach (var region in RegionCatalog.GetRegions())
        {
            Regions.Add(region);
        }
    }

    // Left-Pane Collections
    public ObservableCollection<string> Regions { get; } = new();
    public ObservableCollection<CountryItem> Countries { get; } = new();
    public ObservableCollection<StateGroup> States { get; } = new();

    // Right-Pane Active Station List
    public ObservableCollection<RadioStation> DisplayedStations { get; } = new();

    // Menu Selection State
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RightPaneHeader))]
    [NotifyPropertyChangedFor(nameof(IsCountryLevelVisible))]
    [NotifyPropertyChangedFor(nameof(IsStateLevelVisible))]
    private string? _selectedRegion;


    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RightPaneHeader))]
    [NotifyPropertyChangedFor(nameof(IsStateLevelVisible))]
    [NotifyPropertyChangedFor(nameof(IsCountryLevelVisible))]
    [NotifyPropertyChangedFor(nameof(SelectedCountryBreadcrumbText))]
    private CountryItem? _selectedCountry;


    public string SelectedCountryBreadcrumbText => SelectedCountry?.CountryName ?? string.Empty;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(RightPaneHeader))]
    private StateGroup? _selectedState;


    // Left-Pane Visibility Helpers
    // True once a region is chosen (left pane can show Region breadcrumb + Countries)
    public bool IsCountryLevelVisible => !string.IsNullOrWhiteSpace(SelectedRegion) && SelectedCountry is null;

    // True once a country is chosen (left pane can show Region & Country breadcrumbs + States/Cities)
    public bool IsStateLevelVisible => !string.IsNullOrWhiteSpace(SelectedRegion) && SelectedCountry is not null;

    // Right-Pane Header
    // Most specific active selection wins: State/City -> Country -> Region -> fallback.
    public string RightPaneHeader
    {
        get
        {
            if (SelectedState is not null && !string.IsNullOrWhiteSpace(SelectedState.StateName))
                return SelectedState.StateName.Trim();

            if (SelectedCountry is not null && !string.IsNullOrWhiteSpace(SelectedCountry.CountryName))
                return SelectedCountry.CountryName.Trim();

            if (!string.IsNullOrWhiteSpace(SelectedRegion))
                return SelectedRegion.Trim();

            return "Global";
        }
    }

    // Playback State
    // Browsing updates selections and DisplayedStations; it never mutates these.
    [ObservableProperty] private RadioStation? _nowPlayingStation;

    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private int _volume = 75;
    
    // Loading / Status State
    [ObservableProperty] private bool _isLoadingStations;

    [ObservableProperty] private string? _statusMessage;

    // Cascade Hooks
    partial void OnSelectedRegionChanged(string? value)
    {
        CancelPendingCountryLoad();

        // Clear narrower selections so stale child state never lingers
        SelectedCountry = null;
        SelectedState = null;

        Countries.Clear();
        States.Clear();

        if (string.IsNullOrWhiteSpace(value))
        {
            DisplayedStations.Clear();
            return;
        }

        // Load countries for the chosen region
        foreach (var country in RegionCatalog.GetCountries(value))
        {
            Countries.Add(country);
        }

        // Populate right pane with this session's cached (or newly sampled) region stations
        var sample = GetOrCreateRegionSample(value);
        ReplaceDisplayedStations(sample);
    }

    partial void OnSelectedCountryChanged(CountryItem? value)
    {
        CancelPendingCountryLoad();

        // Clear any city/state from a previous country
        SelectedState = null;
        States.Clear();

        if (value is null)
        {
            // Stepping back from Country to Region restores the region overview
            if (!string.IsNullOrWhiteSpace(SelectedRegion))
            {
                ReplaceDisplayedStations(GetOrCreateRegionSample(SelectedRegion));
            }
            else
            {
                DisplayedStations.Clear();
            }

            return;
        }

        var cts = new CancellationTokenSource();
        _countryLoadCts = cts;
        _ = LoadCountryStationsAsync(value, cts.Token);
    }

    partial void OnSelectedStateChanged(StateGroup? value)
    {
        // Left-pane breadcrumb stays anchored to Region -> Country;
        // SelectedState highlights in the left list and filters the right pane.
        if (SelectedCountry is null)
            return;

        if (value is null)
        {
            // Clearing state selection widens back to the country sample
            ReplaceDisplayedStations(GetOrCreateCountrySample(SelectedCountry));
            return;
        }

        var countryStations = GetStationsForCountryCached(SelectedCountry);
        var filtered = countryStations
            .Where(s => string.Equals(s.DisplayState, value.StateName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        ReplaceDisplayedStations(filtered);
    }

    private async Task LoadCountryStationsAsync(CountryItem country, CancellationToken ct)
    {
        string key = country.CountryCode;
        IsLoadingStations = true;
        StatusMessage = $"Loading {country.CountryName}...";

        List<RadioStation>? stations = null;
        bool fetchSucceeded = _countryStationsCache.TryGetValue(key, out stations) && stations.Count > 0;

//        //Logging fetch
//        var logPath = "/tmp/lightradiohub-debug.log";
//        File.AppendAllText(logPath, $"{DateTime.UtcNow:O} key={key} cached={fetchSucceeded} count={stations?.Count ?? -1} cancelled={ct.IsCancellationRequested}\n");

        Console.WriteLine($"Still running before if Fetch");

        if (!fetchSucceeded)
        {
//            ***It ain't for some reason***
            Console.WriteLine($"Still running before try");

//            ***this shit ain't firing***
//            To make this whole section function I had to make sure that a cache of 0 wasn't defaulted.
//            This can probably be improved - sometimes it will be needed, but maybe not on startup. And it also shouldn't freeze the app.
//            File.AppendAllText(logPath, $"{DateTime.UtcNow:O} ENTER {key} canceled={ct.IsCancellationRequested}\n");
            try
            {
                var fetched = await _radioApi.GetStationsByCountryAsync(key, ct);
//                File.AppendAllText(logPath, $"{DateTime.UtcNow:O} Awaiting");
                Console.WriteLine($"Fetched {fetched.Count} for {key}");
                if (ct.IsCancellationRequested)
                    return;

                stations = fetched.ToList();
                if (stations.Count > 0)
                    _countryStationsCache[key] = stations;
                fetchSucceeded = true;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested)
                    return;

                System.Diagnostics.Debug.WriteLine(
                    $"[RadioApi] Failed loading {key}: {ex.GetType().Name}: {ex.Message}");

                if (ReferenceEquals(SelectedCountry, country))
                {
                    StatusMessage = $"Could not load stations for {country.CountryName} ({ex.GetType().Name}).";
                    States.Clear();
                    ReplaceDisplayedStations([]);
                    IsLoadingStations = false;
                }

                return;
            }
        }

        if (ct.IsCancellationRequested || !ReferenceEquals(SelectedCountry, country))
            return;

        States.Clear();
        foreach (var state in GetStatesForCountry(country))
        {
            States.Add(state);
        }

        var sample = GetOrCreateCountrySample(country);
        ReplaceDisplayedStations(sample);

        StatusMessage = stations is null || stations.Count == 0
            ? $"No stations returned for {country.CountryName}."
            : null;

        IsLoadingStations = false;
    }

    private void CancelPendingCountryLoad()
    {
        if (_countryLoadCts is null)
            return;

        _countryLoadCts.Cancel();
        _countryLoadCts.Dispose();
        _countryLoadCts = null;
        IsLoadingStations = false;
        StatusMessage = null;
    }

    // Escape-Hatch Commands
    // Clicking the faded Region breadcrumb jumps back to Region selection
    [RelayCommand]
    private void JumpToRegions()
    {
        SelectedRegion = null;
    }

    // Clicking the faded Country breadcrumb steps back from States/Cities to Countries
    [RelayCommand]
    private void JumpToCountries()
    {
        SelectedCountry = null;
    }
    private readonly AudioPlayerService _audioPlayer = new();
    partial void OnVolumeChanged(int value)
    {
        _audioPlayer.Volume = value;
    }

    // Playback Commands (Explicit User Action Only)
    [RelayCommand]
    public void PlayStation(RadioStation? station)
    {
        var url = station?.UrlResolved;
        if (string.IsNullOrWhiteSpace(url))
            return;

        NowPlayingStation = station;
        Console.WriteLine($"Playing {url}");
        _audioPlayer.Play(url);
        IsPlaying = true;
    }

    [RelayCommand]
    private void StopPlayback()
    {
        _audioPlayer.Stop();
        IsPlaying = false;
    }


    // Session Sample & Filtering Helpers
    private List<RadioStation> GetOrCreateRegionSample(string region)
    {
        if (_regionSampleCache.TryGetValue(region, out var cached))
            return cached;

        // Replace this placeholder with stations gathered from the region's countries
        var pool = RegionCatalog.GetCountries(region)
            .SelectMany(GetStationsForCountryCached)
            .ToList();

        var sample = PickRandomSample(pool, count: 24);
        _regionSampleCache[region] = sample;
        return sample;
    }

    private List<RadioStation> GetOrCreateCountrySample(CountryItem country)
    {
        var key = country.CountryCode;
        if (_countrySampleCache.TryGetValue(key, out var cached))
            return cached;

        var pool = GetStationsForCountryCached(country);
        var sample = PickRandomSample(pool, count: 20);
        _countrySampleCache[key] = sample;
        return sample;
    }

    private List<RadioStation> GetStationsForCountryCached(CountryItem country)
    {
        var key = country.CountryCode;
        if (_countryStationsCache.TryGetValue(key, out var cached))
            return cached;

        var stations = new List<RadioStation>();
        _countryStationsCache[key] = stations;
        return stations;
    }

    private IEnumerable<StateGroup> GetStatesForCountry(CountryItem country)
    {
        var stations = GetStationsForCountryCached(country);
        return stations
            .GroupBy(s => s.DisplayState, StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(g => g.Key == "Unspecified / General" ? 1 : 0)
            .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new StateGroup(
                StateName: g.Key,
                Stations: g.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList()));
    }







}