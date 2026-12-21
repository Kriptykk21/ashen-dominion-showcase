using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lets a worker sweep ash. Right-click an ash pile: it sweeps the dirtiest spots around it
/// until its bag is full (or the area is clean), carries the ash to the nearest AshDepot
/// (e.g. the Great Lantern), and goes back for more, until it gets another order.
/// If the ordered area has no ash, it looks further out before waiting for new ash to fall.
/// Ashborn workers (Harvest Corpses ticked) also turn corpses in the area into ash, before sweeping.
/// A load bar above the worker shows how full its bag is. While it carries the ash home,
/// the bar turns orange and a small arrow next to it points toward the depot.
/// Attach to worker units (e.g. the Lamplighter) together with Unit.
/// </summary>
[RequireComponent(typeof(Unit))]
public class AshSweeper : MonoBehaviour
{
    private enum State
    {
        None,
        Searching,
        MovingToCell,
        Sweeping,
        Returning,
        Waiting,
        MovingToCorpse,
        HarvestingCorpse
    }

    [Header("Sweeping")]
    [Tooltip("Ash swept per second.")]
    [SerializeField] private float sweepRate = 4f;

    [Tooltip("Ash carried before walking back to the depot.")]
    [SerializeField] private float capacity = 10f;

    [Tooltip("How far around the ordered spot the worker looks for ash.")]
    [SerializeField] private float areaRadius = 4f;

    [Tooltip("Cells with less ash than this are ignored.")]
    [SerializeField] private float minAshToSweep = 2f;

    [Header("Corpses (Ashborn)")]
    [Tooltip("Ticked = this worker also turns corpses into ash (Ashlings). Corpses in the sweeping area are taken first.")]
    [SerializeField] private bool harvestCorpses = false;

    [Tooltip("Ash gained from one corpse.")]
    [SerializeField] private float ashPerCorpse = 12f;

    [Tooltip("Seconds to turn a corpse into ash.")]
    [SerializeField] private float corpseHarvestTime = 1.5f;

    [Tooltip("When the ordered area has no ash, the worker looks further out: up to this many times the area radius.")]
    [SerializeField] private float maxSearchMultiplier = 3f;

    [Tooltip("AI workers leave ash this close to an enemy building alone (enemy soldiers defend there). 0 = no limit.")]
    [SerializeField] private float avoidEnemyBuildings = 9f;

    [Header("Load Bar (visual)")]
    [Tooltip("Show a bar above the worker that fills up as it sweeps.")]
    [SerializeField] private bool showLoadBar = true;

    [Tooltip("Height of the bar above the worker's head.")]
    [SerializeField] private float barHeightAboveBody = 0.3f;

    [SerializeField] private Vector2 barSize = new Vector2(0.6f, 0.07f);
    [SerializeField] private Color barBackColor = new Color(0.1f, 0.1f, 0.1f, 0.85f);
    [SerializeField] private Color barFillColor = new Color(0.82f, 0.78f, 0.7f, 1f);

    [Tooltip("Bar color while carrying the ash home.")]
    [SerializeField] private Color homeColor = new Color(1f, 0.62f, 0.25f, 1f);

    [Header("Debug")]
    [SerializeField] private bool logActions = true;

    private static Sprite centerSprite;
    private static Sprite leftPivotSprite;
    private static Sprite arrowSprite;

    private GameObject barRoot;
    private Transform barFill;
    private SpriteRenderer barFillRenderer;
    private Transform homeArrow;
    private Unit unit;
    private Builder builder;
    private Refueler refueler;
    private EmberGatherer gatherer;

    private State state = State.None;
    private Vector3 areaCenter;
    private Vector2Int cell;
    private bool hasCell;
    private float carried;
    private float waitTimer;
    private AshDepot depot;

    /// <summary>True while the worker has a sweeping job (including walking to the depot or waiting for ash).</summary>
    public bool IsSweeping => state != State.None;

    /// <summary>The middle of the area this worker sweeps.</summary>
    public Vector3 AreaCenter => areaCenter;

