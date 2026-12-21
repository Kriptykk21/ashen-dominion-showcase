using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Makes ember shards fall from the sky at random times and places.
/// - Small maps: one fall at a time, more likely toward the map center (as before).
/// - Big maps: falls come in fair pairs: one shard on each side, at about the same distance from each base,
///   but each in its own spot (not mirrored). Plus, sometimes, one in the contested middle.
/// - Light calls the embers: lit ground (Kingdom beacons and lanterns out in the field) draws extra falls,
///   so spreading light earns embers.
/// - Each fall leaves a smoldering crater that keeps spitting out small shards for a while (SmolderingCrater).
/// Falls never land near a base (start locations) or right next to any building, so players have to go out for them.
/// Each fall is announced by a glowing streak and a warning marker on the ground before the shard lands.
/// Put this on an empty "EmberFallManager" object in the scene.
/// </summary>
public class EmberFallManager : MonoBehaviour
{
    [Header("Prefabs")]
    [SerializeField] private EmberShard shardPrefab;

    [Tooltip("The falling streak (must have an EmberFallStreak component).")]
    [SerializeField] private EmberFallStreak streakPrefab;

    [Tooltip("The marker shown on the ground where the shard will land.")]
    [SerializeField] private GameObject warningMarkerPrefab;

    [Header("Timing")]
    [Tooltip("Seconds before the opening fall: the match's first fall, which lands closer to each base " +
             "so both sides have embers to start their army with. After it, the normal intervals below apply.")]
    [SerializeField] private float openingFallDelay = 30f;

    [Tooltip("Where the opening pair lands: distance from each base, as a part of the distance between the bases " +
             "(closer than normal falls, but never closer than Min Distance From Bases).")]
    [Range(0.05f, 0.45f)]
    [SerializeField] private float openingDistance = 0.15f;

    [Tooltip("Embers in each opening shard, as a part of a single fall's amount (1 = a full shard for each side).")]
    [Range(0.3f, 1.5f)]
    [SerializeField] private float openingEmberShare = 1f;

    [SerializeField] private float minInterval = 20f;
    [SerializeField] private float maxInterval = 40f;

    [Tooltip("Seconds between the warning appearing and the shard landing.")]
    [SerializeField] private float warningDuration = 4f;

    [Header("Shards")]
    [SerializeField] private int minEmbers = 80;
    [SerializeField] private int maxEmbers = 150;

    [Tooltip("No new falls while this many shards are still on the map (more on big maps).")]
    [SerializeField] private int maxShardsOnMap = 6;

    [Header("Big Maps")]
    [Tooltip("From this map size factor on (40x40 = 1, 128x128 = 3.2), falls come in fair pairs, one per side.")]
    [SerializeField] private float pairsFromSizeFactor = 1.5f;

    [Tooltip("Embers in each shard of a pair, as a part of a single fall's amount (both sides get one, so less each).")]
    [Range(0.3f, 1f)]
    [SerializeField] private float pairEmberShare = 0.65f;

    [Tooltip("Where a pair lands: distance from each base, as a part of the distance between the bases. A range: picked at random.")]
    [SerializeField] private Vector2 pairDistance = new Vector2(0.18f, 0.45f);

    [Tooltip("Chance (0-1) that a fall event also drops one shard in the contested middle.")]
    [Range(0f, 1f)]
    [SerializeField] private float middleFallChance = 0.35f;

    [Header("Light Calls The Embers")]
    [Tooltip("Chance (0-1) that a fall event drops an extra shard on lit ground out in the field (Kingdom light). 0 = off.")]
    [Range(0f, 1f)]
    [SerializeField] private float lightCallChance = 0.35f;

    [Tooltip("Embers in a light-called shard, as a part of a single fall's amount.")]
    [Range(0.2f, 1f)]
    [SerializeField] private float lightCallEmberShare = 0.5f;

