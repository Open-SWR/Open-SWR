using OpenSWR.Data;
using System.Text.Json;
using OpenSWR.Data.Mods;
using OpenSWR.Sim;
using Xunit.Abstractions;
using static OpenSWR.Tests.TestSaves;

namespace OpenSWR.Tests;

/// <summary>Mod loader and validator, with the repo's test mod under Mods/testmod.</summary>
public class ModTests(ITestOutputHelper output)
{
    static GameDefinitions? _definitions;
    static GameDefinitions? _modded;
    static GameDefinitions Definitions => _definitions ??= GameDefinitions.Load(GameDir.Path);
    static GameDefinitions Modded => _modded ??= ModLoader.Load(GameDir.Path, ModsDir, ["testmod"]);
    static string ModsDir => Path.Combine(AppContext.BaseDirectory, "Mods");

    /// <summary>Every definition as JSON (records, SD files, tables, mods, names, pictures).</summary>
    static string Dump(GameDefinitions d) =>
        JsonSerializer.Serialize(new object[] { d.Sectors, d.Systems, d.CapitalShips, d.Fighters, d.Troops,
        d.Facilities, d.DefenseFacilities, d.MajorCharacters, d.MinorCharacters, d.SpecialForces, d.Missions,
        d.SdFiles.Select(f => new { f.File, f.Header, R = f.Records.Select(r => new { r.Common, r.Body }) }), d.Tables,
        d.SeedFamilies,
        d.GeneralParams, d.SideParams, d.Mods.Select(m => m.Id + " " + m.Version), d.Names, d.Pictures, d.Descriptions,
        d.Models, d.GalaxyPicture ?? "" }, new JsonSerializerOptions { IncludeFields = true });

    /// <summary>The install's own definitions pass the mod validator.</summary>
    [GameFact]
    public void InstallDefinitionsPassTheValidator()
    {
        List<string> errors = ModValidator.Validate(Definitions);
        foreach (string e in errors)
        {
            output.WriteLine(e);
        }

        Assert.Empty(errors);
    }

    /// <summary>Loading with no mods gives the install's definitions.</summary>
    [GameFact]
    public void NoModsIsTheInstall() =>
        Assert.Equal(Dump(Definitions), Dump(ModLoader.Load(GameDir.Path, ModsDir, [])));

