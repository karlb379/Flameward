using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace Flameward;

/// <summary>In-server tests (Kiln.Testing). They run on the tick thread when the server has started (KilnTestsAutoRun),
/// or on demand: echo "test flameward" > kiln/control/test.cmd. Results: kiln/logs/tests/flameward.json.</summary>
public sealed class FlamewardTests
{
    [KilnTest]
    public void Mod_is_loaded() => Assert.True(Mods.IsLoaded("flameward"));

    [KilnTest]
    public async Task Ticks_advance(TestContext t)
    {
        await t.Ticks(5);
        Assert.True(Game.IsTickThread);
    }
}