    [Header("Smoldering Craters")]
    [Tooltip("Ticked = each fall leaves a crater that keeps making small shards for a while.")]
    [SerializeField] private bool leaveCraters = true;

    [Tooltip("Seconds a crater keeps smoldering after its big shard is gone.")]
    [SerializeField] private float craterDuration = 120f;

    [Tooltip("Seconds between small shards from a crater.")]
    [SerializeField] private float craterInterval = 40f;

    [Tooltip("Embers in each small crater shard. A range: picked at random.")]
    [SerializeField] private Vector2Int craterEmbers = new Vector2Int(15, 25);

    [Header("Cold Craters (start of the match)")]
    [Tooltip("Old, half-cooled craters lying on the map from the start, each with a small shard. " +
             "They run out and never come back. Big maps: placed in fair pairs, one per side.")]
    [SerializeField] private int coldCratersPerSide = 3;

    [Tooltip("Distance from each base, as a part of the distance between the bases (spread from near to far).")]
    [SerializeField] private Vector2 coldCraterDistance = new Vector2(0.12f, 0.4f);

    [Tooltip("Embers in each cold crater's shard. A range: picked at random (both shards of a pair get the same).")]
    [SerializeField] private Vector2Int coldCraterEmbers = new Vector2Int(35, 60);

    [Tooltip("Also one bigger cold crater in the contested middle.")]
    [SerializeField] private bool coldCraterInMiddle = true;

    [Tooltip("Cold craters keep at least this far from each other.")]
    [SerializeField] private float coldCraterSpacing = 7f;

    [Header("Placement")]
    [Tooltip("Single falls (small maps, middle falls): 0 = land anywhere evenly, 1 = strongly prefer the map center.")]
    [Range(0f, 1f)]
    [SerializeField] private float centerBias = 0.7f;

    [Tooltip("Cells this close to the map edge are never chosen.")]
    [SerializeField] private int edgeMargin = 2;

    [Tooltip("Shards never land this close to a team's start location (its base).")]
    [SerializeField] private float minDistanceFromBases = 14f;

    [Tooltip("Shards never land this close to any building (beacons, totems...).")]
    [SerializeField] private float minDistanceFromBuildings = 4f;

    [Tooltip("Where the streak starts, relative to the landing spot.")]
    [SerializeField] private Vector2 streakStartOffset = new Vector2(6f, 12f);

    [Tooltip("How high in the sky the falling ember starts, above the landing spot's ground.")]
    [SerializeField] private float streakSkyHeight = 14f;

    [Header("Debug")]
    [SerializeField] private bool logEvents = true;

    /// <summary>The ember shard prefab of the scene's EmberFallManager (e.g. for spilled Ember Vaults).</summary>
    public static EmberShard ShardPrefab { get; private set; }

    private float timer;
    private bool openingDone;
    private int incomingFalls;
    private StartLocation playerBase;
    private StartLocation enemyBase;

    /// <summary>Seconds until the next ember fall is announced (used by the sky arc).</summary>
    public float TimeUntilNextFall => Mathf.Max(0f, timer);

    /// <summary>Is an ember falling right now (streak on its way down)?</summary>
    public bool IsFallIncoming => incomingFalls > 0;

    private float SizeFactor => MapGrid.Instance != null ? MapGrid.Instance.SizeFactor : 1f;

    private bool UsePairs => SizeFactor >= pairsFromSizeFactor && FindBases();

    private void Awake()
    {
        ShardPrefab = shardPrefab;
    }

    private void Start()
    {
        timer = openingFallDelay;

        // A moment later, once the map and the bases are in place.
        Invoke(nameof(PlaceColdCraters), 0.5f);
    }

    // ---------- Cold craters ----------

