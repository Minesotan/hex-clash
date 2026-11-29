using Microsoft.Xna.Framework.Graphics;

namespace HexClash;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Multisample anti-aliasing isn't available on every OpenGL driver (some Linux setups,
        // virtual machines). If the graphics device can't be created with it, retry without.
        bool multisample = Environment.GetEnvironmentVariable("HEXCLASH_NO_MSAA") != "1";
        try
        {
            Run(multisample);
        }
        catch (NoSuitableGraphicsDeviceException) when (multisample)
        {
            Run(multisample: false);
        }
    }

    private static void Run(bool multisample)
    {
        using var game = new HexGame(multisample);
        game.Run();
    }
}
