using Sayeth.Core.Config;

namespace Sayeth.App.Input;

internal readonly record struct KeyStroke(KeyCombo Key, bool IsDown);
