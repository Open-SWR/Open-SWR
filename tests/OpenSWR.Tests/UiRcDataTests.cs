using OpenSWR.Data;

namespace OpenSWR.Tests;

/// <summary>STRATEGY menus, legends and skins, and COMMON and TACTICAL skins.</summary>
public class UiRcDataTests
{
    static HashSet<int> BitmapIds(PeResources m) => m.OfType(ResId.Bitmap).Select(e => (int)e.Name.Id).ToHashSet();

    /// <summary>The STRATEGY.DLL RCDATA entries decoded, by id, with the bitmap and TEXTSTRA string ids.</summary>
    sealed class StrategyTables
    {
        public HashSet<int> Bitmaps { get; }
        public HashSet<int> Strings { get; }
        public Dictionary<int, (PeResource Entry, object Value)> Decoded { get; }

        public StrategyTables()
        {
            var strategy = PeResources.Load(GameDir.File("STRATEGY.DLL"));
            Bitmaps = BitmapIds(strategy);
            Strings = PeResources.Load(GameDir.File("TEXTSTRA.DLL")).OfType(ResId.String)
                .SelectMany(b => StringTable.Decode(b.Name.Id, b.Data.Span)).Select(s => s.Id).ToHashSet();
            Decoded = strategy.OfType(ResId.RcData).ToDictionary(e => (int)e.Name.Id, e =>
                (Entry: e, Value: UiRcData.Decode(e.Name.Id, e.Data.Span)));
        }

        /// <summary>The entries that decode to <typeparamref name="T"/>.</summary>
        public List<(int Id, PeResource Entry, T Value)> Of<T>() =>
            [.. Decoded.Where(d => d.Value.Value is T).Select(d => (d.Key, d.Value.Entry, (T)d.Value.Value))];
    }

    /// <summary>Checks the strategy table counts and that every table writes back to its bytes.</summary>
    [GameFact]
    public void StrategyTablesRoundTrip()
    {
        var t = new StrategyTables();
        Assert.Equal(96, t.Decoded.Count);
        Assert.Equal((63, 27, 6), (t.Of<MenuItem>().Count, t.Of<LegendPanel>().Count, t.Of<ScrollSkin>().Count));
        foreach ((int id, (PeResource entry, object value)) in t.Decoded)
        {
            byte[] bytes = value switch
            {
                MenuItem m => m.ToBytes(),
                LegendPanel l => l.ToBytes(),
                ScrollSkin s =>
                s.ToBytes(),
                _ => []
            };
            Assert.Equal(entry.Data.ToArray(), bytes);
        }
    }

    /// <summary>Strategy menus decode with their ids, sizes, modules, labels and images.</summary>
    [GameFact]
    public void StrategyMenusDecode()
    {
        var t = new StrategyTables();
        foreach ((int id, PeResource entry, MenuItem m) in t.Of<MenuItem>())
        {
            Assert.Equal(id, m.Id);
            Assert.Equal(id == 384 ? 28 : 26, entry.Data.Length);
            if (id == 384)
            {
                // The 13-word read shifts the modules (text 0 / images 2); the real image module is the raw 14th word.
                Assert.Equal((0, 2, 7), (m.TextModule, m.ImageModule, m.Extra.Single()));
            }
            else
            {
                Assert.Equal((2, 7), (m.TextModule, m.ImageModule));
            }

            if (m.Label != 0)
            {
                Assert.Contains(m.Label, t.Strings);
            }

            foreach (ushort b in new[] { m.Image, m.HotImage, m.DisabledImage, m.CheckImage }.Where(b => b != 0))
            {
                Assert.Contains(b, t.Bitmaps);
            }
        }
    }

    /// <summary>Strategy legend panels decode with their layout and items, including the 10183 / 10184 pair.</summary>
    [GameFact]
    public void StrategyLegendsDecode()
    {
        var t = new StrategyTables();
        foreach ((int _, PeResource _, LegendPanel l) in t.Of<LegendPanel>())
        {
            // Ends exactly at the 0 terminator.
            Assert.Empty(l.Trailing);
            Assert.Equal((180, 7, 2), (l.Width, l.ImageModule, l.TextModule));
            foreach (LegendItem item in l.Items)
            {
                if (item is LegendImage i)
                {
                    Assert.Contains(i.Bitmap, t.Bitmaps);
                }
                else
                {
                    Assert.Contains(((LegendText)item).String, t.Strings);
                }
            }
        }

        // 10183 / 10184 differ only in the title string 5717 / 5718.
        ushort[] a = UiRcData.Words(t.Decoded[10183].Entry.Data.Span),
            b2 = UiRcData.Words(t.Decoded[10184].Entry.Data.Span);
        Assert.Equal(a.Length, b2.Length);
        var diff = Enumerable.Range(0, a.Length).Where(i => a[i] != b2[i]).ToList();
        Assert.Equal((5717, 5718), (a[diff.Single()], b2[diff.Single()]));
        LegendText title = ((LegendPanel)t.Decoded[10183].Value).Items.OfType<LegendText>().First();
        Assert.Equal((1, 5717), (title.Y, title.String));
    }

    /// <summary>Strategy scroll skins decode to existing bitmaps.</summary>
    [GameFact]
    public void StrategySkinsDecode()
    {
        var t = new StrategyTables();
        foreach ((int _, PeResource _, ScrollSkin s) in t.Of<ScrollSkin>())
        {
            Assert.All(s.Bitmaps.Where(b => b != 0), b => Assert.Contains(b, t.Bitmaps));
        }

        Assert.Equal(Enumerable.Range(10749, 8),
            ((ScrollSkin)t.Decoded[10748].Value).Bitmaps.Select(b => (int)b).Order());
        Assert.Equal([10656, 10685, 10686, 10687, 10688, 10689, 10690, 10691],
            ((ScrollSkin)t.Decoded[10653].Value).Bitmaps.Select(b => (int)b).Order());
    }

    /// <summary>The COMMON and TACTICAL scroll skins decode and write back to the same bytes.</summary>
    [GameTheory]
    [InlineData("COMMON.DLL", 10149)]
    [InlineData("TACTICAL.DLL", 1350)]
    public void OtherSkinsDecode(string module, int id)
    {
        var dll = PeResources.Load(GameDir.File(module));
        ReadOnlyMemory<byte> data = dll.Find(ResId.RcData, (ushort)id)!.Data;
        Assert.Equal(20, data.Length);
        var skin = ScrollSkin.Decode(data.Span);
        Assert.Equal(data.ToArray(), skin.ToBytes());
        HashSet<int> bitmaps = BitmapIds(dll);
        Assert.All(skin.Bitmaps.Where(b => b != 0), b => Assert.Contains(b, bitmaps));
    }
}
