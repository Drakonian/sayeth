namespace Sayeth.Games.Morrowind.Tests;

public class MorrowindDialogTextTests
{
    private static readonly Dictionary<string, string> Known = new()
    {
        ["pcname"] = "Drakonian", ["pcrace"] = "Breton", ["name"] = "Fargoth", ["nextpcrank"] = "Journeyman"
    };

    [Theory]
    [InlineData("I swear they took my @ring#.", "I swear they took my ring.")]
    [InlineData("Hope the @Imperial#s treated you okay.", "Hope the Imperials treated you okay.")]
    [InlineData("So, %PCName, you're new.", "So, Drakonian, you're new.")]
    [InlineData("%PCRaces like %name.", "Bretons like Fargoth.")]
    [InlineData("You are a %NextPCRank\r\n  now.", "You are a Journeyman now.")]
    [InlineData("Costs 50% more.", "Costs 50% more.")]
    public void ToSpeech_RemovesMarkup_AndFillsPlaceholders(string raw, string expected) =>
        Assert.Equal(expected, MorrowindDialogText.ToSpeech(raw, Known));

    [Theory]
    [InlineData("So, %PCName, you're new.", "So, you're new.")]
    [InlineData("I haven't seen your %PCRace face before.", "I haven't seen your face before.")]
    [InlineData("Welcome, %PCRank.", "Welcome.")]
    [InlineData("Pay %CrimeGoldDiscount now.", "Pay now.")]
    public void ToSpeech_UnknownPlaceholders_AreLeftOut(string raw, string expected) =>
        Assert.Equal(expected, MorrowindDialogText.ToSpeech(raw, new Dictionary<string, string>()));
}
