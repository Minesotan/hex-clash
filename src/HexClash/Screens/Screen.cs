namespace HexClash.Screens;

public abstract class Screen
{
    protected readonly HexGame G;
    protected Screen(HexGame game) => G = game;

    public virtual void Enter() { }
    /// <summary>Called when the screen is replaced or the game exits.</summary>
    public virtual void Leave() { }
    public abstract void Update();
    public abstract void Draw();
}
