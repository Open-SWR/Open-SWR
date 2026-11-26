using OpenSWR.Data.Dat;
using OpenSWR.Sim;
using OpenSWR.Sim.Ai;

namespace OpenSWR.Tests;

/// <summary>The claims of one computer opponent decision: claim, release and the claiming step.</summary>
public class ClaimsTests
{
    [Fact]
    public void ClaimIsTrueOnlyForTheFirstClaim()
    {
        var claims = new Claims();
        var fleet = new Fleet(Refs.Fleet, Owner.Empire, 0);
        Assert.False(claims.Contains(fleet));
        Assert.True(claims.Claim(fleet));
        Assert.False(claims.Claim(fleet));
        Assert.True(claims.Contains(fleet));
    }

    [Fact]
    public void ClaimedByGivesTheFirstClaimersStep()
    {
        var claims = new Claims();
        var fleet = new Fleet(Refs.Fleet, Owner.Empire, 0);
        Assert.Null(claims.ClaimedBy(fleet));
        claims.Current = "defence";
        claims.Claim(fleet);
        claims.Current = "attack";
        claims.Claim(fleet);
        Assert.Equal("defence", claims.ClaimedBy(fleet));
    }

    [Fact]
    public void ReleaseRemovesWhoeverClaimedAndSkipsUnclaimed()
    {
        var claims = new Claims();
        var first = new Fleet(Refs.Fleet, Owner.Empire, 0);
        var second = new Fleet(Refs.Fleet, Owner.Empire, 0);
        var free = new Fleet(Refs.Fleet, Owner.Empire, 0);
        claims.Current = "garrison";
        claims.Claim(first);
        claims.Current = "bombard";
        claims.Claim(second);
        claims.Release([first, second, free]);
        Assert.False(claims.Contains(first));
        Assert.False(claims.Contains(second));
        Assert.False(claims.Contains(free));
        Assert.Null(claims.ClaimedBy(first));
        claims.Current = "attack";
        Assert.True(claims.Claim(first));
        Assert.Equal("attack", claims.ClaimedBy(first));
    }
}
