using System;
using System.Reflection.Metadata.Ecma335;
using LibVLCSharp.Shared;

namespace LightRadioHub.Services;

public sealed class AudioPlayerService : IDisposable
{
	private readonly LibVLC _libVlc;
	private readonly MediaPlayer _mediaPlayer;
	private Media? _currentMedia;
	private bool _disposed;

	public AudioPlayerService()
	{
		Core.Initialize();
		_libVlc = new LibVLC("--no-video");
		_mediaPlayer = new MediaPlayer(_libVlc);
		{
			Volume = 75;
		};
	}

	public bool IsPlaying => _mediaPlayer.IsPlaying;

		public int Volume
		{
			get => _mediaPlayer.Volume;
			set => _mediaPlayer.Volume = Math.Clamp(value, 0, 100);
		}

		public void Play(string streamUrl)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);

			if (string.IsNullOrWhiteSpace(streamUrl) ||
			    !Uri.TryCreate(streamUrl.Trim(), UriKind.Absolute, out Uri? uri))
				return;

			_mediaPlayer.Stop();
			_currentMedia?.Dispose();

			_currentMedia = new Media(_libVlc, uri);
			_mediaPlayer.Play(_currentMedia);
		}

		public void Stop()
		{
			if (_disposed)
				return;
			_mediaPlayer.Stop();
		}

		public void Dispose()
		{
			if (_disposed)
				return;
			
			_disposed = true;
			_mediaPlayer.Stop();
			_currentMedia?.Dispose();
			_mediaPlayer.Dispose();
			_libVlc.Dispose();
		}
		
}