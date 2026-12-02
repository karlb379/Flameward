using Kiln;

namespace Flameward;

/// <summary>Settings, saved to kiln/config/flameward.json. Edits to the file apply while the server runs.</summary>
public sealed class FlamewardConfig
{
    [Comment("Turns the aura on or off for everyone.")]
    public bool Enabled { get; set; } = true;

    [Comment("How far the aura reaches from each player, in metres."), Range(1, 50)]
    public double Radius { get; set; } = 8;

    [Comment("Only burn enemies the player has a clear line to: terrain and building walls block the aura. "
             + "Off: the aura reaches through walls, floors and ceilings.")]
    public bool RequireLineOfSight { get; set; } = true;

    [Comment("Damage per pulse to an enemy right next to the player, as a percentage of its maximum health."), Range(0, 100)]
    public double MaxDamagePercent { get; set; } = 10;

    [Comment("Damage per pulse to an enemy at the edge of the aura, as a percentage of its maximum health. "
             + "Damage scales smoothly between this and maxDamagePercent."), Range(0, 100)]
    public double BaseDamagePercent { get; set; } = 2;

    [Comment("Higher-level enemies resist the aura: damage drops by this many percent for each level above 1. "
             + "0 burns every level at the same rate."), Range(0, 10)]
    public double LevelDamageReductionPercent { get; set; } = 1.5;

    [Comment("The level reduction never takes damage below this percentage of the full amount."), Range(0, 100)]
    public double MinLevelDamagePercent { get; set; } = 25;

    [Comment("Chance, per enemy and per pulse, of a critical hit that kills the enemy outright (percent)."), Range(0, 100)]
    public double CritChancePercent { get; set; } = 2;

    [Comment("Also burn wildlife (animals that are not hostile monsters).")]
    public bool AffectWildlife { get; set; } = false;

    [Comment("Also burn bosses. Off by default, so boss fights stay as the game intends.")]
    public bool AffectBosses { get; set; } = false;

    [Comment("Chance, per pulse, of a critical hit that kills a boss outright (percent). Used instead of "
             + "critChancePercent for bosses, and only when affectBosses is on. 0: bosses are only burned."), Range(0, 100)]
    public double BossCritChancePercent { get; set; } = 0;

    [Comment("Write a line to the server log for every pulse that hits something. For troubleshooting.")]
    public bool LogHits { get; set; } = false;
}
