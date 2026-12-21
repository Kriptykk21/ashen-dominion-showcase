using UnityEngine;

/// <summary>
/// Lets a unit mine embers from fallen ember shards into its team's stockpile.
/// Right-click a shard with this unit selected: it walks over and mines until
/// the shard is empty or the player gives a new order.
/// Attach to worker units (e.g. the Lamplighter) together with Unit.
/// Cult Acolytes "snuff" shards instead: set Gained Resource to Umbra. The embers are put out
/// and turned into Umbra (Gain Ratio decides how much), so the enemy loses them too.
/// </summary>
[RequireComponent(typeof(Unit))]
public class EmberGatherer : MonoBehaviour
{
    [Header("Gathering")]
    [Tooltip("How close the unit must be to the shard to mine it.")]
    [SerializeField] private float gatherRange = 0.9f;

    [Tooltip("Embers mined per second.")]
    [SerializeField] private float embersPerSecond = 8f;

    [Header("Snuffing (Cult)")]
    [Tooltip("What the team gets: Embers (Lantern Kingdom mines them) or Umbra (the Cult snuffs them).")]
    [SerializeField] private ResourceType gainedResource = ResourceType.Embers;

    [Tooltip("How much of the gained resource per ember taken (e.g. 0.5 = 2 embers make 1 Umbra).")]
    [SerializeField] private float gainRatio = 1f;

    [Header("Debug")]
    [SerializeField] private bool logActions = true;

    private Unit unit;
    private Builder builder;
    private Refueler refueler;
    private EmberShard target;
    private bool hasTarget;
    private Vector3 approachPoint;
    private float pendingEmbers;
    private float pendingGain;
    private bool isMining;

    public bool IsGathering => hasTarget;

    /// <summary>True for the Cult: shards are snuffed into Umbra instead of mined.</summary>
    public bool IsSnuffing => gainedResource != ResourceType.Embers;

    /// <summary>Short status for the UI.</summary>
    public string StatusText => !hasTarget ? string.Empty : IsSnuffing ? "Snuffing embers" : "Mining embers";

    private void Awake()
    {
        unit = GetComponent<Unit>();
        builder = GetComponent<Builder>();
        refueler = GetComponent<Refueler>();
    }

    private void OnDisable()
    {
        Cancel();
    }

    private void Update()
    {
        if (!hasTarget)
        {
            return;
        }

        // Another order took over.
        if ((builder != null && builder.IsBuilding) || (refueler != null && refueler.IsRefueling))
        {
            Cancel();
            return;
        }

        // Shard used up (by us or someone else).
        if (target == null)
        {
            if (isMining)
            {
                Log($"{unit.UnitName} finished {(IsSnuffing ? "snuffing" : "mining")}: the shard is gone.");
            }

            Cancel();
            return;
        }

        float distance = Vector2.Distance(transform.position, target.transform.position);

        if (distance > gatherRange)
        {
            isMining = false;

            if (!unit.IsMoving)
            {
                unit.MoveTo(approachPoint);
            }

            return;
        }

        if (unit.IsMoving)
        {
            unit.Stop();
        }

        if (!isMining)
        {
            isMining = true;
            Log($"{unit.UnitName} is {(IsSnuffing ? "snuffing" : "mining")} an ember shard.");
        }

        Mine();
    }

    /// <summary>Sends this unit to mine a shard.</summary>
    public void StartGather(EmberShard shard)
    {
        if (shard == null)
        {
            return;
        }

        if (builder != null)
        {
            builder.CancelTask();
        }

        if (refueler != null)
        {
            refueler.Cancel();
        }

        target = shard;
        hasTarget = true;
        pendingEmbers = 0f;
        isMining = false;

        // Stand next to the shard, on the side the unit is coming from.
        Vector3 direction = transform.position - shard.transform.position;
        direction.z = 0f;

        if (direction.sqrMagnitude < 0.001f)
        {
            direction = Vector3.down;
        }

        approachPoint = shard.transform.position + direction.normalized * (gatherRange * 0.7f);
        unit.MoveTo(approachPoint);
    }

    /// <summary>Stops gathering (e.g. when the player gives a new order).</summary>
    public void Cancel()
    {
        target = null;
        hasTarget = false;
        pendingEmbers = 0f;
        pendingGain = 0f;
        isMining = false;
    }

    private void Mine()
    {
        ResourceManager resources = ResourceManager.For(Team.Of(this));

        if (resources == null)
        {
            Cancel();
            return;
        }

        pendingEmbers += embersPerSecond * Time.deltaTime;

        int whole = Mathf.FloorToInt(pendingEmbers);

        if (whole <= 0)
        {
            return;
        }

        pendingEmbers -= whole;
        int taken = target.TakeEmbers(whole);

        if (taken <= 0)
        {
            return;
        }

        // Whole units only; the rest carries over to the next ember.
        pendingGain += taken * Mathf.Max(0f, gainRatio);
        int gained = Mathf.FloorToInt(pendingGain);

        if (gained > 0)
        {
            pendingGain -= gained;
            resources.Add(gainedResource, gained);
        }
    }

    private void Log(string message)
    {
        // Only log the player's units, to keep the Console readable.
        if (logActions && Team.IsPlayer(this))
        {
            Debug.Log(message);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.5f, 0.1f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, gatherRange);
    }
}