using System;
using Avalonia.Controls;
using Avalonia.Input;
using LightRadioHub.Models;
using LightRadioHub.ViewModels;

namespace LightRadioHub.Views;

public partial class MainWindow : Window
{
	public MainWindow()
	{
		InitializeComponent();
	}

	private void StationListBox_DoubleTapped(object? sender, TappedEventArgs e)
	{
		if (DataContext is not MainWindowViewModel vm)
			return;

		if (sender is ListBox { SelectedItem: RadioStation station })
		{
			vm.PlayStationCommand.Execute(station);
		}
	}
	private void OnVolumeSliderWheelChanged(object? sender, PointerWheelEventArgs e)
	{
		if (DataContext is not MainWindowViewModel vm)
			return;

		const int step = 5;
		var delta = Math.Sign(e.Delta.Y) * step;
		if (delta == 0)
			return;

		vm.Volume = Math.Clamp(vm.Volume + delta, 0, 100);
		e.Handled = true;
	}
}