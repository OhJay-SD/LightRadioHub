using System;
using LibVLCSharp.Shared;

namespace LightRadioHub.Services;

public sealed class AudioPlayerService : IDisposable
{
	private readonly LibVLC _libVlc;
	private readonly MediaPlayer _mediaPlayer;
	private Media? _currentMedia;
	private bool _disposed;
	private readonly object _syncLock = new();
	
	public AudioPlayerService()
	{
		Core.Initialize();
		_libVlc = new LibVLC("--no-video", "--verbose=2");
		_mediaPlayer = new MediaPlayer(_libVlc);
		Volume = 75;

		_mediaPlayer.EncounteredError += OnMediaPlayerEncounteredError;
		_mediaPlayer.Playing += OnMediaPlayerPlaying;
		_mediaPlayer.Stopped += OnMediaPlayerStopped;
//		_mediaPlayer.Opening += (_, _) => Console.WriteLine("[LibVLC] MediaPlayer Opening");
//		_mediaPlayer.EndReached += (_, _) => Console.WriteLine("[LibVLC] MediaPlayer EndReached");
		_libVlc.Log += OnLibVlcLog;
	}

	private static void OnMediaPlayerEncounteredError(object? sender, EventArgs e)
	{
		Console.WriteLine("[LibVLC] MediaPlayer EncounteredError");
	}

	private static void OnMediaPlayerPlaying(object? sender, EventArgs e)
	{
		Console.WriteLine("[LibVLC] MediaPlayer Playing");
	}

	private static void OnMediaPlayerStopped(object? sender, EventArgs e)
	{
		Console.WriteLine("[LibVLC] MediaPlayer Stopped");
	}

	private static void OnLibVlcLog(object? sender, LogEventArgs e)
	{
		if (e.Level >= LogLevel.Warning)
		{
			Console.WriteLine($"[LibVLC {e.Level}] {e.Module}: {e.Message}");
		}
	}

	public bool IsPlaying => _mediaPlayer.IsPlaying;

		public int Volume
		{
			get => _mediaPlayer.Volume;
			set => _mediaPlayer.Volume = Math.Clamp(value, 0, 100);
		}

		public void Play(string streamUrl)
		{

			if (string.IsNullOrWhiteSpace(streamUrl) ||
			    !Uri.TryCreate(streamUrl.Trim(), UriKind.Absolute, out Uri? uri))
				return;
			
			Media? nextMedia = null;
			lock (_syncLock)
			{
				ObjectDisposedException.ThrowIf(_disposed, this);

				if (_mediaPlayer.IsPlaying)
				{
					_mediaPlayer.Stop();
				}
				_currentMedia?.Dispose();
				_currentMedia = new Media(_libVlc, uri.AbsoluteUri, FromType.FromLocation);
				_mediaPlayer.Play(_currentMedia);
				_currentMedia = nextMedia;
			}

		}

		public void Stop()
		{
			lock (_syncLock)
			{
				if (_disposed)
				    return;
				
				_mediaPlayer.Stop();
			}
		}

		public void Dispose()
		{
			lock (_syncLock)
			{
				if (_disposed)
					return;
			
				_disposed = true;
				_mediaPlayer.Stop();
				_currentMedia?.Dispose();
				_currentMedia = null;
				_mediaPlayer.Dispose();
				_libVlc.Dispose();
			}
		}
		
}