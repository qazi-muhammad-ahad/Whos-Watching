# Who's Watching? | Windows x64 | 27 December 2026

Version 0.1.0, Unity 6000.6.0f1, Mono, build GUID
`7df5bc010919414da282a1070f02e445`. All peers should use this build
for protocol `whos-watching/lan/18-maps`.

## Play

Extract the entire `Builds/WhosWatching-Windows-x64-20261227.zip`
into an empty folder. Run `WhosWatching.exe` alongside the data folder,
Mono runtime and DLLs. The uncompressed copy is in `Builds/Windows`.

Choose Start Game, Solo Practice, 2v2 and Start Practice. In the ready
room, use the mode button above the roster to switch from classic Arena
to Color Rush or Crate Wars. For 3v3, change the size first and add one
bot per team. The map button cycles through compatible layouts.

| Layout | Color Rush and Crate Wars |
| --- | --- |
| Arena | 2v2 and 3v3 |
| The Crossfire | 2v2 |
| Skybreak | 3v3 |
| The Factory | 2v2 and 3v3 |

Move with WASD, jump with Space and punch with left click. Watching
an ally boosts them. Watching an opponent slows them. In the two points
modes, press F to pick up, Q to drop and hold R facing a nearby carrier
to steal. Hold E facing the lit zone for three seconds before gaze
modifiers. A continuous submission can finish at its original zone after
rotation. The highest score wins and equal totals draw.

- Color Rush fixes A to Blue and B to Red. Collect matching crates or
  steal a rival's crate to recolor it. Each delivery earns one point.
- Crate Wars uses 12 neutral crates worth 1, 3 or 5. Expired and
  unrecoverable crates retire permanently for the round. The round ends
  at the deadline or when no live or unissued crates remain.
- Classic Arena retains checkpoint construction, sabotage, crown and
  overtime on its original layout.

## Rebuild and verify

1. Restore Assets, Packages and ProjectSettings together in an empty
   project directory from the checkpoint below. Include Tools for CLI
   builds. Open with Unity 6000.6.0f1 and Windows build support.
2. Use an empty Builds/Windows output directory. Select **Who's Watching**
   then **Build Standalone Windows (.exe)**. ProjectSetup.Build uses
   StandaloneWindows64 and BuildOptions.None. The sole scene is
   Assets/_WhosWatching/Scenes/Arena.unity. The server selects its
   layout at runtime. Do not regenerate the initial LAN scene.
3. Alternatively, close the Editor and run the first two PowerShell 7
   commands below from the project root. The last two package and verify
   an existing build. Choose a new archive name for each build.

~~~powershell
$editor = 'C:\Program Files\Unity\Hub\Editor\6000.6.0f1\Editor\Unity.exe'
./Tools/Unity.ps1 -UnityEditor $editor -Action Build
./Tools/PackageWindows.ps1 -Archive Builds/LocalRelease.zip
./Tools/PackageWindows.ps1 -Archive Builds/LocalRelease.zip -VerifyOnly
~~~

Packaging excludes Unity's private backup directory and checks every
decompressed entry against its source by SHA-256. All 214 files passed
in the delivery archive and in an independent repack. Attempting to
overwrite the delivery archive failed as expected. ZIP ordering and
Unity build identifiers can change between runs.

| Delivery artifact | SHA-256 |
| --- | --- |
| WhosWatching-Windows-x64-20261227.zip | `AB4DBEAC67EA69F62A2F6F95A13D78C7F17059604A70F8F4C4F2A5ED0878A1AB` |
| WhosWatching.Runtime.dll | `177A9DEA37A67A139D83E3BF10F707A752AADF6AD060544DA8D08F71ADA12E32` |

## Phase 11 verification

The scene and prefab references resolve to NetworkPlayer, NetworkPrefabs,
GazeConfig, Devil and Ghost. No ArenaProbe or SmokeProbe initializer
appeared in the release manifest. The existing Unity build pipeline,
ArenaGameplay, NetworkPlayer and TeamLobby were reused. No package,
gameplay or framework changes were required for QA-07.

The earlier [integration report](ExpansionQA.md) covers 128 passing
EditMode tests, all nine baseline runs, 12 networked mode/layout/size
combinations, classic Arena, ownership races, timers, reset, disconnect,
scene reload and profiling. These used local development players with
controlled positioning and accelerated deadlines.

Standalone release observations used normal Solo Practice bots and the
unmodified round clock at 1920 by 1080.

- The Crossfire, Crate Wars 2v2. The HUD showed 12 crates at start,
  nine remaining after three deliveries and an ally boost of 1.35x.
  Coral won 28 to 8. Ten plus two deliveries accounted for the entire
  supply and the teams scored all 36 available points. Back to Lobby
  retained the roster and selection.
- Skybreak, Color Rush 3v3. Switching modes restored Blue and Red.
  Start stayed disabled until both sides had three players.
  Red won 39 to 27 after five minutes. Both scores matched deliveries
  and the results listed all six players. End Session returned to
  Solo Practice. Starting again produced a fresh Arena 2v2 lobby.

QA-07 passed the local Windows gate. Added Tools/PackageWindows.ps1
and Docs/WindowsRelease.md and updated TASKS.md and Docs/ExpansionQA.md.
No blocking issue remained in these checks.

## Limitations and recovery

End Session after the Skybreak match displayed a raw TransportShutdown
message extending beyond the Solo Practice panel. This cosmetic issue
remains in the release. Start Practice still worked and cleared it.

The first launch was no longer running after a desktop control timeout.
The cause is unknown. A separate diagnostic launch logged unavailable
URP Gaussian and Bokeh depth of field and Panini projection passes.
Those effects may be absent. The diagnostic startup log is separate
from the interactive session. Remote Internet Relay, other GPUs and
human competitive balance were outside the local checks.

The working tree includes changes beyond Git base 57b7748. Use
`Builds/Phase11-57b7748` for the source snapshot, release player,
archive, build report, diagnostic log and EditMode XML. The previous
player remains in `Builds/Windows-PrePhase11`. Phase 10 development
logs and probes are in `Builds/Phase10-57b7748`. Keep these private
backups separate from the playable ZIP.
