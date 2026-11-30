using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Sayeth.TTS.Qwen3;

/// <summary>
/// P/Invoke surface of qwentts.cpp's public C ABI (src/qwen.h). Structs are
/// blittable mirrors of the C layouts — strings are UTF-8 pointers, C bools
/// are bytes — and Qwen3NativeLayoutTests pins their sizes and offsets to
/// the values the C compiler reports, so a header change cannot silently
/// shift a field.
/// </summary>
internal static unsafe partial class Qwen3Native
{
    private const string Lib = "qwen";

    /// <summary>QT_ABI_VERSION of the qwen.h these bindings were written against.</summary>
    public const int AbiVersion = 6;

    public const int StatusOk = 0;
    public const int StatusOutOfMemory = -4;
    public const int StatusCancelled = -5;

    public const int LogWarn = 2;
    public const int LogError = 3;

    [StructLayout(LayoutKind.Sequential)]
    public struct InitParams
    {
        public int AbiVersion;
        public byte* TalkerPath;
        public byte* CodecPath;
        public byte UseFlashAttention;
        public byte ClampFp16;
        public int MaxBatch;
        public float CodecChunkSec;
        public byte* Device;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TtsParams
    {
        public int AbiVersion;
        public byte* Text;
        public byte* Lang;
        public byte* Instruct;
        public byte* Speaker;
        public float* RefAudio24k;
        public int RefNSamples;
        public byte* RefText;
        public long Seed;
        public int MaxNewTokens;
        public float Temperature;
        public int TopK;
        public float TopP;
        public float RepetitionPenalty;
        public float SubtalkerTemperature;
        public int SubtalkerTopK;
        public float SubtalkerTopP;
        public byte* DumpDir;
        public delegate* unmanaged[Cdecl]<nint, byte> Cancel;
        public nint CancelUserData;
        public delegate* unmanaged[Cdecl]<float*, int, nint, byte> OnChunk;
        public nint OnChunkUserData;
        public float* RefSpkEmb;
        public int RefSpkDim;
        public int* RefCodes;
        public int RefT;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Audio
    {
        public float* Samples;
        public int NSamples;
        public int SampleRate;
        public int Channels;
    }

    [LibraryImport(Lib, EntryPoint = "qt_version")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial byte* Version();

    [LibraryImport(Lib, EntryPoint = "qt_last_error")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial byte* LastError();

    [LibraryImport(Lib, EntryPoint = "qt_init_default_params")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void InitDefaultParams(InitParams* p);

    [LibraryImport(Lib, EntryPoint = "qt_init")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial nint Init(InitParams* p);

    [LibraryImport(Lib, EntryPoint = "qt_free")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void Free(nint ctx);

    [LibraryImport(Lib, EntryPoint = "qt_tts_default_params")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void TtsDefaultParams(TtsParams* p);

    [LibraryImport(Lib, EntryPoint = "qt_synthesize")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int Synthesize(nint ctx, TtsParams* p, Audio* output);

    [LibraryImport(Lib, EntryPoint = "qt_audio_free")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void AudioFree(Audio* audio);

    [LibraryImport(Lib, EntryPoint = "qt_n_speakers")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int SpeakerCount(nint ctx);

    [LibraryImport(Lib, EntryPoint = "qt_speaker_name")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial byte* SpeakerName(nint ctx, int index);

    [LibraryImport(Lib, EntryPoint = "qt_n_languages")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int LanguageCount(nint ctx);

    [LibraryImport(Lib, EntryPoint = "qt_language_name")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial byte* LanguageName(nint ctx, int index);

    [LibraryImport(Lib, EntryPoint = "qt_model_type")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial byte* ModelType(nint ctx);

    [LibraryImport(Lib, EntryPoint = "qt_log_set")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void LogSet(delegate* unmanaged[Cdecl]<int, byte*, nint, void> callback, nint userData);

    // Not part of qwen.h: ggml's device registry, used only to turn the
    // device name qwentts.cpp logs ("CUDA0") into a readable description
    [LibraryImport("ggml", EntryPoint = "ggml_backend_dev_by_name")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial nint DeviceByName(byte* name);

    [LibraryImport("ggml-base", EntryPoint = "ggml_backend_dev_description")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial byte* DeviceDescription(nint device);

    public static string? FromUtf8(byte* s) => s == null ? null : Marshal.PtrToStringUTF8((nint)s);
}