    /// <summary>Old craters on the map from the start: fair pairs on big maps, scattered on small ones.</summary>
    private void PlaceColdCraters()
    {
        if (shardPrefab == null || coldCratersPerSide <= 0)
        {
            return;
        }

        var placed = new List<Vector3>();
        int made = 0;

        if (UsePairs)
        {
            float between = Vector2.Distance(playerBase.transform.position, enemyBase.transform.position);

            for (int i = 0; i < coldCratersPerSide; i++)
            {
                // Spread from near to far, so there is an easy one and a risky one.
                float t = (i + Random.Range(0.2f, 0.8f)) / coldCratersPerSide;
                float distance = Mathf.Max(minDistanceFromBases + 2f, between * Mathf.Lerp(coldCraterDistance.x, coldCraterDistance.y, t));
                int embers = Random.Range(coldCraterEmbers.x, Mathf.Max(coldCraterEmbers.x, coldCraterEmbers.y) + 1);

                if (TryPickSpacedSpotNear(playerBase, enemyBase, distance, placed, out Vector3 playerSpot)
                    && TryPickSpacedSpotNear(enemyBase, playerBase, distance, placed, out Vector3 enemySpot))
                {
                    // Fair: both sides or neither.
                    placed.Add(playerSpot);
                    placed.Add(enemySpot);
                    CreateColdCrater(playerSpot, embers);
                    CreateColdCrater(enemySpot, embers);
                    made += 2;
                }
            }

            if (coldCraterInMiddle && TryPickCenteredSpot(out Vector3 middle))
            {
                CreateColdCrater(middle, Mathf.RoundToInt(coldCraterEmbers.y * 1.5f));
                made++;
            }
        }
        else
        {
            for (int i = 0; i < coldCratersPerSide; i++)
            {
                if (TryPickCenteredSpot(out Vector3 spot))
                {
                    CreateColdCrater(spot, Random.Range(coldCraterEmbers.x, Mathf.Max(coldCraterEmbers.x, coldCraterEmbers.y) + 1));
                    made++;
                }
            }
        }

        if (logEvents)
        {
            Debug.Log($"{made} cold craters lie on the map.");
        }
    }

    private bool TryPickSpacedSpotNear(StartLocation home, StartLocation other, float distance, List<Vector3> placed, out Vector3 spot)
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            if (!TryPickSpotNear(home, other, distance, out spot))
            {
                continue;
            }

            bool crowded = false;

            for (int i = 0; i < placed.Count; i++)
            {
                if (Vector2.Distance(spot, placed[i]) < coldCraterSpacing)
                {
                    crowded = true;
                    break;
                }
            }

