# Flameward

A server-side [Kiln](https://github.com/frostdev-ops/kiln) mod for Enshrouded. Each player carries
a burning aura: enemies inside it take a share of their health as damage every second, more the
closer they are, and any pulse can roll a critical hit that kills them outright. Hostile enemies
only by default; wildlife and bosses can be switched on.

It works on dedicated servers and in worlds you play or host from your own game, single player
included. On a server, players who join don't need to install anything.

## How it works

- Once a second, every enemy within the aura's radius takes a percentage of its **maximum health**
  as damage: the most right next to the player, the least at the edge.
- Higher-level enemies resist it: damage drops a little for each level above 1, down to a floor.
- Each pulse can be a **critical hit** that kills the enemy outright.
- The damage counts as the player's own hit: kill credit, experience and loot go to them.
- Walls and terrain block the aura (it needs a line of sight). Companions, summons and farm
  animals are never hit. An enemy inside two players' auras is hit once, by the nearer player.

## Install

Download it from the [GitHub releases](https://github.com/karlb379/Flameward/releases) or from
[Nexus Mods](https://www.nexusmods.com/enshrouded/mods/470). Add the zip to the Kiln launcher's
library, or unzip it into `<server>/kiln/mods/`.
Needs Kiln 0.2.0-dev.32.3 or newer.

## Configuration

Settings are saved to `kiln/config/flameward.json` the first time the mod loads. Edit and save
it while the server runs: changes apply at once.

| Setting | Default | What it does |
|---|---|---|
| `enabled` | `true` | Turns the aura on or off for everyone |
| `radius` | `8` | How far the aura reaches, in metres (1–50) |
| `requireLineOfSight` | `true` | Walls and terrain block the aura |
| `maxDamagePercent` | `10` | Damage per second next to the player, % of the enemy's max health |
| `baseDamagePercent` | `2` | Damage per second at the edge of the aura, % of max health |
| `levelDamageReductionPercent` | `1.5` | Damage drops by this many % per enemy level above 1 |
| `minLevelDamagePercent` | `25` | The level reduction never goes below this % of full damage |
| `critChancePercent` | `2` | Chance per enemy per second of an instant kill |
| `affectWildlife` | `false` | Also burn wildlife |
| `affectBosses` | `false` | Also burn bosses |
| `bossCritChancePercent` | `0` | Instant-kill chance for bosses (only with `affectBosses`) |
| `logHits` | `false` | Log every hit to the server log, for troubleshooting |

## Chat commands

Text chat must be on (`enableTextChat` in `enshrouded_server.json`).

- `/flameward`: shows the current settings.
- `/flameward show`: draws the aura's reach around you in flames for about 10 seconds. Only
  players running Kiln can see it. Players who aren't admins can use it once a minute.
- `/flameward set <setting> <value>` (admins): changes a setting, for example
  `/flameward set radius 12` or `/flameward set affectBosses on`. It is saved to
  `flameward.json` and applies at once. A value outside the setting's range is refused.
- `/flameward reset <setting>` or `/flameward reset all` (admins): puts settings back to their
  defaults and saves them.

For admins, `/flameward` also lists the setting names.

## Building from source

You need the .NET 10 SDK and the Kiln MDK for the Kiln version you build against (the `Kiln.Sdk`,
`Kiln.Api` and `Kiln.TestKit` packages and the `kiln` command, from the
[Kiln releases](https://github.com/frostdev-ops/kiln/releases)). The packages come from a local
folder, not nuget.org: point NuGet at it with a `nuget.config` next to the project or above it.
Those package names aren't registered on nuget.org, so the mapping below makes sure `Kiln.*` only
ever comes from your local feed, never from a package someone else uploads under that name:

```xml
<configuration>
  <packageSources>
    <clear />
    <add key="kiln-local" value="path\to\the\MDK\feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="kiln-local">
      <package pattern="Kiln.*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
```

Then `kiln build`, `kiln deploy --server <your test server>` and `kiln pack`. Keep the
`Kiln.Sdk/<version>` in `Flameward.csproj` in step with the packages in your feed.

## Licence

MIT. See `LICENSE`.
