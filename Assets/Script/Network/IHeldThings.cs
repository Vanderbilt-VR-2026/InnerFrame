using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// On a player's avatar: shared things this player has in their hands that aren't NetworkGrabbables (Almond Studio's brush,
/// The Starry Night's lantern, the Bedroom's mirror...), so the hand stays on them while the player walks
/// (PlayerAvatarBody.CheckHeld) instead of swinging at the side.
/// </summary>
public interface IHeldThings
{
    /// <summary>Adds where each one is, in the world.</summary>
    void AddHeld(List<Vector3> at);
}
