using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Marks a unit as a soldier that uses command slots (e.g. Warden: 1, Sunforge Cannon: 3).
/// Workers and commanders don't have this component.
/// </summary>
public class CommandCost : MonoBehaviour
{
    private static readonly List<CommandCost> all = new List<CommandCost>();

    /// <summary>All living soldiers that use command slots.</summary>
    public static IReadOnlyList<CommandCost> All => all;

    [Tooltip("How many command slots this unit uses.")]
    [SerializeField] private int cost = 1;

    public int Cost => cost;

    private void OnEnable()
    {
        if (!all.Contains(this))
        {
            all.Add(this);
        }
    }

    private void OnDisable()
    {
        all.Remove(this);
    }

    private void OnValidate()
    {
        cost = Mathf.Max(0, cost);
    }
}