    /// <summary>An empty mod keeps every record of the install; only the mod list differs.</summary>
    [GameFact]
    public void AnEmptyModKeepsEveryRecord()
    {
        // The loader's own path (SD words gives bytes gives records) reproduces the install exactly; only the mod list
        // differs.
        string dir = Path.Combine(Path.GetTempPath(), "openswr-modtest-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "empty"));
            File.WriteAllText(Path.Combine(dir, "empty", "mod.json"), "{\"id\": \"empty\", \"version\": \"0\"}");
            File.WriteAllText(Path.Combine(dir, "empty", "defs.json"), "{\"records\": []}");
            GameDefinitions d = ModLoader.Load(GameDir.Path, dir, ["empty"]);
            Assert.Equal([("empty", "0")], d.Mods);
            Assert.Equal(Dump(Definitions),
                Dump(GameDefinitions.Build(GameDefinitions.LoadedSd.ToDictionary(f => f, f => Bytes(d, f)),
                new GameDefinitions.TbSet(d.Tables, d.SeedFamilies, d.GeneralParams, d.SideParams))));
            foreach (string f in GameDefinitions.LoadedSd)
            {
                Assert.Equal(File.ReadAllBytes(Path.Combine(GameDir.Path, "GData", f + ".DAT")), Bytes(d, f));
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>An SD file rebuilt from the definitions' generic records.</summary>
    static byte[] Bytes(GameDefinitions d, string file)
    {
        (string _, SdHeader h, List<SdRecord>? records) = d.SdFiles.Single(x => x.File == file);
        var bytes = new List<byte>();
        foreach (uint w in new[] { h.Unk00, (uint)h.Count, h.FamilyMin, h.FamilyMax })
        {
            bytes.AddRange(BitConverter.GetBytes(w));
        }

        foreach (SdRecord r in records)
        {
            foreach (uint w in new[] { r.Common.Index, r.Common.Unk04, r.Common.ProducerFamilyMin,
                r.Common.ProducerFamilyMax, r.Common.Family })
            {
                bytes.AddRange(BitConverter.GetBytes(w));
            }

            bytes.AddRange(BitConverter.GetBytes(r.Common.StringId));
            bytes.AddRange(BitConverter.GetBytes(r.Common.StringModule));
            foreach (uint w in r.Body)
            {
                bytes.AddRange(BitConverter.GetBytes(w));
            }
        }
        return [.. bytes];
    }

    /// <summary>The test mod adds, overrides and removes records as it says.</summary>
    [GameFact]
    public void TestModAddsRecords()
    {
        GameDefinitions d = Modded;
        Assert.Equal([("testmod", "1.0")], d.Mods);
        // A new sector (next free Index 40) with five systems, all rim (group 2).
        SectorRecord drift = Assert.Single(d.Sectors, s => d.Names.GetValueOrDefault(s.Common.Ref) == "Ember Drift");
        Assert.Equal(SdRef.Make(Families.Sector, 40), drift.Common.Ref);
        Assert.Equal(GameDefinitions.ModStringModule, drift.Common.StringModule);
        // Sector 21 and its ten systems removed to make room (at most 200 systems).
        Assert.Equal(20, d.Sectors.Count);
        Assert.Equal(195, d.Systems.Count);
        Assert.DoesNotContain(d.Sectors, s => s.Common.Index == 21);
        Assert.Equal(5, d.Systems.Count(s => s.SectorIndex == 40));
        Assert.All(d.Systems.Where(s => s.SectorIndex == Families.Shipyard), s =>
            Assert.Equal(Families.RimSystem, s.Common.Family));
        SystemRecord lantern = Assert.Single(d.Systems, s => d.Names.GetValueOrDefault(s.Common.Ref) == "Lantern");
        Assert.Equal((Families.RimSystem, 40u, (ushort)215), (lantern.Common.Family, lantern.SectorIndex, lantern.X));
        Assert.All(d.Systems, s => Assert.InRange(s.Common.Index, 100u, 299u));
        // A capital ship copied from capital ship index 65 with changed fields; weapon sums follow the arcs.
        CapitalShipRecord warden = Assert.Single(d.CapitalShips, s =>
            d.Names.GetValueOrDefault(s.Common.Ref) == "Warden Picket");
        CapitalShipRecord source = d.CapitalShips.Single(s => s.Common.Ref == SdRef.Make(Families.CapitalShip, 65));
        Assert.Equal(SdRef.Make(Families.CapitalShip, 143), warden.Common.Ref);
        Assert.Equal((900u, 400u, 12u, 30u),
            (warden.Hull, warden.ShieldStrength, warden.ResearchOrder, warden.Fore.Turbolaser));
        Assert.Equal(source.Maneuverability, warden.Maneuverability);
        Assert.Equal(warden.Fore.Turbolaser + warden.Aft.Turbolaser + warden.Port.Turbolaser
            + warden.Starboard.Turbolaser, warden.AttackStrength.Turbolaser);
        Assert.Equal(warden.AttackStrength.Turbolaser + warden.AttackStrength.IonCannon
            + warden.AttackStrength.LaserCannon, warden.TotalAttackStrength);
        // Generic record = typed record.
        Assert.Equal(900u, d.Resolve(warden.Common.Ref)!.U32At(152));
        Assert.EndsWith("warden.png", d.Pictures[warden.Common.Ref]);
        Assert.EndsWith("warden.glb", d.Models[warden.Common.Ref]);
        Assert.StartsWith("A light picket ship", d.Descriptions[warden.Common.Ref]);
        SystemRecord cinder = Assert.Single(d.Systems, s => d.Names.GetValueOrDefault(s.Common.Ref) == "Cinder");
        Assert.EndsWith("cinder.png", d.Pictures[cinder.Common.Ref]);
        Assert.EndsWith("galaxy.png", d.GalaxyPicture);
        Assert.Equal((607, 437), ModLoader.PngSize(d.GalaxyPicture!));
        FighterRecord kestrel = Assert.Single(d.Fighters, s =>
            d.Names.GetValueOrDefault(s.Common.Ref) == "Kestrel Interceptor");
        Assert.Equal((SdRef.Make(Families.Fighter, 9), 7u), (kestrel.Common.Ref, kestrel.Maneuverability));
        CharacterRecord varn = Assert.Single(d.MinorCharacters, s =>
            d.Names.GetValueOrDefault(s.Common.Ref) == "Ilsa Varn");
        Assert.Equal((SdRef.Make(Families.MinorCharacter, 924), 1u, 0u, 60u, 1u),
            (varn.Common.Ref, varn.Alliance, varn.Empire, varn.Skills.Leadership.Base, varn.CanBeCommander));
        // Seed table by id.
        Assert.Equal([warden.Common.Ref, kestrel.Common.Ref, kestrel.Common.Ref],
            d.SeedFamilies["CMUNAFTB"][0].Items.Select(i => i.Ref.Value));
        Assert.Empty(ModValidator.Validate(d));
    }

    /// <summary>Covers new game with the test mod.</summary>
    [GameFact]
    public void NewGameWithTheTestMod()
    {
        GameDefinitions d = Modded;
        uint warden = d.CapitalShips.Single(s => d.Names.GetValueOrDefault(s.Common.Ref) == "Warden Picket").Common.Ref;
        foreach (int size in new[] { 1, 2, 3 })
        {
            GameState game = NewGame.Create(new GameSettings(Owner.Alliance, size, 0, 0, 874334749), d);
            Assert.Contains(game.Sectors, s => s.Definition.Common.Index == 40);
            Assert.Equal(5,
                game.Systems.Count(s => s.Definition.Common.StringModule == GameDefinitions.ModStringModule));
            Assert.Contains(game.Characters, c => d.Names.GetValueOrDefault(c.Type) == "Ilsa Varn");
            output.WriteLine(
                $"size {size}: {game.Sectors.Count} sectors, {game.Systems.Count} systems, wardens {game.Systems.SelectMany(All).Count(o => o.Type == warden)}");
        }
        GameState standard = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 874334749), d);
        // The Alliance starting fleet (CMUNAFTB).
        Assert.Contains(standard.Systems.SelectMany(All), o => o.Type == warden);
    }

    static IEnumerable<GameObject> All(GameObject o) => o.Contents.SelectMany(c => All(c).Prepend(c));

    /// <summary>A save records the mods it was played with and does not load under another mod list.</summary>
    [GameFact]
    public void SavesRecordTheMods()
    {
        GameState game = NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 874334749), Modded);
        game.Clock.RunUntilDay(game, 6);
        byte[] bytes = Save(game);
        Assert.Contains("\"mods\":[{\"id\":\"testmod\",\"version\":\"1.0\"}]",
            System.Text.Encoding.UTF8.GetString(bytes));
        Assert.Equal(bytes, Save(SaveGame.Load(new MemoryStream(bytes), Modded)));
        InvalidDataException e = Assert.Throws<InvalidDataException>(() =>
            SaveGame.Load(new MemoryStream(bytes), Definitions));
        Assert.Contains("played with mods: testmod 1.0; active mods: none", e.Message);

