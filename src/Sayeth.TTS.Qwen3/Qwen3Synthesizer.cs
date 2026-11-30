using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace Sayeth.TTS.Qwen3;

public sealed record Qwen3Request(string Text, string Speaker, string Language, string? Instruct);

/// <param name="device">The GGML device the failing operation ran on, when known.</param>
public sealed class Qwen3Exception(string message, string? device = null, Exception? inner = null)
    : Exception(message, inner)
{
    public string? Device { get; } = device;
}

public delegate void AudioChunkHandler(ReadOnlySpan<float> samples);

/// <summary>
/// One loaded qwentts.cpp context (talker + codec on one GGML device).
/// Synthesis streams audio through a callback and is serialized per
/// context; Dispose waits for an in-flight synthesis, which must be
/// cancelled first or it runs to completion.
/// </summary>
internal sealed unsafe class Qwen3Synthesizer : IDisposable
{
    public const int SampleRate = 24000;

    private readonly object _gate = new();
    private nint _ctx;

    // qt_init logs the device it picked on the calling thread; there is no
    // ABI entry to query it afterwards
    [ThreadStatic] private static string? t_loadedDevice;
    // qt_last_error is thread-local, and synthesis failures are raised on the
    // library's worker thread, so the caller's copy is empty; the same
    // failure is also logged at error level, which is captured here instead
    private static volatile string? s_lastLoggedError;
    private static int s_logHookInstalled;

    public string Device { get; }
    public string DeviceDescription { get; }
    public bool OnGpu => !IsCpu(Device);
    public string ModelType { get; }
    public IReadOnlyList<string> Speakers { get; }
    public IReadOnlyList<string> Languages { get; }

    /// <param name="device">GGML device name (CUDA0, Vulkan0, CPU...); null picks the best available.</param>
    public Qwen3Synthesizer(string talkerPath, string codecPath, string? device = null)
    {
        InstallLogHook();

        var talker = Utf8(talkerPath);
        var codec = Utf8(codecPath);
        var deviceName = Utf8(device);
        try
        {
            Qwen3Native.InitParams p;
            Qwen3Native.InitDefaultParams(&p);
            p.TalkerPath = talker;
            p.CodecPath = codec;
            p.Device = deviceName;

            t_loadedDevice = null;
            s_lastLoggedError = null;
            _ctx = Qwen3Native.Init(&p);
            if (_ctx == 0)
                throw new Qwen3Exception($"Qwen3-TTS failed to load: {LastError()}", device ?? t_loadedDevice);
            Device = device ?? t_loadedDevice ?? "unknown";
        }
        finally
        {
            Free(talker);
            Free(codec);
            Free(deviceName);
        }

        ModelType = Qwen3Native.FromUtf8(Qwen3Native.ModelType(_ctx)) ?? "";
        Speakers = ReadList(Qwen3Native.SpeakerCount(_ctx), i => (nint)Qwen3Native.SpeakerName(_ctx, i));
        Languages = ReadList(Qwen3Native.LanguageCount(_ctx), i => (nint)Qwen3Native.LanguageName(_ctx, i));
        DeviceDescription = Describe(Device);
    }

    /// <summary>
    /// Synthesizes one utterance, passing audio (mono float, 24 kHz) to
    /// <paramref name="onChunk"/> as it is generated. onChunk runs on the
    /// library's worker thread and must not block. Throws
    /// OperationCanceledException when <paramref name="ct"/> fires; the
    /// library checks it once per audio frame (~80 ms).
    /// </summary>
    /// <param name="maxFrames">Cap on generated audio frames (12.5 per second); by default scaled to the text length.</param>
    public void Synthesize(Qwen3Request request, AudioChunkHandler onChunk, CancellationToken ct, int? maxFrames = null)
    {
        ct.ThrowIfCancellationRequested();

        var state = new CallbackState(onChunk, ct);
        var handle = GCHandle.Alloc(state);
        var text = Utf8(request.Text);
        var lang = Utf8(request.Language);
        var speaker = Utf8(request.Speaker);
        var instruct = Utf8(request.Instruct);
        try
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_ctx == 0, this);

                Qwen3Native.TtsParams p;
                Qwen3Native.TtsDefaultParams(&p);
                p.Text = text;
                p.Lang = lang;
                p.Speaker = speaker;
                p.Instruct = instruct;
                p.MaxNewTokens = maxFrames ?? MaxFrames(request.Text);
                p.Cancel = &OnCancel;
                p.CancelUserData = GCHandle.ToIntPtr(handle);
                p.OnChunk = &OnChunk;
                p.OnChunkUserData = GCHandle.ToIntPtr(handle);

                Qwen3Native.Audio audio = default;
                s_lastLoggedError = null;
                var status = Qwen3Native.Synthesize(_ctx, &p, &audio);
                Qwen3Native.AudioFree(&audio);

