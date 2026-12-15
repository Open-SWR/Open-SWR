using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>
/// Expected values come from an independent implementation of the Lehmer step and the rand / roll formulas.
/// </summary>
public class GameRandomTests
{
    /// <summary>The generator state follows the Lehmer sequence from the seed.</summary>
    [Fact]
    public void StateFollowsLehmerSequenceFromSeed()
    {
        var rng = new GameRandom(1);
        rng.Rand(2);
        rng.Rand(2);
        rng.Rand(2);
        // 41358, 1710484164, 1945238885
        Assert.Equal(1945238885, rng.State);
        Assert.Equal(3, rng.Draws);
    }

    /// <summary>Percent and roll draws match the reference values.</summary>
    [Fact]
    public void RollsMatchReference()
    {
        var rng = new GameRandom(20261013);
        Assert.Equal([20, 64, 30, 27, 20, 79, 58, 54], Enumerable.Range(0, 8).Select(_ => rng.Percent()));
        Assert.Equal([-5, -5, -1], Enumerable.Range(0, 3).Select(_ => rng.Roll(-5)));
    }

    /// <summary>A draw over an empty range returns 0 and leaves the generator state alone.</summary>
    [Fact]
    public void ZeroRangeDrawsNothing()
    {
        var rng = new GameRandom(7);
        Assert.Equal(0, rng.Roll(0));
        Assert.Equal(0, rng.Rand(1));
        Assert.Equal(0, rng.Draws);
        Assert.Equal(7, rng.State);
    }

    /// <summary>rand(n) can return n itself.</summary>
    [Fact]
    public void RandCanReturnN()
    {
        // x = 2147483646: floor(2147483646 / floor(2147483646 / 101)) = 101, so rand(n) can return n itself.
        // Seed s with 41358*s == 2147483646, i.e. s = m - inverse(41358).
        long inverse = BigIntegerModInverse(41358, int.MaxValue);
        var rng = new GameRandom((int)(int.MaxValue - inverse));
        Assert.Equal(101, rng.Rand(101));
    }

    /// <summary>Pick clamps the rare out-of-range roll to the last item and draws like roll(count - 1).</summary>
    [Fact]
    public void PickClampsToLastItem()
    {
        // Seed s with 41358*s == 2147483646, so the next state is 2147483646 and roll(2) returns 3.
        long seed = int.MaxValue - BigIntegerModInverse(41358, int.MaxValue);
        Assert.Equal(2147483646L, 41358L * seed % int.MaxValue);
        var pick = new GameRandom((int)seed);
        var roll = new GameRandom((int)seed);
        Assert.Equal("c", pick.Pick<string>(["a", "b", "c"]));
        Assert.Equal(3, roll.Roll(2));
        Assert.Equal(roll.State, pick.State);
        Assert.Equal(1, pick.Draws);
    }

    static long BigIntegerModInverse(long a, long m) => (long)System.Numerics.BigInteger.ModPow(a, m - 2, m);

    /// <summary>A seed outside the generator's range throws.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(int.MaxValue)]
    public void SeedOutsideRangeThrows(int seed) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new GameRandom(seed));
}
