using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>The resources of Ashen Dominion. Umbra is used by the Cult of the Long Night.</summary>
public enum ResourceType
{
    Ash,
    Embers,
    Cinders,
    Umbra
}

/// <summary>An amount of one resource, used for costs (e.g. a beacon costs 50 Embers).</summary>
[Serializable]
public struct ResourceAmount
{
    public ResourceType Type;
    public int Amount;

    public ResourceAmount(ResourceType type, int amount)
    {
        Type = type;
        Amount = amount;
    }
}

/// <summary>
/// Holds one team's resources. Each team has its own ResourceManager in the scene
/// (e.g. one for the Player, one for the Enemy). Use ResourceManager.For(team) to get it.
/// ResourceManager.Instance is the Player's, for the UI.
/// </summary>
public class ResourceManager : MonoBehaviour
{
    private static readonly Dictionary<TeamId, ResourceManager> byTeam = new Dictionary<TeamId, ResourceManager>();

    /// <summary>The Player's resources.</summary>
    public static ResourceManager Instance => For(TeamId.Player);

    /// <summary>The resources of a team, or null if that team has no ResourceManager in the scene.</summary>
    public static ResourceManager For(TeamId team)
    {
        return byTeam.TryGetValue(team, out ResourceManager manager) ? manager : null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        byTeam.Clear();
    }

    [Header("Owner")]
    [SerializeField] private TeamId team = TeamId.Player;

    [Header("Starting Resources")]
    [SerializeField] private int startingAsh = 50;

    [Tooltip("The guaranteed starting ember reserve, so openings aren't random.")]
    [SerializeField] private int startingEmbers = 150;

    [SerializeField] private int startingCinders = 0;

    [Tooltip("Umbra (Cult only). Forms in darkness around Cult buildings.")]
    [SerializeField] private int startingUmbra = 0;

    /// <summary>Called with the resource type and its new total whenever a resource changes.</summary>
    public event Action<ResourceType, int> ResourceChanged;

    private readonly Dictionary<ResourceType, int> amounts = new Dictionary<ResourceType, int>();

    public TeamId Team => team;

    private void Awake()
    {
        if (byTeam.TryGetValue(team, out ResourceManager existing) && existing != null && existing != this)
        {
            Debug.LogWarning($"More than one ResourceManager for team {team}. Destroying the extra one.");
            Destroy(this);
            return;
        }

        byTeam[team] = this;

        foreach (ResourceType type in Enum.GetValues(typeof(ResourceType)))
        {
            amounts[type] = 0;
        }

        amounts[ResourceType.Ash] = Mathf.Max(0, startingAsh);
        amounts[ResourceType.Embers] = Mathf.Max(0, startingEmbers);
        amounts[ResourceType.Cinders] = Mathf.Max(0, startingCinders);
        amounts[ResourceType.Umbra] = Mathf.Max(0, startingUmbra);
    }

    private void Start()
    {
        // Let any UI show the starting values.
        foreach (var pair in amounts)
        {
            ResourceChanged?.Invoke(pair.Key, pair.Value);
        }
    }

    private void OnDestroy()
    {
        if (byTeam.TryGetValue(team, out ResourceManager existing) && existing == this)
        {
            byTeam.Remove(team);
        }
    }

    /// <summary>How much of a resource this team has.</summary>
    public int Get(ResourceType type)
    {
        return amounts.TryGetValue(type, out int value) ? value : 0;
    }

    /// <summary>Adds an amount of a resource. Embers above the team's storage limit are lost (see EmberVault).</summary>
    public void Add(ResourceType type, int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        int current = Get(type);
        int capacity = Capacity(type);

        if (current >= capacity)
        {
            return;
        }

        amounts[type] = (int)Mathf.Min((long)current + amount, capacity);
        ResourceChanged?.Invoke(type, amounts[type]);
    }

    /// <summary>How much of a resource this team can hold (int.MaxValue = no limit).</summary>
    public int Capacity(ResourceType type)
    {
        return type == ResourceType.Embers ? EmberVault.CapacityFor(team) : int.MaxValue;
    }

    /// <summary>Is this resource limited for this team (e.g. the Kingdom's embers)?</summary>
    public bool IsCapped(ResourceType type)
    {
        return Capacity(type) != int.MaxValue;
    }

    /// <summary>Can this team pay all of these costs?</summary>
    public bool CanAfford(IReadOnlyList<ResourceAmount> costs)
    {
        if (costs == null)
        {
            return true;
        }

        // Sum costs per type first, in case the same type is listed twice.
        var totals = new Dictionary<ResourceType, int>();

        for (int i = 0; i < costs.Count; i++)
        {
            totals.TryGetValue(costs[i].Type, out int current);
            totals[costs[i].Type] = current + Mathf.Max(0, costs[i].Amount);
        }

        foreach (var pair in totals)
        {
            if (Get(pair.Key) < pair.Value)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Pays all costs if possible. Returns false and spends nothing if the team can't afford it.</summary>
    public bool TrySpend(IReadOnlyList<ResourceAmount> costs)
    {
        if (!CanAfford(costs))
        {
            return false;
        }

        if (costs == null)
        {
            return true;
        }

        for (int i = 0; i < costs.Count; i++)
        {
            int amount = Mathf.Max(0, costs[i].Amount);

            if (amount == 0)
            {
                continue;
            }

            amounts[costs[i].Type] = Get(costs[i].Type) - amount;
            ResourceChanged?.Invoke(costs[i].Type, amounts[costs[i].Type]);
        }

        return true;
    }

    /// <summary>Pays a single cost if possible.</summary>
    public bool TrySpend(ResourceType type, int amount)
    {
        return TrySpend(new[] { new ResourceAmount(type, amount) });
    }

    [ContextMenu("Debug: Add 100 Of Each")]
    private void DebugAddResources()
    {
        Add(ResourceType.Ash, 100);
        Add(ResourceType.Embers, 100);
        Add(ResourceType.Cinders, 100);
        Add(ResourceType.Umbra, 100);
    }
}