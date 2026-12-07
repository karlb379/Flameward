using System.Globalization;
using Kiln;

namespace Flameward;

/// <summary>
/// Chat commands. For every player: <c>/flameward</c> prints the current settings, <c>/flameward show</c> draws the
/// aura's sphere in flames around the player for a few seconds (once a minute for non-admins). The ring is a one-off effect
/// relayed to players running Kiln within 120 m; players without Kiln see nothing. For admins: <c>/flameward set</c> and
/// <c>/flameward reset</c> change a setting in kiln/config/flameward.json, which applies at once, like editing the file.
/// </summary>
public sealed partial class FlamewardMod
{
    private const string RingEffect = "VFX_Altar_FlameEssence";
    private const double RingSpacing = 1.5;   // metres between flames on the ring

    private static readonly TimeSpan ShowCooldown = TimeSpan.FromSeconds(60);
    private readonly Dictionary<EntityId, DateTime> _lastShow = new();

    [Command("flameward", Description = "Flameward: shows the settings. Also: show, set, reset",
        Permission = CommandPermission.Everyone)]
    private string Status(CommandContext c)
    {
        var cfg = _config.Value;
        var lines = new List<string>
        {
            $"Flameward is {(cfg.Enabled ? "on" : "off")}: radius {F(cfg.Radius)} m, "
            + $"{F(cfg.MaxDamagePercent)}% of max health per second at the centre down to {F(cfg.BaseDamagePercent)}% at the edge",
            $"level: -{F(cfg.LevelDamageReductionPercent)}% per level above 1, at least {F(cfg.MinLevelDamagePercent)}% of full damage",
            $"crit {F(cfg.CritChancePercent)}%; bosses {(cfg.AffectBosses ? $"on (crit {F(cfg.BossCritChancePercent)}%)" : "off")}; "
            + $"wildlife {(cfg.AffectWildlife ? "on" : "off")}; line of sight {(cfg.RequireLineOfSight ? "on" : "off")}",
        };
        if (c.Source.IsAdmin && ConfigFile() is { } file)
            lines.Add("Admins: /flameward set <setting> <value>, /flameward reset <setting|all>. Settings: "
                      + string.Join(", ", file.Entries.Select(e => e.Path)));
        return string.Join("\n", lines);
    }

    [Command("flameward show", Description = "Draws the aura's edge in flames for about 10 s (players running Kiln see it)",
        Permission = CommandPermission.Everyone)]
    private void ShowCommand(CommandContext c) => Show(c);

    // Refusals go through c.Fail, so Kiln logs them (and the console folder reports them) as failures, not as "ok".

    [Command("flameward set", Description = "Changes a Flameward setting and saves it to flameward.json",
        Permission = CommandPermission.Admin)]
    private void SetCommand(CommandContext c, string setting, [Greedy] string value)
    {
        if (ConfigFile() is not { } file) { c.Fail("Flameward's config is not available."); return; }
        if (FindEntry(file, setting) is not { } entry) { c.Fail(UnknownSetting(file, setting)); return; }
        if (!file.TrySet(entry.Path, value.Trim(), out var error)) { c.Fail($"{entry.Path} not changed: {error}"); return; }
        c.Reply($"{entry.Path} = {Describe(file.Get(entry.Path))} (saved).");
    }

    [Command("flameward reset", Description = "Puts a Flameward setting (or all) back to its default and saves it",
        Permission = CommandPermission.Admin)]
    private void ResetCommand(CommandContext c, string setting)
    {
        if (ConfigFile() is not { } file) { c.Fail("Flameward's config is not available."); return; }
        if (setting.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            var failed = new List<string>();
            foreach (var e in file.Entries)
                if (!file.TrySet(e.Path, e.Default, out var err)) failed.Add($"{e.Path} ({err})");
            if (failed.Count == 0) c.Reply("Every setting is back to its default (saved).");
            else c.Fail($"Reset, except: {string.Join("; ", failed)}");
            return;
        }
        if (FindEntry(file, setting) is not { } entry) { c.Fail(UnknownSetting(file, setting)); return; }
        if (!file.TrySet(entry.Path, entry.Default, out var error)) { c.Fail($"{entry.Path} not reset: {error}"); return; }
        c.Reply($"{entry.Path} = {Describe(file.Get(entry.Path))} (the default, saved).");
    }