            if (!crowded)
            {
                return true;
            }
        }

        spot = Vector3.zero;
        return false;
    }

    private void CreateColdCrater(Vector3 position, int embers)
    {
        EmberShard shard = Instantiate(shardPrefab, GroundHeight.OnGround(position), shardPrefab.transform.rotation);
        shard.Init(embers);
        shard.transform.localScale = shardPrefab.transform.localScale * 0.8f;
        shard.gameObject.AddComponent<ColdShard>();
        SmolderingCrater.CreateCold(position, shard);
    }

    private void Update()
    {
        timer -= Time.deltaTime;

        if (timer > 0f)
        {
            return;
        }

        timer = Random.Range(minInterval, Mathf.Max(minInterval, maxInterval));

        // The opening fall always comes (nothing is on the map yet), closer to the bases.
        if (!openingDone)
        {
            openingDone = true;
            TriggerOpeningFall();
            return;
        }

        // Big maps hold more shards at once.
        int limit = Mathf.RoundToInt(maxShardsOnMap * Mathf.Max(1f, SizeFactor * 0.8f));

        if (EmberShard.All.Count + incomingFalls >= limit)
        {
            return;
        }

        TriggerFallEvent();
    }

    [ContextMenu("Debug: Trigger Ember Fall Now")]
    private void DebugTriggerFall()
    {
        TriggerFallEvent();
    }

    /// <summary>One fall event: a single fall on small maps; a fair pair (plus maybe a middle one) on big maps; maybe one called by light.</summary>
    public void TriggerFallEvent()
    {
        if (shardPrefab == null || streakPrefab == null)
        {
            Debug.LogWarning("EmberFallManager: Shard Prefab or Streak Prefab is not assigned.");
            return;
        }

        int fullAmount = Random.Range(minEmbers, Mathf.Max(minEmbers, maxEmbers) + 1);

        if (UsePairs)
        {
            FallPair(Mathf.RoundToInt(fullAmount * pairEmberShare));

            if (Random.value < middleFallChance && TryPickCenteredSpot(out Vector3 middle))
            {
                StartFall(middle, Mathf.RoundToInt(fullAmount * pairEmberShare));
            }
        }
        else if (TryPickCenteredSpot(out Vector3 landing))
        {
            StartFall(landing, fullAmount);
        }
        else
        {
            Debug.LogWarning("EmberFallManager: couldn't find a free landing spot.");
        }

        if (lightCallChance > 0f && Random.value < lightCallChance && TryPickLitSpot(out Vector3 lit))
        {
            StartFall(lit, Mathf.RoundToInt(fullAmount * lightCallEmberShare));

            if (logEvents)
            {
                Debug.Log("The light calls an ember down.");
            }
        }
    }

    /// <summary>
    /// The match's first fall: a fair pair close to each base (or one shard in the middle on small maps),
    /// so the opening isn't spent waiting with nothing to mine.
    /// </summary>
    private void TriggerOpeningFall()
    {
        if (shardPrefab == null || streakPrefab == null)
        {
            Debug.LogWarning("EmberFallManager: Shard Prefab or Streak Prefab is not assigned.");
            return;
        }

        int amount = Mathf.RoundToInt(Random.Range(minEmbers, Mathf.Max(minEmbers, maxEmbers) + 1) * openingEmberShare);

        if (UsePairs)
        {
            FallPair(amount, openingDistance);
        }
        else if (TryPickCenteredSpot(out Vector3 landing))
        {
            StartFall(landing, amount);
        }

        if (logEvents)
        {
            Debug.Log("The opening ember fall.");
        }
    }

    /// <summary>Kept for other scripts: starts one fall event.</summary>
    public void TriggerFall()
    {
        TriggerFallEvent();
    }

    /// <summary>One shard per side, at about the same distance from each base, in its own direction.</summary>
    private void FallPair(int embers, float fixedShare = -1f)
    {
        float between = Vector2.Distance(playerBase.transform.position, enemyBase.transform.position);
        float share = fixedShare > 0f ? fixedShare : Random.Range(pairDistance.x, pairDistance.y);
        float distance = Mathf.Max(minDistanceFromBases + 2f, between * share);

        bool playerFound = TryPickSpotNear(playerBase, enemyBase, distance, out Vector3 playerSpot);
        bool enemyFound = TryPickSpotNear(enemyBase, playerBase, distance, out Vector3 enemySpot);

        // Fair: either both sides get one, or neither (then try the middle instead).
        if (playerFound && enemyFound)
        {
            StartFall(playerSpot, embers);
            StartFall(enemySpot, embers);
        }
        else if (TryPickCenteredSpot(out Vector3 middle))
        {
            StartFall(middle, embers);
        }
    }

    private void StartFall(Vector3 landing, int embers)
    {
        GameObject marker = null;

        if (warningMarkerPrefab != null)
        {
            marker = Instantiate(warningMarkerPrefab, GroundHeight.OnGround(landing, 0.02f), Quaternion.identity);
        }

        // Randomly fall from the left or the right, out of the sky (height is negative z), down onto the
        // real ground there, so the streak never runs through high ground, rocks or cliffs on its way.
        landing = GroundHeight.OnGround(landing);
        Vector3 offset = new Vector3(streakStartOffset.x * (Random.value < 0.5f ? -1f : 1f), streakStartOffset.y, -streakSkyHeight);
        Vector3 start = landing + offset;

        EmberFallStreak streak = Instantiate(streakPrefab, start, Quaternion.identity);
        streak.Init(start, landing, warningDuration, marker, position => OnImpact(position, embers));
        incomingFalls++;

        if (logEvents)
        {
            Debug.Log($"An ember is falling! Landing at {landing} in {warningDuration:0} seconds ({embers} embers).");
        }
    }

    private void OnImpact(Vector3 position, int embers)
    {
        incomingFalls = Mathf.Max(0, incomingFalls - 1);

        EmberShard shard = Instantiate(shardPrefab, GroundHeight.OnGround(position), shardPrefab.transform.rotation);
        shard.Init(embers);

        if (leaveCraters)
        {
            SmolderingCrater.Create(position, shard, shardPrefab, craterDuration, craterInterval, craterEmbers);
        }

        if (logEvents)
        {
            Debug.Log($"Ember shard landed with {embers} embers.");
        }
    }

    /// <summary>Spawns a small shard (used by the smoldering craters).</summary>
    public static EmberShard SpawnSmallShard(EmberShard prefab, Vector3 position, int embers)
    {
        if (prefab == null)
        {
            return null;
        }

        EmberShard shard = Instantiate(prefab, GroundHeight.OnGround(position), prefab.transform.rotation);
        shard.Init(embers);
        shard.transform.localScale = prefab.transform.localScale * 0.7f;
        return shard;
    }

    // ---------- Placement ----------

    private bool FindBases()
    {
        if (playerBase != null && enemyBase != null)
        {
            return true;
        }

        foreach (StartLocation location in FindObjectsByType<StartLocation>())
        {
            if (location.OwnerTeam == TeamId.Player && playerBase == null)
            {
                playerBase = location;
            }
            else if (location.OwnerTeam == TeamId.Enemy && enemyBase == null)
            {
                enemyBase = location;
            }
        }

        return playerBase != null && enemyBase != null;
    }

    /// <summary>A free spot about 'distance' from 'home', on its side of the map (closer to it than to 'other').</summary>
    private bool TryPickSpotNear(StartLocation home, StartLocation other, float distance, out Vector3 landing)
    {
        landing = Vector3.zero;
        MapGrid map = MapGrid.Instance;

        if (map == null)
        {
            return false;
        }

        Vector3 homePosition = home.transform.position;
        Vector3 otherPosition = other.transform.position;
        StartLocation[] bases = FindObjectsByType<StartLocation>();
        Building[] buildings = FindObjectsByType<Building>();
        LightGrid lightGrid = LightGrid.Instance;

        for (int attempt = 0; attempt < 60; attempt++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float reach = distance * Random.Range(0.92f, 1.08f);
            Vector3 world = homePosition + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * reach;
            Vector2Int cellPos = map.WorldToCell(world);

            if (!IsFreeCell(map, cellPos))
            {
                continue;
            }

            world = map.CellToWorldCenter(cellPos);

            // Its own side of the map.
            if (Vector2.Distance(world, homePosition) > Vector2.Distance(world, otherPosition))
            {
                continue;
            }

            if (IsTooCloseToBase(world, bases, buildings))
            {
                continue;
            }

            // Light calls the embers: lit spots are taken right away, dark ones only sometimes.
            bool lit = lightGrid != null && lightGrid.IsLit(cellPos);

            if (lit || Random.value < 0.6f || attempt > 40)
            {
                landing = world;
                return true;
            }
        }

        return false;
    }

    /// <summary>A free spot on lit ground out in the field (not near a base or right next to a building).</summary>
    private bool TryPickLitSpot(out Vector3 landing)
    {
        landing = Vector3.zero;
        MapGrid map = MapGrid.Instance;
        LightGrid lightGrid = LightGrid.Instance;

        if (map == null || lightGrid == null)
        {
            return false;
        }

        StartLocation[] bases = FindObjectsByType<StartLocation>();
        Building[] buildings = FindObjectsByType<Building>();
        var candidates = new List<Vector2Int>();

        // Lit cells around the lights (only Kingdom lights light the ground).
        foreach (LightSource light in LightSource.Active)
        {
            if (light == null || !light.IsLit)
            {
                continue;
            }

            Vector2Int center = map.WorldToCell(light.transform.position);
            int reach = Mathf.CeilToInt(light.Radius / map.CellSize);

            for (int tries = 0; tries < 12; tries++)
            {
                Vector2Int cellPos = center + new Vector2Int(Random.Range(-reach, reach + 1), Random.Range(-reach, reach + 1));

                if (!IsFreeCell(map, cellPos) || !lightGrid.IsLit(cellPos))
                {
                    continue;
                }

                if (IsTooCloseToBase(map.CellToWorldCenter(cellPos), bases, buildings))
                {
                    continue;
                }

                candidates.Add(cellPos);
            }
        }

        if (candidates.Count == 0)
        {
            return false;
        }

        landing = map.CellToWorldCenter(candidates[Random.Range(0, candidates.Count)]);
        return true;
    }

    /// <summary>A free spot anywhere, more likely toward the map center.</summary>
    private bool TryPickCenteredSpot(out Vector3 landing)
    {
        landing = Vector3.zero;
        MapGrid map = MapGrid.Instance;

        if (map == null)
        {
            return false;
        }

        int minX = Mathf.Clamp(edgeMargin, 0, map.Width - 1);
        int maxX = Mathf.Clamp(map.Width - 1 - edgeMargin, minX, map.Width - 1);
        int minY = Mathf.Clamp(edgeMargin, 0, map.Height - 1);
        int maxY = Mathf.Clamp(map.Height - 1 - edgeMargin, minY, map.Height - 1);

        Vector3 mapCenter = map.transform.position;
        float maxDistance = Mathf.Max(0.01f, Vector2.Distance(mapCenter, map.BoundsMax));
        StartLocation[] bases = FindObjectsByType<StartLocation>();
        Building[] buildings = FindObjectsByType<Building>();

        for (int attempt = 0; attempt < 120; attempt++)
        {
            Vector2Int cellPos = new Vector2Int(Random.Range(minX, maxX + 1), Random.Range(minY, maxY + 1));

            if (!IsFreeCell(map, cellPos))
            {
                continue;
            }

            Vector3 world = map.CellToWorldCenter(cellPos);

            if (IsTooCloseToBase(world, bases, buildings))
            {
                continue;
            }

            // Closer to the center = higher chance to be accepted.
            float distance01 = Mathf.Clamp01(Vector2.Distance(world, mapCenter) / maxDistance);
            float acceptChance = Mathf.Lerp(1f, 1f - centerBias, distance01);

            if (Random.value <= acceptChance)
            {
                landing = world;
                return true;
            }
        }

        return false;
    }

    private bool IsFreeCell(MapGrid map, Vector2Int cellPos)
    {
        if (cellPos.x < edgeMargin || cellPos.y < edgeMargin || cellPos.x >= map.Width - edgeMargin || cellPos.y >= map.Height - edgeMargin)
        {
            return false;
        }
        
        GridCell cell = map.GetCell(cellPos);
        return cell != null && !cell.Occupied && cell.Walkable && !BuildOrder.IsCellPending(cellPos);
    }

    private bool IsTooCloseToBase(Vector3 world, StartLocation[] bases, Building[] buildings)
    {
        for (int i = 0; i < bases.Length; i++)
        {
            if (bases[i] != null && Vector2.Distance(world, bases[i].transform.position) < minDistanceFromBases)
            {
                return true;
            }
        }

        for (int i = 0; i < buildings.Length; i++)
        {
            if (buildings[i] != null && Vector2.Distance(world, buildings[i].transform.position) < minDistanceFromBuildings)
            {
                return true;
            }
        }

        return false;
    }
}