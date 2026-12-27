/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using SharpDX;
using SharpDX.Multimedia;
using SharpDX.XAudio2;
using System.Threading;
using System.IO;
using NVorbis;
namespace BPCSharedComponent.ExtendedAudio
{
	/// <summary>
	/// Buffers and plays Ogg Vorbis data.
	/// </summary>
	public class OggBuffer : IDisposable
	{
		public enum Status
		{
			stopped,
			playing
		}
		private const int minimumNumberOfBuffers = 5;
		private const short bitsPerSample = 16;
		private readonly XAudio2 device; // Borrowed. Only the owner shuts down the engine.
		private readonly string[] fileNames;
		private readonly object playback = new object();
		private Thread worker;
		private volatile bool stopNow;
		private volatile Status m_status;
		private bool disposed;

		public Status status
		{
			get { return m_status; }
		}

		public OggBuffer(XAudio2 device, string[] fileNames)
		{
			this.fileNames = fileNames;
			this.device = device;
		}

		public void stopOgg()
		{
			lock (playback) {
				if (worker == null)
					return;
				stopNow = true;
				worker.Join();
				worker = null;
			}
		}

		public void Dispose()
		{
			lock (playback) {
				disposed = true;
				stopOgg();
			}
		}

		public bool isPlaying()
		{
			return status == Status.playing;
		}

		public void play(bool loop)
		{
			lock (playback) {
				if (disposed)
					throw new ObjectDisposedException(nameof(OggBuffer));
				stopOgg();
				stopNow = false;
				var started = new TaskCompletionSource<bool>();
				Thread next = new Thread(() => process(loop, started));
				DSound.registerPlayback(device, this);
				m_status = Status.playing;
				try {
					next.Start();
					worker = next;
				}
				catch {
					DSound.unregisterPlayback(this);
					m_status = Status.stopped;
					throw;
				}
				started.Task.GetAwaiter().GetResult();
			}
		}

		public void play()
		{
			play(false);
		}

		private void process(bool loop, TaskCompletionSource<bool> started)
		{
			SourceVoice voice = null;
			var queued = new Queue<DataStream>();
			Exception failure = null;
			try {
				if (fileNames == null || fileNames.Length == 0)
					throw new ArgumentException("Ogg playback requires at least one track.");
				for (int i = 0; i < fileNames.Length && !stopNow; i++) {
					// Keep ownership of the file even if decoder construction fails.
					using (var file = File.OpenRead(fileNames[i]))
					using (var reader = new VorbisReader(file, false)) {
						if (i == 0) {
							var format = new WaveFormat(reader.SampleRate, bitsPerSample, reader.Channels);
							voice = new SourceVoice(device, format, false);
						}
						// A playlist plays its intro tracks once and repeats the final track.
						bool repeat = fileNames.Length == 1 ? loop : i == fileNames.Length - 1;
						streamTrack(reader, voice, queued, repeat, started);
					}
				}
			}
			catch (Exception error) {
				failure = error;
			}
			finally {
				// DestroyVoice waits for XAudio2 to finish reading the submitted memory.
				if (voice != null) {
					voice.DestroyVoice();
					voice.Dispose();
				}
				while (queued.Count > 0)
					queued.Dequeue().Dispose();
				DSound.unregisterPlayback(this);
				m_status = Status.stopped;
				if (failure != null && !started.TrySetException(failure))
					System.Diagnostics.Trace.TraceError("Ogg playback failed: {0}", failure);
			}
		}

		private void streamTrack(VorbisReader reader, SourceVoice voice, Queue<DataStream> queued,
			bool repeat, TaskCompletionSource<bool> started)
		{
			float[] samples = new float[reader.Channels * reader.SampleRate / 5];
			bool end = false;
			while (!stopNow) {
				int remaining = voice.State.BuffersQueued;
				while (queued.Count > remaining)
					queued.Dequeue().Dispose();
				if (!end && remaining < minimumNumberOfBuffers) {
					for (int n = 0; n < minimumNumberOfBuffers && !stopNow; n++) {
						int count = reader.ReadSamples(samples, 0, samples.Length);
						if (count == 0 && repeat) {
							reader.DecodedPosition = 0;
							count = reader.ReadSamples(samples, 0, samples.Length);
						}
						if (count == 0) {
							end = true;
							break;
						}
						short[] pcm = new short[count];
						for (int j = 0; j < count; j++)
							pcm[j] = (short)(samples[j] * 32767);
						var stream = DataStream.Create(pcm, true, false);
						queued.Enqueue(stream);
						voice.SubmitSourceBuffer(new AudioBuffer {
							Stream = stream, Flags = BufferFlags.None, AudioBytes = (int)stream.Length
						}, null);
					}
				}
				if (!started.Task.IsCompleted) {
					voice.Start();
					started.SetResult(true);
				}
				if (end && queued.Count == 0)
					return;
				Thread.Sleep(10);
			}
		}
	}
}