    private static ConfigFile? ConfigFile() => Config.Find("flameward");

    private static ConfigEntry? FindEntry(ConfigFile file, string setting) =>
        file.Entries.FirstOrDefault(e => e.Path.Equals(setting, StringComparison.OrdinalIgnoreCase));

    private static string UnknownSetting(ConfigFile file, string setting) =>
        $"No setting '{setting}'. Settings: {string.Join(", ", file.Entries.Select(e => e.Path))}";

    private static string Describe(object? value) => value switch
    {
        bool b => b ? "on" : "off",
        double d => F(d),
        null => "(none)",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    private void Show(CommandContext c)
    {
        if (!c.Source.IsPlayer || World.Position(c.Source.Player) is not { } center)
        {
            c.Fail("Only a player in the world can use this.");
            return;
        }
        // The flames are relayed only to games running Kiln: tell a vanilla player so, rather than draw what they can't see.
        if (Network.PeerOf(c.Source.Player) is { State: NetPeerState.Vanilla })
        {
            c.Fail("Showing the aura's edge needs Kiln on your game. The aura still works for you without it.");
            return;
        }
        if (!Vfx.Available)
        {
            c.Fail("No player here runs Kiln, so the aura's edge can't be shown.");
            return;
        }

        // Everyone may draw the aura, but non-admins only once a minute: a big aura is a few hundred effects.
        var now = DateTime.UtcNow;
        if (!c.Source.IsAdmin)
        {
            if (_lastShow.TryGetValue(c.Source.Player, out var last) && now - last < ShowCooldown)
            {
                c.Fail($"You can show the aura again in {Math.Ceiling((ShowCooldown - (now - last)).TotalSeconds)} s.");
                return;
            }
            _lastShow[c.Source.Player] = now;
        }

        var radius = _config.Value.Radius;
        var effect = VfxId.Game(RingEffect);
        // Bigger auras get bigger flames, so the shape still reads from the middle: 1x up to 8 m, 4x from 32 m.
        var scale = (float)Math.Clamp(radius / 8, 1, 4);
        // Spacing grows more slowly than the flames, so a big aura gets more flames as well as bigger ones.
        var spacing = RingSpacing * Math.Sqrt(scale);

        // The aura is a sphere around the player's feet: draw it as rings of latitude, the widest (the ground ring)
        // densest, plus one flame at the top and bottom.
        var started = 0;
        foreach (var latitude in Latitudes)
        {
            var phi = latitude * Math.PI / 180;
            var ringRadius = radius * Math.Cos(phi);
            var height = radius * Math.Sin(phi);
            var ringSpacing = latitude == 0 ? spacing : spacing * 1.5;
            var maxFlames = latitude == 0 ? 160 : 64;
            started += DrawRing(effect, center, height, ringRadius, ringSpacing, maxFlames, scale);
        }
        started += Vfx.PlayAt(effect, center with { Y = center.Y + radius }, scale: scale).IsNone ? 0 : 1;
        started += Vfx.PlayAt(effect, center with { Y = center.Y - radius }, scale: scale).IsNone ? 0 : 1;

        if (started == 0)
            c.Fail("No flames could be started.");
        else
            c.Reply($"Aura edge at {F(radius)} m (a sphere round your feet): {started} flames, "
                    + "for about 10 s (players running Kiln only).");
    }

    private static readonly int[] Latitudes = [-60, -30, 0, 30, 60];

    private static int DrawRing(VfxId effect, WorldPosition center, double height, double ringRadius, double spacing,
        int maxFlames, float scale)
    {
        var count = Math.Clamp((int)Math.Ceiling(2 * Math.PI * ringRadius / spacing), 6, maxFlames);
        var started = 0;
        for (var i = 0; i < count; i++)
        {
            var angle = 2 * Math.PI * i / count;
            var at = new WorldPosition(center.X + ringRadius * Math.Cos(angle), center.Y + height,
                center.Z + ringRadius * Math.Sin(angle));
            if (!Vfx.PlayAt(effect, at, scale: scale).IsNone) started++;
        }
        return started;
    }

    private static string F(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
