/// <summary>
/// A weapon model that animates itself in the player's hands (the balisong opening and closing, the karambit
/// spinning on its ring). The first-person view model (<see cref="PlayerController"/>) finds it on the model it has
/// just built (GetComponentInChildren) and asks it to play the draw when the weapon comes out and the inspect on F;
/// the hand's own movement (bob, kick, the inspect's lift and turn) stays with the view model.
/// Models in the third-person view, the inventory preview and bots' hands never get asked, so they keep the held pose.
/// </summary>
public interface IViewModelMoves
{
    /// <summary>Plays the draw from its start; returns how long it takes in seconds (0: none).</summary>
    float Draw();

    /// <summary>Plays the inspect from its start; returns how long it takes in seconds.</summary>
    float Inspect();

    /// <summary>Ends whatever is playing at once and snaps back to the held pose (firing, reloading, switching, dying).</summary>
    void Stop();
}
