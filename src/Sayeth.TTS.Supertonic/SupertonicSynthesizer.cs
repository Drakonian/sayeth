using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Sayeth.TTS.Supertonic;

/// <summary>A voice style (speaker embedding) loaded from a Supertonic voice JSON file.</summary>
public class SupertonicStyle
{
    public required float[] Ttl { get; init; }
    public required int[] TtlShape { get; init; }
    public required float[] Dp { get; init; }
    public required int[] DpShape { get; init; }

    public static SupertonicStyle Load(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        var (ttl, ttlShape) = ReadTensor(root.GetProperty("style_ttl"));
        var (dp, dpShape) = ReadTensor(root.GetProperty("style_dp"));
        return new SupertonicStyle { Ttl = ttl, TtlShape = ttlShape, Dp = dp, DpShape = dpShape };
    }

    private static (float[] data, int[] shape) ReadTensor(JsonElement tensor)
    {
        var shape = tensor.GetProperty("dims").EnumerateArray().Select(d => d.GetInt32()).ToArray();
        var data = new List<float>();
        Flatten(tensor.GetProperty("data"), data);
        return (data.ToArray(), shape);
    }

    private static void Flatten(JsonElement element, List<float> into)
    {
        if (element.ValueKind == JsonValueKind.Array)
            foreach (var child in element.EnumerateArray())
                Flatten(child, into);
        else
            into.Add(element.GetSingle());
    }
}

/// <summary>
/// Supertonic 3 inference pipeline ported from the official C# example
/// (supertone-inc/supertonic, MIT): duration predictor -> text encoder ->
/// iterative flow-matching denoiser -> vocoder. Single-utterance (batch=1).
/// </summary>
public sealed class SupertonicSynthesizer : IDisposable
{
    private readonly InferenceSession _durationPredictor;
    private readonly InferenceSession _textEncoder;
    private readonly InferenceSession _vectorEstimator;
    private readonly InferenceSession _vocoder;
    private readonly long[] _unicodeIndexer;
    private readonly int _baseChunkSize;
    private readonly int _chunkCompressFactor;
    private readonly int _latentDim;
    private bool _disposed;

    public int SampleRate { get; }

