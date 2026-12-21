using UnityEngine;

/// <summary>
/// Base class for a computer opponent that plays one faction (AIController = Lantern Kingdom, CultAI = Cult).
/// The faction's AI Prefab (in its Faction Data) has one of these; MatchSetup spawns it and sets its team.
/// </summary>
public abstract class FactionAI : MonoBehaviour
{
    /// <summary>Sets which team this AI plays (call right after spawning it, before its Start runs).</summary>
    public abstract void SetTeam(TeamId newTeam);

    /// <summary>The team this AI plays.</summary>
    public abstract TeamId AITeam { get; }

    /// <summary>A short summary of what the AI is doing or waiting for (shown in the match report).</summary>
    public virtual string StatusReport => string.Empty;
}