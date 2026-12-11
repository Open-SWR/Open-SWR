using OpenSWR.Data;
using OpenSWR.Data.Advisor;

namespace OpenSWR.Tests;

/// <summary>Tests for the advisor code.</summary>
public class AdvisorTests
{
    static readonly ushort[] Registered = [4, 5, 17, 18, 19, 20, 21];

    /// <summary>Every advisor script step names a sprite command entry that exists in its sprite DLL.</summary>
    [GameTheory]
    [InlineData("C3POACT.SPT", "ALSPRITE.DLL")]
    [InlineData("IMP22ACT.SPT", "EMSPRITE.DLL")]
    public void EveryScriptStepResolves(string script, string spriteDll)
    {
        var dll = new SpriteDll(PeResources.Load(GameDir.File(spriteDll)));
        var steps = SptFile.Read(File.ReadAllBytes(GameDir.File(Path.Combine("GData", script))))
            // The briefing DLL is absent in this install.
            .SelectMany(a => a.Steps).Where(s => !s.Briefing).ToList();

        int clips = 0;
        int silent = 0;
        foreach (SptStep step in steps)
        {
            SpriteCommand command = dll.Command(step.RcId);
            if (!Registered.Contains(command.Type))
            {
                // Type 3: no prototype, plays nothing.
                continue;
            }

            switch (command.Type)
            {
                case SpriteCommand.Clip or SpriteCommand.VoiceClip:
                    AdvisorClip clip = dll.Clip(command.ResId);
                    IndexedFrames frames = dll.ClipFrames(clip);
                    Assert.Equal(clip.FrameCount, frames.Frames.Count);
                    Assert.Equal(9, clip.VoiceModule);
                    clips++;
                    if (dll.Wave(clip.VoiceWave) is null)
                    {
                        silent++;
                    }

                    break;
                case SpriteCommand.Still or SpriteCommand.SecondaryStill:
                    dll.Bitmap(dll.Words(command.ResId)[0]);
                    break;
                case SpriteCommand.Relay:
                    ushort[] relay = dll.Words(command.ResId);
                    dll.Bitmap(relay[1]);
                    Assert.Contains(dll.Command(relay[2]).Type, Registered);
                    break;
            }
        }
        Assert.True(clips > 50);
        Assert.True(silent < clips / 2, $"{silent} of {clips} clips have no voice WAVE");
    }

    /// <summary>A clip's frames are its base bitmap with each delta added on top of the frame before.</summary>
    [GameFact]
    public void ClipFramesAddDeltasOntoBase()
    {
        var dll = new SpriteDll(PeResources.Load(GameDir.File("ALSPRITE.DLL")));
        IndexedFrames frames = dll.ClipFrames(new AdvisorClip(0, 0, 9, 7, 2001));
        Assert.Equal((67, 116, 7), (frames.Width, frames.Height, frames.Frames.Count));
        // Same reference as RleImageTests.DeltaChainMatchesReference (base 2001 + deltas 2002-2007).
        Assert.Equal("223831342680543915035766949218346307024", Digest.Md5(frames.Frames[6]));
        Assert.Equal(SpriteDll.TransparentIndex, frames.Frames[0][0]);
    }
}
