using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lets a worker repair its team's damaged, finished buildings. Repairing costs ash
/// (1 ash per few points of health); it stops when the building is full or the ash runs out.
/// Player: select Lamplighters and right-click a damaged building of yours.
/// A damaged beacon is repaired first, then refueled (if the worker can refuel).
/// Put this on the Lamplighter prefab (needs Unit).
/// </summary>
[RequireComponent(typeof(Unit))]
public class Repairer : MonoBehaviour
{
    [Tooltip("Health restored per second.")]
    [SerializeField] private float repairPerSecond = 12f;

    [Tooltip("Health restored for every 1 ash spent.")]
    [SerializeField] private float healthPerAsh = 5f;

    [Tooltip("How close (to the building's edge) the worker must be to repair.")]
    [SerializeField] private float repairRange = 0.8f;

    [Tooltip("How often the worker updates its path to the building.")]
    [SerializeField] private float repathInterval = 1f;

    private static readonly List<Repairer> all = new List<Repairer>();

    private Unit unit;
    private Health target;
    private Collider2D targetCollider;
    private BeaconFuel beaconAfterRepair;
    private float prepaidHealth;
    private float repathTimer;
    private bool isWorking;

    /// <summary>True from the order until the repair is done or cancelled (walking there counts).</summary>
    public bool IsRepairing => target != null;

    /// <summary>The building being repaired (or null).</summary>
    public Health Target => target;

    /// <summary>How many workers are repairing this building right now.</summary>
    public static int CountRepairing(Health building)
    {
        int count = 0;

        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] != null && all[i].target == building)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Can this building be repaired by this worker's team right now?</summary>
    public bool CanRepair(Health building)
    {
        if (building == null || building.IsDead || building.Current >= building.Max)
        {
            return false;
        }

        Building info = building.GetComponent<Building>();

        return info != null && info.IsConstructed && Team.Of(building) == Team.Of(this);
    }

    private void Awake()
    {
        unit = GetComponent<Unit>();
    }

    private void OnEnable()
    {
        all.Add(this);
    }

    private void OnDisable()
    {
        all.Remove(this);
    }

    /// <summary>Walks to the building and repairs it. A beacon is refueled afterwards (if this unit can refuel).</summary>
    public void StartRepair(Health building)
    {
        if (!CanRepair(building))
        {
            return;
        }

        target = building;
        targetCollider = building.GetComponent<Collider2D>();
        beaconAfterRepair = building.GetComponent<BeaconFuel>();
        isWorking = false;
        repathTimer = 0f;
    }

    /// <summary>Stops repairing (e.g. a new order was given). Unused prepaid ash is kept for next time.</summary>
    public void Cancel()
    {
        target = null;
        targetCollider = null;
        beaconAfterRepair = null;
        isWorking = false;
    }

    private void Update()
    {
        if (target == null)
        {
            return;
        }

        if (target.IsDead)
        {
            Cancel();
            return;
        }

        if (target.Current >= target.Max)
        {
            Finish();
            return;
        }

        float distance = DistanceToTarget();

        if (distance > repairRange)
        {
            isWorking = false;
            repathTimer -= Time.deltaTime;

            if (repathTimer <= 0f || !unit.IsMoving)
            {
                repathTimer = repathInterval;
                unit.MoveTo(ApproachPoint());
            }

            return;
        }

        if (!isWorking)
        {
            isWorking = true;
            unit.Stop();
        }

        Repair(repairPerSecond * Time.deltaTime);
    }

    private void Repair(float amount)
    {
        // Pay ash in whole units, a little ahead of time.
        if (prepaidHealth < amount)
        {
            ResourceManager resources = ResourceManager.For(Team.Of(this));
            var cost = new List<ResourceAmount> { new ResourceAmount(ResourceType.Ash, 1) };

            if (resources == null || !resources.TrySpend(cost))
            {
                if (Team.IsPlayer(this))
                {
                    Debug.Log("Not enough ash to keep repairing.");
                }

                Cancel();
                return;
            }

            prepaidHealth += healthPerAsh;
        }

        float healed = Mathf.Min(amount, target.Max - target.Current);
        prepaidHealth -= healed;
        target.Heal(healed);
    }

    private void Finish()
    {
        BeaconFuel beacon = beaconAfterRepair;
        Cancel();

        // A repaired beacon gets refueled next, if this worker can do that.
        if (beacon != null && beacon.isActiveAndEnabled)
        {
            Refueler refueler = GetComponent<Refueler>();

            if (refueler != null)
            {
                refueler.StartRefuel(beacon);
            }
        }
    }

    private float DistanceToTarget()
    {
        Vector2 position = transform.position;

        if (targetCollider != null)
        {
            return Vector2.Distance(position, targetCollider.ClosestPoint(position));
        }

        return Mathf.Max(0f, Vector2.Distance(position, target.transform.position) - target.Radius);
    }

    /// <summary>The nearest free, walkable cell next to the building.</summary>
    private Vector3 ApproachPoint()
    {
        MapGrid map = MapGrid.Instance;
        Vector3 fallback = target.transform.position;

        if (map == null || targetCollider == null)
        {
            return fallback;
        }

        Bounds bounds = targetCollider.bounds;
        float step = Mathf.Max(0.1f, map.CellSize);
        Vector2Int min = map.WorldToCell(bounds.min - new Vector3(step, step, 0f));
        Vector2Int max = map.WorldToCell(bounds.max + new Vector3(step, step, 0f));

        Vector3 best = fallback;
        float bestDistance = float.MaxValue;

        for (int x = min.x; x <= max.x; x++)
        {
            for (int y = min.y; y <= max.y; y++)
            {
                Vector2Int cellPos = new Vector2Int(x, y);

                if (!map.IsInside(cellPos))
                {
                    continue;
                }

                GridCell cell = map.GetCell(cellPos);

                if (cell == null || cell.Occupied || !cell.Walkable)
                {
                    continue;
                }

                Vector3 world = map.CellToWorldCenter(cellPos);
                float distance = Vector2.Distance(transform.position, world);

                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = world;
                }
            }
        }

        return best;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        all.Clear();
    }
}