                if (state.Failure != null) ExceptionDispatchInfo.Throw(state.Failure);
                if (status == Qwen3Native.StatusCancelled) throw new OperationCanceledException(ct);
                if (status == Qwen3Native.StatusOutOfMemory)
                    throw new Qwen3Exception($"Qwen3-TTS ran out of memory: {LastError()}", Device);
                if (status != Qwen3Native.StatusOk)
                    throw new Qwen3Exception($"Qwen3-TTS synthesis failed ({status}): {LastError()}", Device);
            }
        }
        finally
        {
            handle.Free();
            Free(text);
            Free(lang);
            Free(speaker);
            Free(instruct);
        }
    }

    /// <summary>
    /// The library's default budget is 2048 codec frames (~2.7 minutes); a
    /// sampling glitch that never emits end-of-speech would hold the GPU that
    /// long. Speech runs ~1 frame per Latin character and ~3 per CJK one, so
    /// this leaves ample headroom for any real line.
    /// </summary>
    internal static int MaxFrames(string text) => Math.Clamp(96 + 4 * text.Length, 96, 2048);

    private sealed class CallbackState(AudioChunkHandler onChunk, CancellationToken token)
    {
        public readonly AudioChunkHandler OnChunk = onChunk;
        public readonly CancellationToken Token = token;
        public Exception? Failure;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnCancel(nint userData)
    {
        var state = (CallbackState)GCHandle.FromIntPtr(userData).Target!;
        return state.Token.IsCancellationRequested ? (byte)1 : (byte)0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnChunk(float* samples, int count, nint userData)
    {
        var state = (CallbackState)GCHandle.FromIntPtr(userData).Target!;
        if (state.Token.IsCancellationRequested) return 0;
        try
        {
            state.OnChunk(new ReadOnlySpan<float>(samples, count));
            return 1;
        }
        catch (Exception ex)
        {
            // An exception must not unwind into native code; returning 0
            // aborts the synthesis and Synthesize rethrows it
            state.Failure = ex;
            return 0;
        }
    }

    private static void InstallLogHook()
    {
        if (Interlocked.Exchange(ref s_logHookInstalled, 1) == 0)
            Qwen3Native.LogSet(&OnLog, 0);
    }

    // Replaces the library's default stderr logging, which would otherwise
    // fill the console host with load diagnostics
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnLog(int level, byte* message, nint userData)
    {
        try
        {
            var text = Qwen3Native.FromUtf8(message);
            if (text == null) return;

            const string deviceMarker = "Talker backend: ";
            var at = text.IndexOf(deviceMarker, StringComparison.Ordinal);
            if (at >= 0)
            {
                var rest = text[(at + deviceMarker.Length)..];
                var end = rest.IndexOf(' ');
                t_loadedDevice = end < 0 ? rest : rest[..end];
            }

            if (level >= Qwen3Native.LogError)
                s_lastLoggedError = text;
            if (level >= Qwen3Native.LogWarn)
                Trace.WriteLine($"[qwentts] {text}");
        }
        catch
        {
            // Never let an exception escape into native code
        }
    }

    public static bool IsCpu(string device) => device.StartsWith("CPU", StringComparison.OrdinalIgnoreCase);

    /// <summary>A GGML device name as players read it, e.g. "NVIDIA GeForce RTX 4090 (Vulkan0)".</summary>
    public static string Describe(string device)
    {
        if (IsCpu(device)) return "CPU";
        var name = Utf8(device);
        try
        {
            var dev = Qwen3Native.DeviceByName(name);
            var description = dev == 0 ? null : Qwen3Native.FromUtf8(Qwen3Native.DeviceDescription(dev));
            return string.IsNullOrWhiteSpace(description) ? device : $"{description} ({device})";
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return device;
        }
        finally
        {
            Free(name);
        }
    }

    private static IReadOnlyList<string> ReadList(int count, Func<int, nint> item)
    {
        var list = new List<string>(Math.Max(count, 0));
        for (var i = 0; i < count; i++)
        {
            var s = Qwen3Native.FromUtf8((byte*)item(i));
            if (s != null) list.Add(s);
        }
        return list;
    }

    private static string LastError() =>
        Qwen3Native.FromUtf8(Qwen3Native.LastError()) is { Length: > 0 } error ? error
        : s_lastLoggedError ?? "unknown error";

    private static byte* Utf8(string? s) => s == null ? null : (byte*)Marshal.StringToCoTaskMemUTF8(s);

    private static void Free(byte* s)
    {
        if (s != null) Marshal.FreeCoTaskMem((nint)s);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_ctx == 0) return;
            Qwen3Native.Free(_ctx);
            _ctx = 0;
        }
    }
}