        byte[] plain = Save(NewGame.Create(new GameSettings(Owner.Alliance, 1, 0, 0, 874334749), Definitions));
        Assert.DoesNotContain("\"mods\"", System.Text.Encoding.UTF8.GetString(plain));
        e = Assert.Throws<InvalidDataException>(() => SaveGame.Load(new MemoryStream(plain), Modded));
        Assert.Contains("played with mods: none; active mods: testmod 1.0", e.Message);
    }

    /// <summary>
    /// 100 days computer against computer with the test mod (the soak harness: no exception, no livelock, expected
    /// refusals only, save gives load gives save at day 100).
    /// </summary>
    [GameTheory]
    [InlineData(874334749, 1)]
    [InlineData(532947196, 3)]
    public void SoakWithTheTestMod(int seed, int galaxy) => SoakTests.Run(output, Modded, seed, galaxy, 0, 100);

    /// <summary>
    /// Loads a throwaway mod (defs.json = <paramref name="records"/>, plus the given extra files); the folder is
    /// removed afterwards.
    /// </summary>
    static T WithMod<T>(string records, Func<string, T> load, params (string Path, byte[] Bytes)[] files)
    {
        string dir = Path.Combine(Path.GetTempPath(), "openswr-modtest-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "m"));
            File.WriteAllText(Path.Combine(dir, "m", "mod.json"), "{\"id\": \"m\", \"version\": \"1\"}");
            File.WriteAllText(Path.Combine(dir, "m", "defs.json"), $"{{\"records\": [{records}]}}");
            foreach ((string path, byte[]? bytes) in files)
            {
                File.WriteAllBytes(Path.Combine(dir, "m", path), bytes);
            }

            return load(dir);
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>A new record never reuses the index of a removed one.</summary>
    [GameFact]
    public void ANewRecordNeverReusesTheIndexOfARemovedOne()
    {
        // The highest-Index fighter goes, a new fighter comes: its Index must not be the removed one (records naming
        // the removed one would silently point at it).
        FighterRecord gone = Definitions.Fighters.MaxBy(f => f.Common.Index)!;
        string records =
            $$"""{"op": "remove", "type": "fighter", "id": "{{FamilyNames.BaseId(gone.Common.Ref)}}"}, {"op": "add", "type": "fighter", "id": "x", "from": "base:fighter:3", "name": "X"}""";
        GameDefinitions? d = WithMod(records, dir =>
            {
                try
                {
                    return ModLoader.Load(GameDir.Path, dir,
            ["m"]);
                }
                catch (ModLoadException e) { output.WriteLine(e.Message); return null; }
            });
        // Refused when the removed fighter is still referenced: pick another record for this test.
        Assert.NotNull(d);
        Assert.DoesNotContain(d.Fighters, f => f.Common.Index == gone.Common.Index);
    }

    /// <summary>A mod picture larger than the cap is refused.</summary>
    [GameFact]
    public void AModPictureLargerThanTheCapIsRefused()
    {
        // A PNG header alone (signature + IHDR) claiming 5000 x 5000: the size is read from the header before anything
        // is decoded.
        byte[] png = [137, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13, (byte)'I', (byte)'H',
            (byte)'D', (byte)'R', 0, 0, 19, 136, 0, 0, 19, 136];
        ModLoadException e = WithMod(
            """{"op": "add", "type": "fighter", "id": "x", "from": "base:fighter:3", "name": "X", "picture": "big.png"}""",
            dir => Assert.Throws<ModLoadException>(() => ModLoader.Load(GameDir.Path, dir, ["m"])), ("big.png", png));
        Assert.Contains("larger than 4096 pixels", e.Message);
    }

    /// <summary>A .gltf model naming a file outside the mod folder is refused.</summary>
    [GameTheory]
    [InlineData("../outside.bin")]
    [InlineData("sub/../../outside.bin")]
    [InlineData("%2E%2E/outside.bin")]
    [InlineData("C:/Windows/win.ini")]
    [InlineData("file:///C:/Windows/win.ini")]
    public void AGltfModelNamingAFileOutsideTheModFolderIsRefused(string uri)
    {
        byte[] gltf = System.Text.Encoding.UTF8.GetBytes(
            $$"""{"asset": {"version": "2.0"}, "images": [{"uri": "{{uri}}"}]}""");
        ModLoadException e = WithMod(
            """{"op": "override", "type": "fighter", "id": "base:fighter:3", "model": "ship.gltf"}""",
            dir => Assert.Throws<ModLoadException>(() => ModLoader.Load(GameDir.Path, dir, ["m"])), ("ship.gltf", gltf));
        Assert.Contains("only data: URIs and files inside the mod folder", e.Message);
    }

    /// <summary>A .glb model whose JSON chunk names a file outside the mod folder is refused.</summary>
    [GameFact]
    public void AGlbModelNamingAFileOutsideTheModFolderIsRefused()
    {
        byte[] json = System.Text.Encoding.UTF8.GetBytes(
            """{"asset": {"version": "2.0"}, "buffers": [{"uri": "../outside.bin"}]}""");
        byte[] glb = [.. "glTF"u8, .. BitConverter.GetBytes(2), .. BitConverter.GetBytes(20 + json.Length),
            .. BitConverter.GetBytes(json.Length), .. "JSON"u8, .. json];
        ModLoadException e = WithMod(
            """{"op": "override", "type": "fighter", "id": "base:fighter:3", "model": "ship.glb"}""",
            dir => Assert.Throws<ModLoadException>(() => ModLoader.Load(GameDir.Path, dir, ["m"])), ("ship.glb", glb));
        Assert.Contains("only data: URIs and files inside the mod folder", e.Message);
    }

    /// <summary>A .gltf model whose buffer file is larger than the model cap is refused.</summary>
    [GameFact]
    public void AGltfModelWithABufferLargerThanTheCapIsRefused()
    {
        byte[] gltf = System.Text.Encoding.UTF8.GetBytes(
            """{"asset": {"version": "2.0"}, "buffers": [{"uri": "big.bin"}]}""");
        ModLoadException e = WithMod(
            """{"op": "override", "type": "fighter", "id": "base:fighter:3", "model": "ship.gltf"}""",
            dir =>
            {
                // A sparse file: cheap to create, over the 64 MB cap by one byte.
                using (FileStream f = File.Create(Path.Combine(dir, "m", "big.bin")))
                {
                    f.SetLength(64L * 1048576 + 1);
                }

                return Assert.Throws<ModLoadException>(() => ModLoader.Load(GameDir.Path, dir, ["m"]));
            }, ("ship.gltf", gltf));
        Assert.Contains("with the files it names is larger than 64 MB", e.Message);
    }

    /// <summary>Fields load under their names; the old offset names are refused.</summary>
    [GameFact]
    public void FieldsLoadUnderTheirNames()
    {
        GameDefinitions d = WithMod(
            """{"op": "override", "type": "fighter", "id": "base:fighter:3", "torpedoes": 7, "bombardment": 9}""",
            dir => ModLoader.Load(GameDir.Path, dir, ["m"]));
        FighterRecord f = d.Fighters.Single(r => r.Common.Ref == SdRef.Make(Families.Fighter, 3));
        Assert.Equal(7u, f.Torpedoes);
        Assert.Equal(9u, f.Bombardment);
        ModLoadException e = WithMod(
            """{"op": "override", "type": "fighter", "id": "base:fighter:3", "unk98": 7}""",
            dir => Assert.Throws<ModLoadException>(() => ModLoader.Load(GameDir.Path, dir, ["m"])));
        Assert.Contains("unk98: unknown field for FIGHTSD records", e.Message);
    }

    /// <summary>A .gltf model naming data: URIs and files inside the mod folder loads.</summary>
    [GameFact]
    public void AGltfModelNamingFilesInsideTheModFolderLoads()
    {
        byte[] gltf = System.Text.Encoding.UTF8.GetBytes(
            """{"asset": {"version": "2.0"}, "buffers": [{"uri": "data:application/octet-stream;base64,AAAA"}, {"uri": "ship.bin"}], "images": [{"uri": "tex/../ship.png"}]}""");
        GameDefinitions d = WithMod(
            """{"op": "override", "type": "fighter", "id": "base:fighter:3", "model": "ship.gltf"}""",
            dir => ModLoader.Load(GameDir.Path, dir, ["m"]), ("ship.gltf", gltf));
        Assert.EndsWith("ship.gltf", d.Models[SdRef.Make(Families.Fighter, 3)]);
    }

    /// <summary>A mod model larger than the cap is refused.</summary>
    [GameFact]
    public void AModModelLargerThanTheCapIsRefused()
    {
        ModLoadException e = WithMod(
            """{"op": "override", "type": "fighter", "id": "base:fighter:3", "model": "ship.glb"}""",
            dir =>
            {
                using (FileStream f = File.Create(Path.Combine(dir, "m", "ship.glb")))
                {
                    f.SetLength(65L * 1048576);
                }

                return Assert.Throws<ModLoadException>(() => ModLoader.Load(GameDir.Path, dir, ["m"]));
            });
        Assert.Contains("is larger than 64 MB", e.Message);
    }

    /// <summary>Checks which bitmap draws a system picture in the 25th Anniversary install.</summary>
    [GameFact]
    public void SystemPictureBitmapsOfTheInstall()
    {
        var strategy = PeResources.Load(Path.Combine(GameDir.Path, "STRATEGY.DLL"));
        Assert.Equal((ushort)14001, SystemPictures.Bitmap(strategy, 1));
        Assert.Equal((ushort)14200, SystemPictures.Bitmap(strategy, 200));
        Assert.Null(SystemPictures.Bitmap(strategy, 0));
        Assert.Null(SystemPictures.Bitmap(strategy, 201));
    }

    // Refusals: one temporary mod per case.

    static ModLoadException Refused(string records, string? manifest = null,
        params (string Id, string Manifest, string Records)[] others)
    {
        string dir = Path.Combine(Path.GetTempPath(), "openswr-modtest-" + Guid.NewGuid().ToString("N"));
        void Write(string id, string m, string r)
        {
            Directory.CreateDirectory(Path.Combine(dir, id));
            File.WriteAllText(Path.Combine(dir, id, "mod.json"), m);
            File.WriteAllText(Path.Combine(dir, id, "defs.json"), $"{{\"records\": [{r}]}}");
        }
        try
        {
            foreach ((string Id, string Manifest, string Records) o in others)
            {
                Write(o.Id, o.Manifest, o.Records);
            }

            Write("bad", manifest ?? "{\"id\": \"bad\", \"version\": \"1\"}", records);
            return Assert.Throws<ModLoadException>(() =>
                ModLoader.Load(GameDir.Path, dir, [.. others.Select(o => o.Id), "bad"]));
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>Malformed mod records are refused with a message that says what is wrong.</summary>
    [GameTheory]
    // Families with an object class only; no new major characters, missions or HQ.
    [InlineData("""{"op": "add", "type": "capitalShip", "id": "x", "name": "X", "family": 21}""",
        "bad defs.json: bad:x: family: capitalShip family must be one of capitalShip, deathStar")]
    [InlineData("""{"op": "add", "type": "majorCharacter", "id": "x", "name": "X"}""",
        "bad defs.json: x: majorCharacter records cannot be added")]
    [InlineData("""{"op": "add", "type": "mission", "id": "x", "name": "X"}""", "mission records cannot be added")]
    [InlineData("""{"op": "add", "type": "facility", "id": "x", "name": "X", "family": 32}""",
        "facility family must be one of ionCannon, gun, planetaryShield, deathStarShield, shipyard, trainingFacility, "
        + "constructionYard, mine, refinery")]
    // Hard-coded references.
    [InlineData("""{"op": "remove", "type": "system", "id": "base:coreSystem:265"}""",
        "bad defs.json: base:coreSystem:265: cannot be removed: the game code refers to base:coreSystem:265 directly")]
    [InlineData("""{"op": "remove", "type": "minorCharacter", "id": "base:minorCharacter:835"}""", "cannot be removed")]
    [InlineData("""{"op": "override", "type": "capitalShip", "id": "base:capitalShip:65", "family": 24}""",
        "bad defs.json: base:capitalShip:65: family: only allowed on add")]
    // At most 200 systems (the install has 200).
    [InlineData("""{"op": "add", "type": "system", "id": "x", "name": "X", "sector": "base:sector:22", "x": 330, "y": 650}""", "bad defs.json: bad:x: no free system Index left in 100–299")]
    // Group 1 <=> core systems; galaxy sizes 1-3; Coruscant's sector in every galaxy.
    [InlineData("""{"op": "override", "type": "system", "id": "base:rimSystem:130", "sector": "base:sector:23"}""",
        "bad defs.json: base:rimSystem:130: sector: family rimSystem in a sector of group 1")]
    [InlineData("""{"op": "override", "type": "sector", "id": "base:sector:22", "galaxySize": 4}""",
        "bad defs.json: base:sector:22: galaxySize: 1, 2 or 3")]
    [InlineData("""{"op": "override", "type": "sector", "id": "base:sector:36", "galaxySize": 2}""",
        "base:coreSystem:265: sector: its sector must have galaxySize 1")]
    [InlineData("""{"op": "override", "type": "system", "id": "base:rimSystem:130", "x": 900}""",
        "base:rimSystem:130: x / y: (900, 678) must lie in its sector's box")]
    // Quotas.
    [InlineData("""{"op": "override", "type": "sideParam", "id": "SetupLoyalShare", "value": 0}""",
        "galaxy size 1, settings column 1: 30 core systems give the Empire a quota of 0; the Empire capital "
        + "(base:coreSystem:265) needs 1")]
    // Timer bases and divisors: a base of 0 would never end the day, a divisor of 0 throws on the first move.
    [InlineData("""{"op": "override", "type": "generalParam", "id": "DagobahDays", "value": 0}""",
        "general parameter DagobahDays, column 1: 0 must be at least 1")]
    [InlineData("""{"op": "override", "type": "generalParam", "id": "TravelDistanceDivisor", "value": 0}""",
        "general parameter TravelDistanceDivisor, column 1: 0 must be at least 1")]
    [InlineData("""{"op": "override", "type": "generalParam", "id": "AssaultFireDivisor", "value": 0}""",
        "general parameter AssaultFireDivisor, column 1: 0 must be at least 1")]
    [InlineData("""{"op": "override", "type": "generalParam", "id": "DuelLeadershipDivisor", "value": 0}""",
        "general parameter DuelLeadershipDivisor, column 1: 0 must be at least 1")]
    [InlineData("""{"op": "override", "type": "generalParam", "id": "DefenseLeadershipDivisor", "value": 0}""",
        "general parameter DefenseLeadershipDivisor, column 1: 0 must be at least 1")]
    [InlineData("""{"op": "override", "type": "generalParam", "id": "BombardLeadershipDivisor", "value": 0}""",
        "general parameter BombardLeadershipDivisor, column 1: 0 must be at least 1")]
    [InlineData("""{"op": "override", "type": "generalParam", "id": "UprisingLeadershipDivisor", "value": 0}""",
        "general parameter UprisingLeadershipDivisor, column 1: 0 must be at least 1")]
    [InlineData("""{"op": "override", "type": "generalParam", "id": "DagobahDaysPerPercent", "value": 0}""",
        "general parameter DagobahDaysPerPercent, column 1: 0 must be at least 1")]
    [InlineData("""{"op": "override", "type": "generalParam", "id": "DeathStarSupportDivisor", "value": 0}""",
        "general parameter DeathStarSupportDivisor, column 1: 0 must be at least 1")]
    [InlineData("""{"op": "override", "type": "generalParam", "id": "DeathStarSupportChangeDivisor", "value": 0}""",
        "general parameter DeathStarSupportChangeDivisor, column 1: 0 must be at least 1")]
    [InlineData("""{"op": "override", "type": "generalParam", "id": "GarrisonSupportPerTroop", "value": 0}""",
        "general parameter GarrisonSupportPerTroop, column 1: 0 must be at most -1")]
    [InlineData("""{"op": "override", "type": "generalParam", "id": "GarrisonSupportPerTroop", "value": 5}""",
        "general parameter GarrisonSupportPerTroop, column 1: 5 must be at most -1")]
    // Research orders, side flags, field ranges, cross-references.
    [InlineData("""{"op": "add", "type": "capitalShip", "id": "x", "name": "X", "from": "base:capitalShip:64"}""",
        "researchOrder: order 2 is used by base:capitalShip:64, base:capitalShip:143 for the Alliance at producer "
        + "shipyard")]
    [InlineData("""{"op": "add", "type": "minorCharacter", "id": "x", "name": "X", "alliance": 1, "empire": 1}""",
        "bad defs.json: bad:x: alliance / empire: a character belongs to exactly one side")]
    [InlineData("""{"op": "add", "type": "capitalShip", "id": "x", "name": "X", "alliance": 1}""",
        "bad defs.json: bad:x: hull: must be > 0")]
    [InlineData("""{"op": "add", "type": "specialForce", "id": "x", "name": "X", "alliance": 1, "missionMask": 1}""",
        "missionMask: 1 shares bits with base:specialForce:1")]
    [InlineData("""{"op": "override", "type": "system", "id": "base:rimSystem:130", "sector": "nowhere"}""",
        "bad defs.json: base:rimSystem:130: sector: no record 'bad:nowhere'")]
    [InlineData("""{"op": "override", "type": "sector", "id": "base:sector:22", "x": 70000}""",
        "bad defs.json: base:sector:22: x: a decimal JSON integer 0–65535")]
    [InlineData("""{"op": "override", "type": "sector", "id": "base:sector:22", "colour": 3}""",
        "bad defs.json: base:sector:22: colour: unknown field for SECTORSD records")]
    [InlineData("""{"op": "add", "type": "fighter", "id": "x", "from": "base:fighter:3", "name": "X", "picture": "missing.png"}""", "bad defs.json: bad:x: picture: file 'missing.png' not found")]
    [InlineData("""{"op": "add", "type": "fighter", "id": "x", "from": "base:fighter:3"}""",
        "bad defs.json: bad:x: name: required on add")]
    [InlineData("""{"op": "override", "type": "fighter", "id": "base:fighter:3", "picture": "defs.json"}""",
        "bad defs.json: base:fighter:3: picture: a .png path relative to the mod folder")]
    [InlineData("""{"op": "override", "type": "fighter", "id": "base:fighter:3", "picture": "../x.png"}""",
        "bad defs.json: base:fighter:3: picture: must lie inside the mod folder")]
    [InlineData("""{"op": "override", "type": "fighter", "id": "base:fighter:3", "model": "ship.obj"}""",
        "bad defs.json: base:fighter:3: model: a .glb or .gltf path relative to the mod folder")]
    [InlineData("""{"op": "override", "type": "fighter", "id": "base:fighter:3", "model": "ship.glb"}""",
        "bad defs.json: base:fighter:3: model: file 'ship.glb' not found")]
    [InlineData("""{"op": "override", "type": "fighter", "id": "base:fighter:3", "description": 5}""",
        "bad defs.json: base:fighter:3: description: a string")]
    [InlineData("""{"op": "override", "type": "fighter", "id": "base:capitalShip:65", "hull": 5}""",
        "type: 'base:capitalShip:65' is not a fighter record")]
    // Tables.
    [InlineData("""{"op": "replace", "type": "table", "id": "SYFCCRTB", "entries": [{"key": 50, "value": 0}, {"key": 10, "value": "base:mine:1"}]}""", "bad defs.json: SYFCCRTB entries[1].key: keys must ascend")]
    [InlineData("""{"op": "replace", "type": "table", "id": "SYFCCRTB", "entries": [{"key": 0, "value": "base:capitalShip:65"}]}""", "SYFCCRTB key 0: value base:capitalShip:65 is not a facility type")]
    [InlineData("""{"op": "replace", "type": "seedTable", "id": "CMUNALTB", "entries": [{"key": 1, "items": ["base:capitalShip:128"]}]}""", "CMUNALTB key 1: items[0]: base:capitalShip:128 is not available to the Alliance")]
    [InlineData("""{"op": "replace", "type": "seedTable", "id": "CMUNXXTB", "entries": [{"key": 1, "items": [null]}]}""", "id: no seedTable 'CMUNXXTB'")]
    [InlineData("""{"op": "remove", "type": "system", "id": "base:rimSystem:110"}, {"op": "add", "type": "system", "id": "x", "name": "X", "sector": "base:sector:22", "x": 330, "y": 650}""", "base:sector:22: systems: 11 systems in this sector, at most 10")]
    // Values of the wrong JSON kind and bad paths are record errors, never a crash.
    [InlineData("""{"op": "override", "type": "capitalShip", "id": "base:capitalShip:65", "producer": 5}""",
        "bad defs.json: record 0:")]
    [InlineData("""{"op": "replace", "type": "table", "id": "SYFCCRTB", "entries": [{"key": "5", "value": 0}]}""",
        "entries[0]: key: an integer")]
    [InlineData("""{"op": "replace", "type": "table", "id": "SYFCCRTB", "entries": [{"key": 0, "value": true}]}""",
        "entries[0]: value: must be an integer, a record id or null")]
    [InlineData("""{"op": "replace", "type": "seedTable", "id": "CMUNALTB", "entries": [{"key": 1, "items": [true]}]}""", "entries[0]: items[0]: must be an integer, a record id or null")]
    // Arcs whose sum would wrap the attack strength.
    [InlineData("""{"op": "override", "type": "capitalShip", "id": "base:capitalShip:65", "fore": {"turbolaser": 2147483647}, "aft": {"turbolaser": 1}}""",
        "attackStrength.turbolaser: arcs sum above 2147483647")]
    // The old hex forms (no 0x prefix either) and numbers written as strings are refused, with a message that says
    // what to write.
    [InlineData("""{"op": "add", "type": "capitalShip", "id": "x", "name": "X", "family": "15"}""",
        "family: capitalShip family must be one of capitalShip, deathStar")]
    [InlineData("""{"op": "add", "type": "fighter", "id": "x", "name": "X", "from": "base:14000041"}""",
        "'base:14000041' is not a record id; write base:<family>:<index>, e.g. base:capitalShip:65")]
    [InlineData("""{"op": "override", "type": "capitalShip", "id": "base:14000041", "hull": 5}""",
        "'base:14000041' is not a record id; write base:<family>:<index>, e.g. base:capitalShip:65")]
    [InlineData("""{"op": "override", "type": "generalParam", "id": "1E32", "value": 50}""",
        "no generalParam '1E32' in GNPRTB; write the parameter name, e.g. CorePopulatedChance, or its decimal id")]
    [InlineData("""{"op": "override", "type": "generalParam", "id": "0x1E32", "value": 50}""",
        "no generalParam '0x1E32' in GNPRTB")]
    [InlineData("""{"op": "override", "type": "sideParam", "id": "0x1400", "value": 5}""",
        "no sideParam '0x1400' in SDPRTB; write the parameter name, e.g. MinorCharactersSmall")]
    [InlineData("""{"op": "add", "type": "capitalShip", "id": "x", "name": "X", "family": "0x14"}""",
        "family: capitalShip family must be one of capitalShip, deathStar")]
    [InlineData("""{"op": "override", "type": "capitalShip", "id": "base:capitalShip:65", "hull": "0x10"}""",
        "hull: a decimal JSON integer 0")]
    [InlineData("""{"op": "override", "type": "fighter", "id": "base:fighter:3", "family": 24}""",
        "family: only allowed on add")]
    [InlineData("""{"op": "override", "type": "fighter", "id": "base:fighter:3", "picture": "a\u0000.png"}""",
        "bad defs.json: record 0:")]
    public void RefusesWithAClearError(string record, string expected)
    {
        ModLoadException e = Refused(record);
        output.WriteLine(e.Message);
        Assert.Contains(e.Errors, x => x.Contains(expected));
    }

    /// <summary>A bad base id is reported once, not again as a missing record.</summary>
    [GameFact]
    public void ReportsABadBaseIdOnce()
    {
        // The id form error says what to write; a second "no record" error for the same id would only repeat it.
        ModLoadException e = Refused("""
            {"op": "override", "type": "capitalShip", "id": "base:14000041", "hull": 5},
            {"op": "add", "type": "fighter", "id": "x", "name": "X", "from": "base:14000041"},
            {"op": "replace", "type": "table", "id": "SYFCCRTB", "entries": [{"key": 0, "value": "base:14000041"}]}
            """);
        output.WriteLine(e.Message);
        Assert.Equal(3, e.Errors.Count(x => x.Contains("'base:14000041' is not a record id")));
        Assert.DoesNotContain(e.Errors, x => x.Contains("no record 'base:14000041'"));
    }

    /// <summary>Manifest errors are refused.</summary>
    [GameFact]
    public void RefusesManifestErrors()
    {
        Assert.Contains("bad mod.json: version: required", Refused("", "{\"id\": \"bad\"}").Message);
        Assert.Contains("bad mod.json: id: must be \"bad\"",
            Refused("", "{\"id\": \"other\", \"version\": \"1\"}").Message);
        Assert.Contains("bad mod.json: requires: mod 'core' is not enabled",
            Refused("", "{\"id\": \"bad\", \"version\": \"1\", \"requires\": [\"core\"]}").Message);
        Assert.Contains("bad mod.json: conflicts: mod 'core' is enabled too",
            Refused("", "{\"id\": \"bad\", \"version\": \"1\", \"conflicts\": [\"core\"]}",
            ("core", "{\"id\": \"core\", \"version\": \"1\"}", "")).Message);
        // NUL in a path.
        Assert.Contains("bad mod.json:",
            Refused("", "{\"id\": \"bad\", \"version\": \"1\", \"galaxyPicture\": \"g\\u0000.png\"}").Message);
    }

    /// <summary>Bad picture files are refused.</summary>
    [GameFact]
    public void RefusesBadPictureFiles()
    {
        string dir = Path.Combine(Path.GetTempPath(), "openswr-modtest-" + Guid.NewGuid().ToString("N")),
            mod = Path.Combine(dir, "art");
        try
        {
            Directory.CreateDirectory(mod);
            File.WriteAllText(Path.Combine(mod, "fake.png"), "not a picture");
            File.Copy(Path.Combine(ModsDir, "testmod", "art", "cinder.png"), Path.Combine(mod, "square.png"));
            File.WriteAllText(Path.Combine(mod, "mod.json"),
                "{\"id\": \"art\", \"version\": \"1\", \"galaxyPicture\": \"square.png\"}");
            File.WriteAllText(Path.Combine(mod, "defs.json"),
                """{"records": [{"op": "override", "type": "fighter", "id": "base:fighter:3", "picture": "fake.png"}]}""");
            ModLoadException e = Assert.Throws<ModLoadException>(() => ModLoader.Load(GameDir.Path, dir, ["art"]));
            Assert.Contains("art mod.json: galaxyPicture: 37×37 must have the galaxy's shape 607×437", e.Message);
            File.WriteAllText(Path.Combine(mod, "mod.json"), "{\"id\": \"art\", \"version\": \"1\"}");
            e = Assert.Throws<ModLoadException>(() => ModLoader.Load(GameDir.Path, dir, ["art"]));
            Assert.Contains("art defs.json: base:fighter:3: picture: 'fake.png' is not a PNG file.", e.Message);
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>The loader finds the available mods.</summary>
    [Fact]
    public void FindsTheAvailableMods()
    {
        ModManifest found = Assert.Single(ModLoader.Available(ModsDir));
        Assert.Equal(("testmod", "openswr test content", "1.0"), (found.Id, found.Name, found.Version));
        Assert.EndsWith("galaxy.png", found.GalaxyPicture);
        Assert.Empty(ModLoader.Available(Path.Combine(ModsDir, "missing")));
    }

    /// <summary>The base id list has one line per install record.</summary>
    [GameFact]
    public void ListsTheBaseIds()
    {
        List<string> lines = ModLoader.BaseIds(GameDir.Path);
        GameDefinitions d = Definitions;
        Assert.Equal(d.Sectors.Count + d.Systems.Count + d.CapitalShips.Count + d.Fighters.Count + d.Troops.Count
            + d.Facilities.Count
            + d.DefenseFacilities.Count + d.MajorCharacters.Count + d.MinorCharacters.Count + d.SpecialForces.Count
            + d.Missions.Count, lines.Count);
        Assert.Matches("^base:capitalShip:65\tcapitalShip\t.+$",
            lines.Single(l => l.StartsWith("base:capitalShip:65\t")));
        Assert.Matches("^base:coreSystem:265\tsystem\t.+$", lines.Single(l => l.StartsWith("base:coreSystem:265\t")));
        Assert.All(lines, l => Assert.Matches("^base:[a-zA-Z]+:[0-9]+\t[a-zA-Z]+\t", l));
    }

    /// <summary>Base ids print as family name and decimal index and parse back to the same SdRef.</summary>
    [Fact]
    public void BaseIdsRoundTrip()
    {
        // A record id is its family by name and its index in decimal; the family may also be written as its number.
        Assert.Equal("base:capitalShip:65", FamilyNames.BaseId(SdRef.Make(Families.CapitalShip, 65)));
        Assert.Equal("base:coreSystem:265", FamilyNames.BaseId(SdRef.Make(Families.CoreSystem, 265)));
        Assert.Equal("base:sector:22", FamilyNames.BaseId(SdRef.Make(Families.Sector, 22)));
        Assert.Equal("base:espionage:19", FamilyNames.BaseId(SdRef.Make((uint)MissionKind.Espionage, 19)));
        // A family without a name: its number.
        Assert.Equal("base:200:5", FamilyNames.BaseId(SdRef.Make(200, 5)));
        foreach (uint sdRef in new[] { SdRef.Make(Families.CapitalShip, 65), SdRef.Make(Families.CoreSystem, 265),
            SdRef.Make(Families.Sector, 22), SdRef.Make(200, 5) })
        {
            Assert.True(FamilyNames.TryParseBaseId(FamilyNames.BaseId(sdRef), out uint back) && back == sdRef);
        }

        Assert.True(FamilyNames.TryParseBaseId("base:20:65", out uint byNumber)
            && byNumber == SdRef.Make(Families.CapitalShip, 65));
        foreach (string bad in new[] { "base:14000041", "base:capitalShip:4A", "base:capitalShip:+65",
            "base:capitalShip:16777216", "base:nosuch:1", "base:capitalShip", "capitalShip:65" })
        {
            Assert.False(FamilyNames.TryParseBaseId(bad, out _), bad);
        }
    }

    /// <summary>Covers parameter override by name and by number.</summary>
    [GameFact]
    public void ParameterOverrideByNameAndByNumber()
    {
        // The parameter named CorePopulatedChance is row 7730; the same row by its decimal id.
        static int[] Row(GameDefinitions d) => d.GeneralParams.Single(p => p.ParamId == 7730).Values;
        GameDefinitions byName = WithMod(
            """{"op": "override", "type": "generalParam", "id": "CorePopulatedChance", "value": 50}""", dir =>
            ModLoader.Load(GameDir.Path, dir, ["m"]));
        GameDefinitions byNumber = WithMod("""{"op": "override", "type": "generalParam", "id": "7730", "value": 50}""",
            dir => ModLoader.Load(GameDir.Path, dir, ["m"]));
        Assert.Equal(Enumerable.Repeat(50, Row(byName).Length), Row(byName));
        Assert.Equal(Row(byName), Row(byNumber));
    }

    /// <summary>Later mods build on the records of earlier ones.</summary>
    [GameFact]
    public void LaterModsBuildOnEarlierOnes()
    {
        // A second mod overrides and removes records of the first, by their ids.
        string dir = Path.Combine(Path.GetTempPath(), "openswr-modtest-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "second"));
            File.WriteAllText(Path.Combine(dir, "second", "mod.json"),
                "{\"id\": \"second\", \"version\": \"2\", \"requires\": [\"testmod\"]}");
            File.WriteAllText(Path.Combine(dir, "second", "defs.json"), """
                {"records": [
                  {"op": "override", "type": "capitalShip", "id": "testmod:warden", "hull": 1200, "name": "Warden Mk II"},
                  {"op": "remove", "type": "system", "id": "testmod:kiln"},
                  {"op": "override", "type": "generalParam", "id": "CorePopulatedChance", "values": [50, 50, 50, 50, 50, 50, 50, 50]}
                ]}
                """);
            foreach (string sub in Directory.GetDirectories(ModsDir))
            {
                CopyDir(sub, Path.Combine(dir, Path.GetFileName(sub)));
            }

            GameDefinitions d = ModLoader.Load(GameDir.Path, dir, ["testmod", "second"]);
            CapitalShipRecord warden = d.CapitalShips.Single(s =>
                s.Common.Ref == SdRef.Make(Families.CapitalShip, 143));
            Assert.Equal((1200u, "Warden Mk II"), (warden.Hull, d.Names[warden.Common.Ref]));
            Assert.Equal(194, d.Systems.Count);
            Assert.Equal(50, d.GeneralParams.Single(p => p.ParamId == 7730).Values[3]);
            Assert.Equal([("testmod", "1.0"), ("second", "2")], d.Mods);
            Assert.Contains("must come before",
                Assert.Throws<ModLoadException>(() =>
                ModLoader.Load(GameDir.Path, dir, ["second", "testmod"])).Message);
        }
        finally { Directory.Delete(dir, true); }
    }

    static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string f in Directory.GetFiles(from))
        {
            File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        }

        foreach (string d in Directory.GetDirectories(from))
        {
            CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
        }
    }
}
