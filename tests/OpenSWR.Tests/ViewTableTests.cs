using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>
/// The view table's index of views by parent: adds, re-parents, replaces and removes keep it equal to a full scan.
/// </summary>
public class ViewTableTests
{
    static GameObject Object(uint id) => new(Refs.Staging, Owner.Neutral, id) { LiveSides = SideSet.None };

    /// <summary>Checks that index follows every change.</summary>
    [Fact]
    public void IndexFollowsEveryChange()
    {
        var table = new ViewTable();
        GameObject a = Object(1);
        GameObject b = Object(2);
        GameObject x = Object(3);
        GameObject y = Object(4);
        var vx = new View { Parent = a };
        table[(x, Owner.Alliance)] = vx;
        table[(y, Owner.Empire)] = new View { Parent = a };
        Assert.Equal([x], table.ParentedTo(a, Owner.Alliance));
        Assert.Equal([y], table.ParentedTo(a, Owner.Empire));

        // Re-parent.
        vx.Parent = b;
        Assert.Empty(table.ParentedTo(a, Owner.Alliance));
        Assert.Equal([x], table.ParentedTo(b, Owner.Alliance));

        // Replaced by a view without a parent: the old one leaves the index.
        table[(x, Owner.Alliance)] = new View();
        Assert.Empty(table.ParentedTo(b, Owner.Alliance));
        // The replaced view no longer belongs to the table.
        vx.Parent = a;
        Assert.Empty(table.ParentedTo(a, Owner.Alliance));

        table[(x, Owner.Alliance)].Parent = b;
        Assert.Equal([x], table.ParentedTo(b, Owner.Alliance));
        Assert.True(table.Remove((x, Owner.Alliance)));
        Assert.Empty(table.ParentedTo(b, Owner.Alliance));
        Assert.Empty(table.CheckIndex());
    }

    /// <summary>Checks that view belongs to one entry.</summary>
    [Fact]
    public void ViewBelongsToOneEntry()
    {
        var table = new ViewTable();
        var view = new View();
        table[(Object(1), Owner.Alliance)] = view;
        Assert.Throws<InvalidOperationException>(() => table[(Object(2), Owner.Alliance)] = view);
    }
}
