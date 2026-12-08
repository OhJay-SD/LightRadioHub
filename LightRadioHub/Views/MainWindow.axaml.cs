using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using LightRadioHub.Services;

namespace LightRadioHub.Views;

public partial class MainWindow : Window
{
	private readonly AudioPlayerService _player = new();
	
	public MainWindow()
	{
		InitializeComponent();
	}

	private void OnTestPlayChild(object? sender, RoutedEventArgs e)
	{
		///need live stream URL
		_player.Play("http://lr2mp1.latvijasradio.lv:8002/;");
	}
	private void OnTestStopChild(object? sender, RoutedEventArgs e)
	{
		_player.Stop();
	}

	protected override void OnClosed(EventArgs e)
	{
		_player.Dispose();
		base.OnClosed(e);
	}

}