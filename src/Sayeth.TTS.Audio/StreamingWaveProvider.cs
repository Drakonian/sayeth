using NAudio.Wave;

namespace Sayeth.TTS.Audio;

/// <summary>
/// 16-bit mono PCM fed incrementally by a streaming synthesizer. While the
/// stream is open an empty buffer reads as silence, so the output device
/// keeps running through a synthesis hiccup; once completed, the remaining
/// audio drains and the next read returns 0, which ends playback.
/// </summary>
internal sealed class StreamingWaveProvider(int sampleRate) : IWaveProvider
{
    private readonly object _lock = new();
    private readonly Queue<byte[]> _chunks = new();
    private int _headOffset;
    private bool _completed;

    public WaveFormat WaveFormat { get; } = new(sampleRate, 16, 1);

    public void Add(byte[] pcm16)
    {
        if (pcm16.Length == 0) return;
        lock (_lock) _chunks.Enqueue(pcm16);
    }

    public void Complete()
    {
        lock (_lock) _completed = true;
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        lock (_lock)
        {
            var written = 0;
            while (written < count && _chunks.Count > 0)
            {
                var head = _chunks.Peek();
                var take = Math.Min(head.Length - _headOffset, count - written);
                Buffer.BlockCopy(head, _headOffset, buffer, offset + written, take);
                written += take;
                _headOffset += take;
                if (_headOffset == head.Length)
                {
                    _chunks.Dequeue();
                    _headOffset = 0;
                }
            }

            if (written < count && !_completed)
            {
                Array.Clear(buffer, offset + written, count - written);
                written = count;
            }
            return written;
        }
    }
}
