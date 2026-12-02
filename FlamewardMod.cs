using Kiln;

namespace Flameward;

/// <summary>
/// A burning aura around every player. Once a second each enemy inside a player's aura takes a share of its maximum
/// health as damage, more the closer it stands, and may take a critical hit that kills it outright. Damage is dealt as
/// an engine hit from the player, so kill credit, experience and loot go to that player.
/// </summary>
public sealed partial class FlamewardMod : Mod
{
    private static readonly TimeSpan PulseInterval = TimeSpan.FromSeconds(1);

    private ModConfig<FlamewardConfig> _config = null!;
    private TimeSpan _sincePulse;

    public override void OnLoad()
    {
        _config = Config.Register<FlamewardConfig>();
        Context.Tick.Pre += OnPre;
        Log.Info($"{Context.Info.Name} {Context.Info.Version} loaded");
    }

    private void OnPre(in TickInfo tick)
    {
        var cfg = _config.Value;
        if (!cfg.Enabled)
        {
            _sincePulse = TimeSpan.Zero;
            return;
        }

        // Game time, so a paused single-player world does not pulse.
        _sincePulse += tick.ClockDeltaTime;
        if (_sincePulse < PulseInterval) return;
        _sincePulse = TimeSpan.Zero;

        if (!(Players.Available && Creatures.Available && Combat.Available && World.Available)) return;
        Pulse(cfg);
    }

    private void Pulse(FlamewardConfig cfg)
    {
        // Each enemy is hit once per pulse, by the nearest player whose aura reaches it: auras do not stack.
        var targets = new Dictionary<EntityId, (Player Player, double Distance)>();
        foreach (var player in Players.All)
        {
            if (!player.InGame || player.IsDead || player.Position is not { } center) continue;
            foreach (var id in Creatures.Near(center, cfg.Radius))
            {
                if (World.Position(id) is not { } at) continue;
                var distance = center.DistanceTo(at);
                if (distance > cfg.Radius) continue;
                if (!targets.TryGetValue(id, out var current) || distance < current.Distance)
                    targets[id] = (player, distance);
            }
        }

        var checkSight = cfg.RequireLineOfSight && LineOfSightWorks();

        foreach (var (id, (player, distance)) in targets)
        {
            var creature = Creatures.Of(id);
            if (creature.Inspect() is not { } info || !IsTarget(creature, info, cfg, out var boss)) continue;
            if (checkSight && !InSight(player, id, info, cfg.LogHits)) continue;

            var critChance = boss ? cfg.BossCritChancePercent : cfg.CritChancePercent;
            var crit = Random.Shared.NextDouble() * 100 < critChance;
            var percent = Lerp(cfg.MaxDamagePercent, cfg.BaseDamagePercent, distance / cfg.Radius)
                          * LevelFactor(info.Level, cfg);
            var amount = Math.Max(1, (int)Math.Round(info.HealthMax * percent / 100));
            var name = $"{info.DisplayName} (level {info.Level})";
            _ = Hit(id, player, crit, amount, distance, name, cfg.LogHits);
        }
    }

    /// <summary>Share of full damage an enemy of this level takes: 1 at level 1, falling linearly to the floor.</summary>
    private static double LevelFactor(int level, FlamewardConfig cfg)
    {
        var factor = 1 - cfg.LevelDamageReductionPercent / 100 * Math.Max(0, level - 1);
        return Math.Max(cfg.MinLevelDamagePercent / 100, factor);
    }

    private bool _reportedNoSight;

    /// <summary>Whether Kiln can answer line-of-sight questions on this build; if not, the aura ignores walls.</summary>
    private bool LineOfSightWorks()
    {
        if (Capabilities.Is("queries.line_of_sight")) return true;
        if (!_reportedNoSight)
        {
            _reportedNoSight = true;
            Log.Warn("line of sight is unavailable on this game build: the aura reaches through walls "
                     + $"({Capabilities.Why("queries.line_of_sight")})");
        }
        return false;
    }

    /// <summary>
    /// True when no terrain or building voxels stand between the player and the creature (chest height to chest
    /// height, Kiln's default offsets). Unknown (terrain not loaded) counts as blocked.
    /// </summary>
    private bool InSight(Player player, EntityId target, CreatureInfo info, bool log)
    {
        VoxelSightResult sight;
        try
        {
            sight = Queries.VoxelLineOfSight(player.Entity, target);
        }
        catch (KilnUnavailableException)
        {
            return true;   // the capability went away mid-session: fall back to ignoring walls
        }
        if (sight.Ok && sight.Visible) return true;
        if (log)
            Log.Info(sight.Ok
                ? $"{info.DisplayName} (level {info.Level}) is behind a wall: not burned"
                : $"{info.DisplayName} (level {info.Level}): line of sight unknown ({sight.Reason}): not burned");
        return false;
    }

    private readonly HashSet<EntityId> _reportedSkips = new();

    private bool IsTarget(CreatureRef creature, CreatureInfo info, FlamewardConfig cfg, out bool boss)
    {
        boss = false;
        if (info.Dead || info.Health <= 0) return false;

        var kindOk = info.Kind == CreatureKind.Enemy || (cfg.AffectWildlife && info.Kind == CreatureKind.Wildlife);
        if (!kindOk) return false;

        // Companions and summons are enemy-AI creatures on the players' side: never burn them.
        if (info.Faction is Faction.Player or Faction.AutomatedPlayer or Faction.PlayerAlly or Faction.FarmAnimal)
            return false;

        boss = creature.Template is { IsBoss: true };
        if (!boss || cfg.AffectBosses) return true;

        if (cfg.LogHits && _reportedSkips.Add(info.Entity))
            Log.Info($"skipping boss {info.DisplayName} (level {info.Level}); affectBosses is off");
        return false;
    }

    private async Task Hit(EntityId target, Player player, bool crit, int amount, double distance, string name, bool log)
    {
        try
        {
            var result = crit
                ? await Combat.Kill(target, player.Entity)
                : await Combat.Damage(target, amount, player.Entity);

            if (!result.Ok)
            {
                if (log) Log.Info($"{name} at {distance:0.0} m: hit not applied ({result.Reason})");
                return;
            }
            if (log)
                Log.Info(crit
                    ? $"{player.Name} crit {name} at {distance:0.0} m: killed"
                    : $"{player.Name} burned {name} at {distance:0.0} m for {result.Amount} "
                      + $"({result.HealthBefore} -> {result.HealthAfter}){(result.KillingBlow ? ", killed" : "")}");
        }
        catch (Exception e)
        {
            Log.Warn($"hit on {name} failed: {e.Message}");
        }
    }

    private static double Lerp(double from, double to, double t) => from + (to - from) * Math.Clamp(t, 0, 1);

    public override void OnUnload() => Log.Info("unloading");
}