    /// <summary>
    /// The AI found a better ash area closer to home: workers sweeping much further out (and not on their
    /// way home with a load) move over to it.
    /// </summary>
    public static void MoveToCloserArea(IReadOnlyList<Unit> workers, Vector3 newArea, Vector3 home)
    {
        float newDistance = Vector2.Distance(newArea, home);

        for (int i = 0; i < workers.Count; i++)
        {
            AshSweeper sweeper = workers[i] != null ? workers[i].GetComponent<AshSweeper>() : null;

            if (sweeper == null || !sweeper.IsSweeping || sweeper.IsReturning || sweeper.IsHarvestingCorpse)
            {
                continue;
            }

            Vector3 current = sweeper.areaCenter;

            if (Vector2.Distance(current, newArea) > 8f && Vector2.Distance(current, home) > newDistance + 5f)
            {
                sweeper.StartSweeping(newArea);
            }
        }
    }

    /// <summary>Ash the worker is carrying right now.</summary>
    public float Carried => carried;

    /// <summary>Most ash the worker can carry.</summary>
    public float Capacity => capacity;

    /// <summary>How full the load is (0-1).</summary>
    public float Load01 => capacity > 0f ? Mathf.Clamp01(carried / capacity) : 0f;

    /// <summary>Has a sweeping job but found no ash anywhere near, and carries nothing: free for other work.</summary>
    public bool IsWaitingForAsh => state == State.Waiting && carried < 1f;

    /// <summary>True while carrying the load to the depot.</summary>
    public bool IsReturning => state == State.Returning;

    /// <summary>True while walking to or turning a corpse into ash (Ashborn).</summary>
    public bool IsHarvestingCorpse => state == State.MovingToCorpse || state == State.HarvestingCorpse;

    private void Awake()
    {
        unit = GetComponent<Unit>();
        builder = GetComponent<Builder>();
        refueler = GetComponent<Refueler>();
        gatherer = GetComponent<EmberGatherer>();
    }

    private void Start()
    {
        CreateBar();
        UpdateBar();
    }

    private void LateUpdate()
    {
        UpdateBar();
    }

    private void CreateBar()
    {
        if (!showLoadBar || barRoot != null)
        {
            return;
        }

        if (centerSprite == null)
        {
            Texture2D texture = Texture2D.whiteTexture;
            Rect rect = new Rect(0f, 0f, texture.width, texture.height);
            centerSprite = Sprite.Create(texture, rect, new Vector2(0.5f, 0.5f), texture.width);
            leftPivotSprite = Sprite.Create(texture, rect, new Vector2(0f, 0.5f), texture.width);
        }

        // The root cancels out the worker's scale, so sizes are in world units, and floats above its head.
        barRoot = new GameObject("AshLoadBar");
        barRoot.transform.SetParent(transform, false);

        Vector3 parentScale = transform.lossyScale;
        float sx = Mathf.Approximately(parentScale.x, 0f) ? 1f : parentScale.x;
        float sy = Mathf.Approximately(parentScale.y, 0f) ? 1f : parentScale.y;
        float sz = Mathf.Approximately(parentScale.z, 0f) ? 1f : parentScale.z;

        Visual3D visual = GetComponent<Visual3D>();
        float height = (visual != null ? visual.Height : 1f) + barHeightAboveBody;

        barRoot.transform.localScale = new Vector3(1f / sx, 1f / sy, 1f / sz);
        barRoot.transform.localPosition = new Vector3(0f, 0f, -height / sz);

        GameObject back = new GameObject("Back");
        back.transform.SetParent(barRoot.transform, false);
        back.transform.localScale = new Vector3(barSize.x, barSize.y, 1f);
        SpriteRenderer backRenderer = back.AddComponent<SpriteRenderer>();
        backRenderer.sprite = centerSprite;
        backRenderer.color = barBackColor;
        backRenderer.sortingOrder = 78;
        RuntimeMaterials.MakeUnlit(backRenderer);

        GameObject fill = new GameObject("Fill");
        fill.transform.SetParent(barRoot.transform, false);
        fill.transform.localPosition = new Vector3(-barSize.x * 0.5f, 0f, 0f);
        SpriteRenderer fillRenderer = fill.AddComponent<SpriteRenderer>();
        fillRenderer.sprite = leftPivotSprite;
        fillRenderer.color = barFillColor;
        fillRenderer.sortingOrder = 79;
        RuntimeMaterials.MakeUnlit(fillRenderer);
        barFill = fill.transform;
        barFillRenderer = fillRenderer;

        // Small arrow right of the bar, pointing home while the worker carries ash back.
        EnsureArrowSprite();
        GameObject arrow = new GameObject("HomeArrow");
        arrow.transform.SetParent(barRoot.transform, false);
        arrow.transform.localPosition = new Vector3(barSize.x * 0.5f + 0.14f, 0f, 0f);
        arrow.transform.localScale = new Vector3(0.2f, 0.2f, 1f);
        SpriteRenderer arrowRenderer = arrow.AddComponent<SpriteRenderer>();
        arrowRenderer.sprite = arrowSprite;
        arrowRenderer.color = homeColor;
        arrowRenderer.sortingOrder = 79;
        RuntimeMaterials.MakeUnlit(arrowRenderer);
        homeArrow = arrow.transform;
        arrow.SetActive(false);
    }

