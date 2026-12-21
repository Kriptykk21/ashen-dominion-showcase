using UnityEngine;

/// <summary>Which side something belongs to.</summary>
public enum TeamId
{
    Player,
    Enemy,
    Neutral,

    /// <summary>The hollows guarding the old camps on the map: hostile to both sides.</summary>
    Hollow
}

/// <summary>
/// Marks a unit or building as belonging to a team.
/// Objects without a Team component count as Player.
/// Neutral is hostile to nobody; Hollow is hostile to everyone except other hollows.
/// </summary>
public class Team : MonoBehaviour
{
    [SerializeField] private TeamId id = TeamId.Player;

    public TeamId Id => id;

    /// <summary>Changes the team. Call right after spawning, before Start runs.</summary>
    public void SetTeam(TeamId newId)
    {
        id = newId;
    }

    /// <summary>
    /// Gives a spawned object a team (adds a Team component if needed).
    /// Player objects without a Team component are already Player, so nothing is added for them.
    /// </summary>
    public static void Assign(GameObject target, TeamId team)
    {
        if (target == null)
        {
            return;
        }

        Team existing = target.GetComponent<Team>();

        if (existing != null)
        {
            existing.SetTeam(team);
            return;
        }

        if (team != TeamId.Player)
        {
            target.AddComponent<Team>().SetTeam(team);
        }
    }

    /// <summary>The team of any object (Player if it has no Team component).</summary>
    public static TeamId Of(Component component)
    {
        if (component == null)
        {
            return TeamId.Neutral;
        }

        Team team = component.GetComponentInParent<Team>();
        return team != null ? team.id : TeamId.Player;
    }

    /// <summary>Are these two objects on opposing sides? Neutral is hostile to nobody; hollows fight both sides.</summary>
    public static bool AreEnemies(Component a, Component b)
    {
        TeamId teamA = Of(a);
        TeamId teamB = Of(b);

        if (teamA == TeamId.Neutral || teamB == TeamId.Neutral)
        {
            return false;
        }

        return teamA != teamB;
    }

    /// <summary>Is this team hostile to the player (the enemy side or the hollows)?</summary>
    public static bool IsHostileToPlayer(TeamId team)
    {
        return team == TeamId.Enemy || team == TeamId.Hollow;
    }

    /// <summary>Is this object controlled by the player?</summary>
    public static bool IsPlayer(Component component)
    {
        return Of(component) == TeamId.Player;
    }
}