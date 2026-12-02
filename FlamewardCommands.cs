using System.Globalization;
using Kiln;

namespace Flameward;

/// <summary>
/// Chat commands for every player: <c>/flameward</c> prints the current settings, <c>/flameward show [effect]</c> draws the
/// aura's sphere in flames around the player for a few seconds (once a minute for non-admins). The ring is a one-off effect relayed to players running
/// Kiln within 120 m; players without Kiln see nothing.
/// </summary>
public sealed partial class FlamewardMod
{
    private const string DefaultRingEffect = "VFX_Altar_FlameEssence";
    private const double RingSpacing = 1.5;   // metres between flames on the ring

    private static readonly TimeSpan ShowCooldown = TimeSpan.FromSeconds(60);
    private readonly Dictionary<EntityId, DateTime> _lastShow = new();

    [Command("flameward", Description = "Flameward: /flameward (settings) | /flameward show [game VFX name] (draws the aura's edge)",
        Permission = CommandPermission.Everyone)]
    private string Flameward(CommandContext c, string action = "status", string effect = DefaultRingEffect) =>
        action.ToLowerInvariant() switch
        {
            "status" => Status(),
            "show" => Show(c, effect),
            _ => "Usage: /flameward | /flameward show [game VFX name]",
        };

    private string Status()
    {
        var cfg = _config.Value;
        var lines = new[]
        {
            $"Flameward is {(cfg.Enabled ? "on" : "off")}: radius {F(cfg.Radius)} m, "
            + $"{F(cfg.MaxDamagePercent)}% of max health per second at the centre down to {F(cfg.BaseDamagePercent)}% at the edge",
            $"level: -{F(cfg.LevelDamageReductionPercent)}% per level above 1, at least {F(cfg.MinLevelDamagePercent)}% of full damage",
            $"crit {F(cfg.CritChancePercent)}%; bosses {(cfg.AffectBosses ? $"on (crit {F(cfg.BossCritChancePercent)}%)" : "off")}; "
            + $"wildlife {(cfg.AffectWildlife ? "on" : "off")}; line of sight {(cfg.RequireLineOfSight ? "on" : "off")}",
        };
        return string.Join("\n", lines);
    }

    private string Show(CommandContext c, string name)
    {
        if (!c.Source.IsPlayer || World.Position(c.Source.Player) is not { } center)
            return "Only a player in the world can use this.";
        // The flames are relayed only to games running Kiln: tell a vanilla player so, rather than draw what they can't see.
        if (Network.PeerOf(c.Source.Player) is { State: NetPeerState.Vanilla })
            return "Showing the aura's edge needs Kiln on your game. The aura still works for you without it.";
        if (!Vfx.Available) return "No player here runs Kiln, so the aura's edge can't be shown.";

        // Everyone may draw the aura, but non-admins only once a minute: a big aura is a few hundred effects.
        var now = DateTime.UtcNow;
        if (!c.Source.IsAdmin)
        {
            if (_lastShow.TryGetValue(c.Source.Player, out var last) && now - last < ShowCooldown)
                return $"You can show the aura again in {Math.Ceiling((ShowCooldown - (now - last)).TotalSeconds)} s.";
            _lastShow[c.Source.Player] = now;
        }

        var radius = _config.Value.Radius;
        var effect = VfxId.Game(name);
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

        return started == 0
            ? $"No effect started: '{name}' may not be a game VFX name."
            : $"Aura edge at {F(radius)} m (a sphere round your feet): {started} flames of {name}, "
              + "for about 10 s (players running Kiln only).";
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