    /// <summary>A small solid triangle pointing right (rotated toward the depot at runtime).</summary>
    private static void EnsureArrowSprite()
    {
        if (arrowSprite != null)
        {
            return;
        }

        const int size = 32;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        var pixels = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // Tip on the right, base on the left.
                float u = (x + 0.5f) / size;
                float v = Mathf.Abs((y + 0.5f) / size - 0.5f) * 2f;
                bool inside = u > 0.1f && v < (1f - u) * 1.1f;
                pixels[y * size + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false);
        arrowSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
    }

    private void UpdateBar()
    {
        if (barRoot == null)
        {
            return;
        }

        // Shown while sweeping (from the first stroke) and while carrying ash.
        bool visible = state != State.None || carried > 0.05f;

        if (barRoot.activeSelf != visible)
        {
            barRoot.SetActive(visible);
        }

        if (!visible)
        {
            return;
        }

        barFill.localScale = new Vector3(barSize.x * Load01, barSize.y, 1f);

        // Face the camera, like the health bars.
        Camera cam = Camera.main;

        if (cam != null)
        {
            barRoot.transform.rotation = cam.transform.rotation;
        }

        // Going home: orange bar plus an arrow pointing at the depot.
        bool goingHome = state == State.Returning && depot != null;
        barFillRenderer.color = goingHome ? homeColor : barFillColor;

        if (homeArrow.gameObject.activeSelf != goingHome)
        {
            homeArrow.gameObject.SetActive(goingHome);
        }

        if (goingHome)
        {
            // The camera never turns, so map directions match screen directions.
            Vector3 toDepot = depot.transform.position - transform.position;
            float angle = Mathf.Atan2(toDepot.y, toDepot.x) * Mathf.Rad2Deg;
            homeArrow.localRotation = Quaternion.Euler(0f, 0f, angle);
        }
    }

    private void OnDisable()
    {
        Cancel();
    }

    /// <summary>Starts sweeping ash around a point.</summary>
    public void StartSweeping(Vector3 center)
    {
        if (builder != null)
        {
            builder.CancelTask();
        }

        if (refueler != null)
        {
            refueler.Cancel();
        }

        if (gatherer != null)
        {
            gatherer.Cancel();
        }

        ReleaseCell();
        areaCenter = new Vector3(center.x, center.y, 0f);
        depot = null;
        state = State.Searching;
        Log($"{unit.UnitName} is sweeping ash.");
    }

    /// <summary>Stops sweeping (e.g. when the player gives a new order). Carried ash is kept.</summary>
    public void Cancel()
    {
        ReleaseCell();
        ReleaseCorpse();
        state = State.None;
    }

    // ---------- Corpses (Ashborn) ----------

    private static readonly System.Collections.Generic.HashSet<Corpse> claimedCorpses = new System.Collections.Generic.HashSet<Corpse>();

    private Corpse corpse;
    private float harvestTimer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCorpseClaims()
    {
        claimedCorpses.Clear();
    }

