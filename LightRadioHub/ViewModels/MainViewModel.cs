using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightRadioHub.Models;
using LightRadioHub.Services;

namespace LightRadioHub.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly Random _rng = new();

    // Session caches so revisiting a region or country reuses its sample
    private readonly Dictionary<string, List<RadioStation>> _regionSampleCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<RadioStation>> _countrySampleCache = new(StringComparer.OrdinalIgnoreCase);

    // Master stations loaded per country during the session so state/city picks
    // filter locally without extra network round-trips.
    private readonly Dictionary<string, List<RadioStation>> _countryStationsCache = new(StringComparer.OrdinalIgnoreCase);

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
    private CountryItem? _selectedCountry;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RightPaneHeader))]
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
    [ObservableProperty]
    private RadioStation? _nowPlayingStation;

    [ObservableProperty]
    private bool _isPlaying;

    // Cascade Hooks
    partial void OnSelectedRegionChanged(string? value)
    {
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

        // Load states/cities for the newly selected country
        foreach (var state in GetStatesForCountry(value))
        {
            States.Add(state);
        }

        // Switch right pane to this country's session sample
        ReplaceDisplayedStations(GetOrCreateCountrySample(value));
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
            .Where(s => string.Equals(s.State?.Trim(), value.StateName.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();

        ReplaceDisplayedStations(filtered);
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

    // Playback Commands (Explicit User Action Only) 
    [RelayCommand]
    private void PlayStation(RadioStation? station)
    {
        if (station is null)
            return;

        NowPlayingStation = station;
        IsPlaying = true;
        // Audio service call goes here
    }

    [RelayCommand]
    private void StopPlayback()
    {
        IsPlaying = false;
        // Audio service stop call goes here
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

        // Wire your Radio Browser client call here when ready; keep an empty list
        // as a safe fallback until data is fetched.
        var stations = new List<RadioStation>();
        _countryStationsCache[key] = stations;
        return stations;
    }

    private IEnumerable<StateGroup> GetStatesForCountry(CountryItem country)
    {
        var stations = GetStationsForCountryCached(country);
        return stations
            .Where(s => !string.IsNullOrWhiteSpace(s.State))
            .GroupBy(s => s.State.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new StateGroup(g.Key, g.ToList()))
            .OrderBy(sg => sg.StateName, StringComparer.CurrentCultureIgnoreCase);
    }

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
}