using System.Text.RegularExpressions;
using OpenSWR.Sim;

namespace OpenSWR.Tests;

/// <summary>Save helpers shared by the tests: a game's save bytes and its text without the UI generator state.</summary>
internal static class TestSaves
{
    /// <summary>The game saved to memory.</summary>
    internal static byte[] Save(GameState game)
    {
        using var stream = new MemoryStream();
        SaveGame.Save(game, stream);
        return stream.ToArray();
    }

    /// <summary>The save text without the UI generator state (a load's catalogue lists draw from it).</summary>
    internal static string Text(byte[] save)
        => Regex.Replace(System.Text.Encoding.UTF8.GetString(save), "\"uiRngState\":-?[0-9]+", "");
}
