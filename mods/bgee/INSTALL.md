# HearMe Mod Installation for Baldur's Gate: Enhanced Edition

BG:EE doesn't have a built-in dialog log file like NWN1. HearMe uses a small
Lua mod that intercepts dialog text and writes it to a log file.

## Setup Steps

### Step 1: Enable UI Edit Mode (one-time)

Add these lines to `Documents/Baldur's Gate - Enhanced Edition/Baldur.lua`:

```
SetPrivateProfileString('Program Options','Debug Mode','1')
SetPrivateProfileString('Program Options','UI Edit Mode','1')
```

### Step 2: Export UI.MENU (one-time)

Launch BG:EE once and immediately quit. This exports the `UI.MENU` file to:
`<game install>/override/UI.MENU`

### Step 3: Install the HearMe mod

Click "Install HearMe Mod" in the HearMe app, or manually:

1. Copy `M_HM.lua` to `<game install>/override/`
2. The app will automatically patch `UI.MENU` to add dialog logging hooks

### How It Works

The mod patches BG:EE's UI definition file to call `hearme.onDialogText()`
whenever dialog text is displayed. This writes each line to:

```
Documents/Baldur's Gate - Enhanced Edition/hearme_dialog.log
```

HearMe watches this file and speaks the dialog using your configured TTS engine.

### Log Format

```
[2026-03-22 12:00:00] [DIALOG] Imoen: Heya! It's me, Imoen!
[2026-03-22 12:00:00] [REPLY] I will help you.
[2026-03-22 12:00:00] [NARRATOR] The wind howls through the trees.
```

### Compatibility

- Works with BG:EE v2.6+, BG2:EE, and IWD:EE
- May conflict with UI-modifying mods (LeUI, etc.) — install HearMe last
- Does not affect saves or game state
- To uninstall: delete `M_HM.lua` from the override folder
