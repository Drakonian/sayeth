using Sayeth.Core.TTS;

namespace Sayeth.Core.GameData;

/// <summary>
/// Reads the characters' genders from the game's files in the background. If
/// the game can't be found yet, waits for it to be started.
/// </summary>
/// <typeparam name="TKey">What identifies a character in the game: a name, or an id.</typeparam>
public sealed class GameVoiceLoader<TKey> : IDisposable
{
    private readonly CancellationTokenSource _cts = new();

    public Task Completion { get; }

    public GameVoiceLoader(
        Func<string?> findGame,
        Func<string, CancellationToken, IReadOnlyDictionary<TKey, VoiceType>> read,
        Action<IReadOnlyDictionary<TKey, VoiceType>> apply,
        Action<string>? onStatus = null,
        int retryMs = 5000)
    {
        var ct = _cts.Token;
        Completion = Task.Run(async () =>
        {
            try
            {
                string? folder;
                while ((folder = findGame()) == null)
                    await Task.Delay(retryMs, ct);

                var found = read(folder, ct);
                ct.ThrowIfCancellationRequested();
                apply(found);
                onStatus?.Invoke($"Character voices: {found.Count} characters read from the game files");
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                onStatus?.Invoke($"Could not read character genders from the game files ({ex.Message})");
            }
        });
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
