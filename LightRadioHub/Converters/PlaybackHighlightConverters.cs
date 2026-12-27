using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using LightRadioHub.Models;

namespace LightRadioHub.Converters;

public static class PlaybackHighlightConverters
{
	private static readonly IBrush ActiveBackground = new SolidColorBrush(Color.Parse("#2A3142"));
	private static readonly IBrush ActiveBorder = new SolidColorBrush(Color.Parse("#5B8DEF"));

	public static IMultiValueConverter RowBackground { get; } = new RowHighlightConverter(ActiveBackground);
	public static IMultiValueConverter RowBorderBrush { get; } = new RowHighlightConverter(ActiveBorder);

	private sealed class RowHighlightConverter(IBrush activeBrush) : IMultiValueConverter
	{
		public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
		{
			if (values.Count < 3)
				return null;

			var rowStation = values[0] as RadioStation;
			var nowPlaying = values[1] as RadioStation;
			var isPlaying = values[2] is true;

			var isActive = isPlaying && rowStation is not null && ReferenceEquals(rowStation, nowPlaying);
			return isActive ? activeBrush : null;
		}
	}
	public static IMultiValueConverter IsActiveBadge { get; } = new RowActiveConverter();

	private sealed class RowActiveConverter : IMultiValueConverter
	{
		public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
		{
			if (values.Count < 3)
				return false;

			var rowStation = values[0] as RadioStation;
			var nowPlaying = values[1] as RadioStation;
			var isPlaying = values[2] is true;

			return isPlaying && rowStation is not null && ReferenceEquals(rowStation, nowPlaying);
		}
	}
}