    public SupertonicSynthesizer(string onnxDir)
    {
        using (var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(onnxDir, "tts.json"))))
        {
            var root = doc.RootElement;
            SampleRate = root.GetProperty("ae").GetProperty("sample_rate").GetInt32();
            _baseChunkSize = root.GetProperty("ae").GetProperty("base_chunk_size").GetInt32();
            _chunkCompressFactor = root.GetProperty("ttl").GetProperty("chunk_compress_factor").GetInt32();
            _latentDim = root.GetProperty("ttl").GetProperty("latent_dim").GetInt32();
        }

        _unicodeIndexer = JsonSerializer.Deserialize<long[]>(
            File.ReadAllText(Path.Combine(onnxDir, "unicode_indexer.json")))
            ?? throw new InvalidDataException("Failed to load unicode_indexer.json");

        var opts = new SessionOptions();
        _durationPredictor = new InferenceSession(Path.Combine(onnxDir, "duration_predictor.onnx"), opts);
        _textEncoder = new InferenceSession(Path.Combine(onnxDir, "text_encoder.onnx"), opts);
        _vectorEstimator = new InferenceSession(Path.Combine(onnxDir, "vector_estimator.onnx"), opts);
        _vocoder = new InferenceSession(Path.Combine(onnxDir, "vocoder.onnx"), opts);
    }

    /// <summary>
    /// Synthesizes speech, chunking long text at sentence boundaries and
    /// joining chunks with a short silence.
    /// </summary>
    public float[] Synthesize(string text, string lang, SupertonicStyle style,
        int totalSteps = 8, float speed = 1.05f, float silenceDuration = 0.3f,
        CancellationToken ct = default)
    {
        // Korean/Japanese pack more speech per character, so chunks are shorter
        int maxLen = (lang == "ko" || lang == "ja") ? 120 : 300;
        var chunks = SupertonicTextProcessor.ChunkText(text, maxLen);
        var result = new List<float>();

        foreach (var chunk in chunks)
        {
            ct.ThrowIfCancellationRequested();
            if (result.Count > 0)
                result.AddRange(new float[(int)(silenceDuration * SampleRate)]);
            result.AddRange(Infer(chunk, lang, style, totalSteps, speed, ct));
        }

        return result.ToArray();
    }

    private float[] Infer(string text, string lang, SupertonicStyle style,
        int totalSteps, float speed, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var processed = SupertonicTextProcessor.Preprocess(text, lang);

        var textIds = new long[processed.Length];
        for (int i = 0; i < processed.Length; i++)
        {
            int codePoint = processed[i];
            if (codePoint < _unicodeIndexer.Length)
                textIds[i] = _unicodeIndexer[codePoint];
        }

        var textIdsTensor = new DenseTensor<long>(textIds, [1, textIds.Length]);
        var textMaskTensor = new DenseTensor<float>(
            Enumerable.Repeat(1.0f, textIds.Length).ToArray(), [1, 1, textIds.Length]);
        var styleTtlTensor = new DenseTensor<float>(style.Ttl, style.TtlShape);
        var styleDpTensor = new DenseTensor<float>(style.Dp, style.DpShape);

        // 1. Duration predictor
        float durationSec;
        using (var dpOutputs = _durationPredictor.Run(new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("text_ids", textIdsTensor),
            NamedOnnxValue.CreateFromTensor("style_dp", styleDpTensor),
            NamedOnnxValue.CreateFromTensor("text_mask", textMaskTensor),
        }))
        {
            durationSec = dpOutputs.First(o => o.Name == "duration").AsTensor<float>().First() / speed;
        }

        // 2. Text encoder
        DenseTensor<float> textEmbTensor;
        using (var encOutputs = _textEncoder.Run(new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("text_ids", textIdsTensor),
            NamedOnnxValue.CreateFromTensor("style_ttl", styleTtlTensor),
            NamedOnnxValue.CreateFromTensor("text_mask", textMaskTensor),
        }))
        {
            var emb = encOutputs.First(o => o.Name == "text_emb").AsTensor<float>();
            textEmbTensor = new DenseTensor<float>(emb.ToArray(), emb.Dimensions.ToArray());
        }

        // 3. Iterative denoising from gaussian noise
        int chunkSize = _baseChunkSize * _chunkCompressFactor;
        int wavLen = (int)(durationSec * SampleRate);
        int latentLen = (wavLen + chunkSize - 1) / chunkSize;
        if (latentLen < 1) latentLen = 1;
        int latentDim = _latentDim * _chunkCompressFactor;

        var xt = SampleGaussianNoise(latentDim * latentLen);
        var latentMaskTensor = new DenseTensor<float>(
            Enumerable.Repeat(1.0f, latentLen).ToArray(), [1, 1, latentLen]);
        var totalStepTensor = new DenseTensor<float>(new[] { (float)totalSteps }, [1]);

        for (int step = 0; step < totalSteps; step++)
        {
            ct.ThrowIfCancellationRequested();

            using var stepOutputs = _vectorEstimator.Run(new List<NamedOnnxValue>
            {
                NamedOnnxValue.CreateFromTensor("noisy_latent",
                    new DenseTensor<float>(xt, [1, latentDim, latentLen])),
                NamedOnnxValue.CreateFromTensor("text_emb", textEmbTensor),
                NamedOnnxValue.CreateFromTensor("style_ttl", styleTtlTensor),
                NamedOnnxValue.CreateFromTensor("text_mask", textMaskTensor),
                NamedOnnxValue.CreateFromTensor("latent_mask", latentMaskTensor),
                NamedOnnxValue.CreateFromTensor("total_step", totalStepTensor),
                NamedOnnxValue.CreateFromTensor("current_step",
                    new DenseTensor<float>(new[] { (float)step }, [1])),
            });
            xt = stepOutputs.First(o => o.Name == "denoised_latent").AsTensor<float>().ToArray();
        }

        // 4. Vocoder
        using var vocoderOutputs = _vocoder.Run(new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("latent",
                new DenseTensor<float>(xt, [1, latentDim, latentLen])),
        });
        var wav = vocoderOutputs.First(o => o.Name == "wav_tts").AsTensor<float>().ToArray();

        // Trim the chunk-padding tail beyond the predicted duration
        if (wavLen > 0 && wavLen < wav.Length)
            Array.Resize(ref wav, wavLen);
        return wav;
    }

    private static float[] SampleGaussianNoise(int count)
    {
        var random = new Random();
        var noise = new float[count];
        for (int i = 0; i < count; i++)
        {
            double u1 = 1.0 - random.NextDouble();
            double u2 = 1.0 - random.NextDouble();
            noise[i] = (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
        }
        return noise;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _durationPredictor.Dispose();
        _textEncoder.Dispose();
        _vectorEstimator.Dispose();
        _vocoder.Dispose();
    }
}
