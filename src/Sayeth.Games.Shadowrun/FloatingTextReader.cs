namespace Sayeth.Games.Shadowrun;

/// <summary>Reads speech bubbles over characters, and descriptions that appear over things.</summary>
internal sealed class FloatingTextReader(MonoReader mono, CharacterReader characters)
{
    private Dictionary<uint, float> _shown = [];

    public List<ShadowrunLine> TakeNew()
    {
        var popups = mono.Static("PopupManager", "_instance");
        if (!mono.IsAlive(popups))
        {
            _shown = [];
            return [];
        }

        var bubbles = mono.Items(popups, "SpeechBubbleList");
        var descriptions = mono.Items(popups, "GMTextList");
        // Several texts over one character take turns
        var waiting = bubbles.Concat(descriptions).Select(text => mono.Object(text, "queuedChild")).ToHashSet();

        var lines = new List<ShadowrunLine>();
        var shown = new Dictionary<uint, float>();
        foreach (var text in bubbles.Concat(descriptions))
        {
            if (waiting.Contains(text) || mono.Fraction(text, "delayTime") > 0) continue;

            // The game reuses these objects; the time left then starts over
            var timeLeft = mono.Fraction(text, "lifetime");
            shown[text] = timeLeft;
            if (_shown.TryGetValue(text, out var before) && timeLeft <= before) continue;

            var label = mono.Text(mono.Object(text, "label"), "mText");
            lines.Add(bubbles.Contains(text)
                ? new ShadowrunLine(ShadowrunLineKind.Remark, label, characters.Describe(characters.Under(mono.Object(text, "rootTransform"))))
                : new ShadowrunLine(ShadowrunLineKind.Narration, label));
        }
        _shown = shown;
        return lines;
    }
}
