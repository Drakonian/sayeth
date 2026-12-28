namespace Sayeth.Games.Shadowrun;

public class ShadowrunConfig
{
    public string GameName { get; set; } = "Shadowrun: Dragonfall - Director's Cut";

    public string ProcessName { get; set; } = "Dragonfall";

    // Off by default, as in the other games: the player has just read the answer they clicked
    public bool ReadPlayerChoices { get; set; } = false;
}
