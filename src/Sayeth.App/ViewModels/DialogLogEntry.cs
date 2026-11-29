using Sayeth.Core.TTS;

namespace Sayeth.App.ViewModels;

public record DialogLogEntry(string Time, string Text, VoiceType Voice, string Detail)
{
    public string RoleLabel => Voice switch
    {
        VoiceType.Male => "Male voice",
        VoiceType.Female => "Female voice",
        VoiceType.Protagonist => "Your character",
        _ => "Narrator"
    };
}
