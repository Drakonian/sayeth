# Shadowrun: Dragonfall

The adapter is `src/Sayeth.Games.Shadowrun`. Its `MonoReader` is the starting point for other Unity games that run on Mono.

The game is a 32-bit Unity 4.3 program, so its code runs on Mono, which keeps the names of all
classes and fields in memory. `MonoReader` goes from the loaded assemblies to the class table of
`Assembly-CSharp`, and from there reads any object by field name. The offsets of Mono's own
structures were taken from the functions `mono.dll` exports. That file has no address
randomization and loads at `0x10000000`; the reader checks its PE timestamp and refuses other
builds. Names it can't find read as empty, so a changed game gives silence.

A poll takes about 0.2 ms, with one longer look (some 20 ms) when new classes have been loaded.

- **New lines.** `ConversationManager.currentNode` is the current line. A line that leads back to
  itself keeps its node, but the game creates new answer objects, so a change of the first answer
  counts too.
- **Half-finished changes.** The game sets the node before the text. Between two lines the window
  has no answers and doesn't wait for the Continue button, and text must read the same in two
  looks, 50 ms apart, before it is reported. A line clicked away sooner than that is not spoken.
- **Speaker.** A line can name its speaker by id or tag; otherwise it is the window's owner.
  `Player.thisGender` comes from the character's model. Where it has none, the portrait's name
  tells: `npc_humanfemale_alicesim`.
- **Description.** The game colours what its narrator says and `ShadowrunText` splits by those
  marks: `{{EDD085}}[Monika raises her arm.]{{-}}`. A few lines have a second opening mark in place
  of the closing one. An answer's requirement, `(Etiquette: Academic)`, has its own colours and is
  left out.
- **Picked answers.** They stay on screen for half a second. The reply is held back and
  spoken together with the line that follows, which would otherwise interrupt it.
- **Other texts.** Loading screens, titles over the scene and the ending go to the Narrator.
  Speech bubbles are reused objects, so a new one shows by its remaining time going up. They are
  skipped while a conversation or a title is on the screen.
- **Old objects.** Unity objects outlive their scene on the .NET side; their native pointer
  is then zero.