    /// <summary>The closest unclaimed corpse in the area (searching a bit wider than for ash), or null.</summary>
    private Corpse FindCorpse()
    {
        Corpse best = null;
        float bestDistance = float.MaxValue;
        float radius = areaRadius * Mathf.Max(1f, maxSearchMultiplier);
        var corpses = Corpse.All;

        for (int i = 0; i < corpses.Count; i++)
        {
            Corpse candidate = corpses[i];

            if (candidate == null || claimedCorpses.Contains(candidate))
            {
                continue;
            }

            if (Vector2.Distance(candidate.transform.position, areaCenter) > radius)
            {
                continue;
            }

            if (enemyBuildingSpots.Count > 0 && !IsSafeFromEnemyBuildings(candidate.transform.position))
            {
                continue;
            }

            float distance = Vector2.Distance(candidate.transform.position, transform.position);

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        return best;
    }

    private void ReleaseCorpse()
    {
        if (corpse != null)
        {
            claimedCorpses.Remove(corpse);
        }

        claimedCorpses.RemoveWhere(c => c == null);
        corpse = null;
    }

    private void MoveToCorpse()
    {
        if (corpse == null)
        {
            ReleaseCorpse();
            state = State.Searching;
            return;
        }

        if (Vector2.Distance(transform.position, corpse.transform.position) <= 0.6f)
        {
            unit.Stop();
            harvestTimer = corpseHarvestTime;
            state = State.HarvestingCorpse;
            return;
        }

        if (!unit.IsMoving && !unit.MoveTo(corpse.transform.position))
        {
            ReleaseCorpse();
            state = State.Searching;
        }
    }

    private void HarvestCorpse()
    {
        if (corpse == null)
        {
            ReleaseCorpse();
            state = State.Searching;
            return;
        }

        harvestTimer -= Time.deltaTime;

        if (harvestTimer > 0f)
        {
            return;
        }

        // The body crumbles into ash in the worker's bag (whatever doesn't fit is lost).
        carried = Mathf.Min(capacity, carried + ashPerCorpse);
        Corpse done = corpse;
        ReleaseCorpse();
        done.Consume();
        Log($"{unit.UnitName} turned a corpse into ash.");

        state = State.Searching;
    }

    private void Update()
    {
        if (state == State.None)
        {
            return;
        }

        // Another job took over.
        if ((builder != null && builder.IsBuilding)
            || (refueler != null && refueler.IsRefueling)
            || (gatherer != null && gatherer.IsGathering))
        {
            Cancel();
            return;
        }

        AshField field = AshField.Instance;
        MapGrid map = MapGrid.Instance;

        if (field == null || map == null)
        {
            return;
        }

        switch (state)
        {
            case State.Searching:
                Search(field, map);
                break;

            case State.MovingToCell:
                MoveToCell(map);
                break;

            case State.Sweeping:
                Sweep(field, map);
                break;

            case State.Returning:
                Return();
                break;

            case State.MovingToCorpse:
                MoveToCorpse();
                break;

            case State.HarvestingCorpse:
                HarvestCorpse();
                break;

            case State.Waiting:
                waitTimer -= Time.deltaTime;

                if (waitTimer <= 0f)
                {
                    state = State.Searching;
                }

                break;
        }
    }

    private void Search(AshField field, MapGrid map)
    {
        if (carried >= capacity - 0.01f)
        {
            BeginReturn();
            return;
        }

        // Look in the ordered area first; if it's dry, look further and further out
        // (so workers don't stand around next to a swept-clean patch), but never right under enemy buildings.
        CollectEnemyBuildings();
        System.Func<Vector3, bool> safe = enemyBuildingSpots.Count > 0 ? IsSafeFromEnemyBuildings : (System.Func<Vector3, bool>)null;

        // Ashlings: corpses are the richest ash of all, so they come first.
        if (harvestCorpses)
        {
            Corpse found = FindCorpse();

            if (found != null)
            {
                corpse = found;
                claimedCorpses.Add(found);
                unit.MoveTo(found.transform.position);
                state = State.MovingToCorpse;
                return;
            }
        }

        for (float multiplier = 1f; multiplier <= Mathf.Max(1f, maxSearchMultiplier) + 0.01f; multiplier += 1f)
        {
            if (field.TryClaimDirtiestCell(areaCenter, areaRadius * multiplier, minAshToSweep, transform.position, safe, out cell))
            {
                hasCell = true;
                unit.MoveTo(map.CellToWorldCenter(cell));
                state = State.MovingToCell;
                return;
            }
        }

        // The area is clean for now: bring home what we have, or wait for more ash to fall.
        if (carried >= 1f)
        {
            BeginReturn();
        }
        else
        {
            state = State.Waiting;
            waitTimer = 2f;
        }
    }

    private static readonly System.Collections.Generic.List<Vector3> enemyBuildingSpots = new System.Collections.Generic.List<Vector3>();

    /// <summary>Remembers where enemy buildings stand (for this search only).</summary>
    private void CollectEnemyBuildings()
    {
        enemyBuildingSpots.Clear();

        // Only for AI workers: a player who sends a worker under enemy buildings means it.
        if (avoidEnemyBuildings <= 0f || !AIControl.IsAI(this))
        {
            return;
        }

        var healths = Health.All;

        for (int i = 0; i < healths.Count; i++)
        {
            Health health = healths[i];

            if (health != null && !health.IsDead && health.GetComponent<Building>() != null && Team.AreEnemies(this, health))
            {
                enemyBuildingSpots.Add(health.transform.position);
            }
        }

        // Hollow camps too: piles next to the hollows only end in fleeing back and forth.
        var camps = HollowCamp.All;

        for (int i = 0; i < camps.Count; i++)
        {
            if (camps[i] != null)
            {
                enemyBuildingSpots.Add(camps[i].transform.position);
            }
        }
    }

    private bool IsSafeFromEnemyBuildings(Vector3 point)
    {
        float sqr = avoidEnemyBuildings * avoidEnemyBuildings;

        for (int i = 0; i < enemyBuildingSpots.Count; i++)
        {
            if (((Vector2)(point - enemyBuildingSpots[i])).sqrMagnitude < sqr)
            {
                return false;
            }
        }

        return true;
    }

    private void MoveToCell(MapGrid map)
    {
        Vector3 target = map.CellToWorldCenter(cell);

        if (Vector2.Distance(transform.position, target) <= 0.4f)
        {
            unit.Stop();
            state = State.Sweeping;
            return;
        }

        if (!unit.IsMoving && !unit.MoveTo(target))
        {
            // Can't reach it (e.g. a building appeared): pick another cell.
            ReleaseCell();
            state = State.Searching;
        }
    }

    private void Sweep(AshField field, MapGrid map)
    {
        // Pushed away by other units: walk back.
        if (Vector2.Distance(transform.position, map.CellToWorldCenter(cell)) > 1f)
        {
            state = State.MovingToCell;
            return;
        }

        float wanted = Mathf.Min(sweepRate * Time.deltaTime, capacity - carried);
        carried += field.TakeAsh(cell, wanted);

        if (carried >= capacity - 0.01f)
        {
            ReleaseCell();
            BeginReturn();
        }
        else if (field.GetAsh(cell) < 0.05f)
        {
            ReleaseCell();
            state = State.Searching;
        }
    }

    private void BeginReturn()
    {
        depot = AshDepot.FindNearest(Team.Of(this), transform.position);

        if (depot == null)
        {
            Log("No place to drop off ash. Add an Ash Depot component to the Great Lantern.");
            state = State.Waiting;
            waitTimer = 3f;
            return;
        }

        state = State.Returning;
        unit.MoveTo(depot.ApproachPoint(transform.position));
    }

    private void Return()
    {
        if (depot == null || !depot.IsReady)
        {
            BeginReturn();
            return;
        }

        if (depot.IsInReach(transform.position, 1f))
        {
            Deposit();
            state = State.Searching;
            return;
        }

        if (!unit.IsMoving)
        {
            unit.MoveTo(depot.ApproachPoint(transform.position));
        }
    }

    private void Deposit()
    {
        ResourceManager resources = ResourceManager.For(Team.Of(this));
        int whole = Mathf.FloorToInt(carried);

        if (resources == null || whole <= 0)
        {
            return;
        }

        resources.Add(ResourceType.Ash, whole);
        carried -= whole;
        Sift(Team.Of(this), resources, whole);
    }

    private static readonly System.Collections.Generic.Dictionary<TeamId, int> siftedAsh =
        new System.Collections.Generic.Dictionary<TeamId, int>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSifting()
    {
        siftedAsh.Clear();
    }

    /// <summary>
    /// Ash Sifting (Faction Data → Ash Per Sifted Ember): delivered ash is sifted for the last embers inside,
    /// one ember for every so much ash, so a faction's sweeping also feeds its embers.
    /// </summary>
    private static void Sift(TeamId team, ResourceManager resources, int ash)
    {
        FactionData faction = MatchSetup.FactionOf(team);

        if (faction == null || faction.AshPerSiftedEmber <= 0)
        {
            return;
        }

        siftedAsh.TryGetValue(team, out int pending);
        pending += ash;
        int embers = pending / faction.AshPerSiftedEmber;
        siftedAsh[team] = pending - embers * faction.AshPerSiftedEmber;

        if (embers > 0)
        {
            resources.Add(ResourceType.Embers, embers);
        }
    }

    private void ReleaseCell()
    {
        if (hasCell && AshField.Instance != null)
        {
            AshField.Instance.Release(cell);
        }

        hasCell = false;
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
        if (state == State.None)
        {
            return;
        }

        Gizmos.color = new Color(0.8f, 0.8f, 0.75f, 0.5f);
        Gizmos.DrawWireSphere(areaCenter, areaRadius);
    }
}