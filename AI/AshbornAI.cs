using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Computer opponent for the Ashborn.
/// Plays by the same rules as the player: same costs, seeds only grow while fed, soldiers crumble away from hearts.
/// Economy:
/// - Trains Ashlings at its Cinder Hearts. Keeps a few sweeping ash (they turn corpses into ash too),
///   and sends spare ones to mine ember shards (Smolder Seers need embers).
/// - Plants Cinder Seeds, has Ashlings feed them, and chooses each grown seed's form by what it needs most:
///   the first Nest, a Vent for steady ash, more Nests as the army grows, Spines to guard the hearts.
/// - A seed planted away from the other hearts becomes a new Cinder Heart (more command slots, more room to fight).
/// Army:
/// - Trains a mix of Cinder Hound packs, Ash Husks and Smolder Seers at its Nests.
/// - The army fights only where a heart holds it: before attacking a far target, the AI grows a forward
///   Cinder Heart toward the enemy and gathers there, so its soldiers don't crumble on the way.
/// - Attacks the enemy building closest to its front heart, retreats when the attack fails,
///   and defends its buildings. Smolder Seers ignite groups on their own (AI auto-cast).
/// Difficulty (from the main menu): Easy grows slowly and attacks late, Hard grows fast and attacks early.
/// Put this on the Ashborn AI prefab and assign that prefab as the AI Prefab of the Ashborn Faction Data.
/// </summary>
public class AshbornAI : FactionAI
{
    [Header("Team")]
    [SerializeField] private TeamId team = TeamId.Enemy;

    [Header("Difficulty")]
    [SerializeField] private AIDifficulty difficulty = AIDifficulty.Normal;

    [Tooltip("Use the numbers of the chosen difficulty (overwrites the values below when the match starts).")]
    [SerializeField] private bool useDifficultyPreset = true;

    [Tooltip("Use the difficulty chosen in the main menu.")]
    [SerializeField] private bool useMenuDifficulty = true;

    [Header("Buildings")]
    [Tooltip("The Cinder Seed prefab (the one with the CinderSeed component and its Forms).")]
    [SerializeField] private Building seedPrefab;

    [Tooltip("Building Name of the Cinder Heart (the main building, and a seed form).")]
    [SerializeField] private string heartName = "Cinder Heart";

    [Tooltip("Form names as written in the Cinder Seed's Forms list (Display Name).")]
    [SerializeField] private string nestFormName = "Nest";
    [SerializeField] private string spineFormName = "Spine";
    [SerializeField] private string ventFormName = "Vent";
    [SerializeField] private string heartFormName = "Cinder Heart";
    [SerializeField] private string mawFormName = "Ember Maw";
    [SerializeField] private string rootFormName = "Ash Root";
    [SerializeField] private string cradleFormName = "Cinder Cradle";

    [Tooltip("Building Names of the forms (to count them on the map).")]
    [SerializeField] private string nestBuildingName = "Nest";
    [SerializeField] private string spineBuildingName = "Spine";
    [SerializeField] private string ventBuildingName = "Vent";
    [SerializeField] private string mawBuildingName = "Ember Maw";
    [SerializeField] private string rootBuildingName = "Ash Root";
    [SerializeField] private string cradleBuildingName = "Cinder Cradle";

    [Tooltip("Display Name of the worker in the Cinder Heart's Unit Producer list.")]
    [SerializeField] private string workerUnitName = "Ashling";

    [Header("Economy")]
    [SerializeField] private int targetWorkers = 8;

    [Tooltip("Ashlings that always sweep ash (spare ones may mine ember shards).")]
    [SerializeField] private int minAshSweepers = 3;

    [Tooltip("Ashlings mining ember shards while embers are low (Smolder Seers need embers).")]
    [SerializeField] private int emberMiners = 2;

    [Tooltip("Stop sending extra miners once the AI has this many embers.")]
    [SerializeField] private int enoughEmbers = 120;

    [SerializeField] private int maxWorkersPerShard = 2;

    [Tooltip("Shards further than this from the AI's buildings are ignored (0 = any distance).")]
    [SerializeField] private float maxShardDistance = 22f;

    [Header("Seeds")]
    [Tooltip("Seeds growing at the same time (each takes an Ashling to feed it).")]
    [SerializeField] private int maxSeedsAtOnce = 1;

    [Tooltip("Ash kept back after paying for a seed and its feeding.")]
    [SerializeField] private int ashReserve = 20;

    [Tooltip("Never take an Ashling for a seed if fewer than this many would be left working.")]
    [SerializeField] private int minWorkersForSeed = 3;

    [Tooltip("A seed further than this from every Cinder Heart becomes a new Cinder Heart.")]
    [SerializeField] private float newHeartDistance = 12f;

    [Header("Forms")]
    [SerializeField] private int maxNests = 2;

    [Tooltip("Soldiers per Nest before another Nest is grown.")]
    [SerializeField] private int soldiersPerExtraNest = 6;

    [SerializeField] private int maxVents = 2;

    [Tooltip("Seconds into the match before the first Vent.")]
    [SerializeField] private float firstVentAt = 60f;

    [Tooltip("Spines per Cinder Heart.")]
    [SerializeField] private int spinesPerHeart = 1;

    [SerializeField] private int maxSpines = 3;

    [SerializeField] private int maxHearts = 4;

    [Tooltip("Ember Maws (grow seeds with embers). Only once the AI has embers to spare.")]
    [SerializeField] private int maxMaws = 1;
    [SerializeField] private float mawAfterSeconds = 240f;

    [Tooltip("Ember Maws only while the AI has at least this many embers.")]
    [SerializeField] private int embersForMaw = 100;

    [Tooltip("Ash Roots (faster, healing ground, ash settles there).")]
    [SerializeField] private int maxRoots = 2;
    [SerializeField] private float rootAfterSeconds = 180f;

    [Tooltip("Cinder Cradles (soldiers dying nearby are reborn as Ashlings).")]
    [SerializeField] private int maxCradles = 1;
    [SerializeField] private float cradleAfterSeconds = 300f;

    [Tooltip("Cradles only with at least this many soldiers.")]
    [SerializeField] private int soldiersForCradle = 6;

    [Header("Army")]
    [Range(0f, 1f)][SerializeField] private float houndShare = 0.4f;
    [Range(0f, 1f)][SerializeField] private float seerShare = 0.25f;
    [SerializeField] private string houndUnitName = "Cinder Hounds";
    [SerializeField] private string huskUnitName = "Ash Husk";
    [SerializeField] private string seerUnitName = "Smolder Seer";

    [Tooltip("Unit Name on the Hound prefab itself (to count them). 'Cinder Hounds' also works.")]
    [SerializeField] private string houndName = "Cinder Hound";

    [SerializeField] private int workersBeforeArmy = 4;
    [SerializeField] private int maxSoldiersInQueue = 2;

    [Tooltip("Ash kept back when training soldiers (for Ashlings and seeds).")]
    [SerializeField] private int armyAshReserve = 10;

    [Header("Attacking")]
    [SerializeField] private int attackArmySize = 8;
    [SerializeField] private int attackSizeGrowth = 2;
    [SerializeField] private int maxAttackArmySize = 18;
    [SerializeField] private float earliestFirstAttack = 240f;
    [SerializeField] private float timeBetweenAttacks = 50f;

    [Tooltip("Retreat when the army has shrunk below this part of its size at launch.")]
    [Range(0f, 1f)]
    [SerializeField] private float retreatBelowRatio = 0.3f;

    [Tooltip("A target further than this from the front heart: grow a forward heart first.")]
    [SerializeField] private float forwardHeartBeyond = 26f;

    [Tooltip("How far toward the enemy a forward heart is planted (from the front heart).")]
    [SerializeField] private float forwardHeartStep = 14f;

    [Tooltip("Attack anyway if the forward heart takes longer than this (seconds).")]
    [SerializeField] private float maxForwardHeartWait = 120f;

    [Tooltip("Keep this far from enemy buildings when planting a forward seed.")]
    [SerializeField] private float forwardSafeDistance = 12f;

    [SerializeField] private float rallyDistance = 5f;
    [SerializeField] private float defendRadius = 10f;
    [SerializeField] private float reorderInterval = 4f;

    [Header("Ashling Safety")]
    [Tooltip("Ashlings out in the field run home when an enemy soldier comes this close.")]
    [SerializeField] private float workerFleeRadius = 9f;

    [SerializeField] private float fleeDuration = 8f;

    [Tooltip("Where an Ashling died or had to flee, nobody sweeps or mines for this many seconds.")]
    [SerializeField] private float dangerMemory = 90f;

    [Tooltip("Radius around such a spot that counts as dangerous.")]
    [SerializeField] private float dangerRadius = 9f;

    [Header("Militia")]
    [SerializeField] private float militiaTriggerRadius = 8f;
    [SerializeField] private float militiaRadius = 18f;

    [Header("Thinking")]
    [SerializeField] private float thinkInterval = 1f;

    [Header("Debug")]
    [SerializeField] private bool logDecisions = true;

    [Tooltip("Read only.")]
    [SerializeField] private int debugAsh;
    [SerializeField] private int debugEmbers;
    [SerializeField] private int debugWorkers;
    [SerializeField] private int debugSweepers;
    [SerializeField] private int debugMiners;
    [SerializeField] private int debugHearts;
    [SerializeField] private string debugStatus;
    [SerializeField] private string debugSeeds;
    [SerializeField] private string debugArmyState;
    [SerializeField] private string debugArmy;

    [Tooltip("Read only: why the wanted soldier is (not) being trained.")]
    [SerializeField] private string debugTraining;

    private enum ArmyState
    {
        Gathering,
        Attacking,
        Defending
    }

    private static readonly List<Health> nearbyHealth = new List<Health>();

    private readonly List<Unit> workers = new List<Unit>();
    private readonly List<Unit> army = new List<Unit>();
    private readonly List<Building> ownBuildings = new List<Building>();
    private readonly List<Building> growingSeeds = new List<Building>();
    private readonly List<CinderSeed> grownSeeds = new List<CinderSeed>();
    private readonly List<Building> hearts = new List<Building>();
    private readonly List<UnitProducer> nests = new List<UnitProducer>();
    private readonly List<BuildOrder> myOrders = new List<BuildOrder>();
    private readonly Dictionary<EmberGatherer, EmberShard> mineAssignments = new Dictionary<EmberGatherer, EmberShard>();
    private readonly Dictionary<Unit, float> fleeingUntil = new Dictionary<Unit, float>();
    private readonly List<Vector3> dangerSpots = new List<Vector3>();
    private readonly List<float> dangerTimes = new List<float>();

    private ArmyState armyState = ArmyState.Gathering;
    private int currentAttackSize;
    private int armySizeAtLaunch;
    private Vector3 attackTarget;
    private float reorderTimer;
    private float nextAttackTime;
    private float forwardHeartSince = -1f;

    /// <summary>The current attack marches beyond the hearts' reach on purpose (no forward heart could grow).</summary>
    private bool marchingBeyondReach;

    private Building mainHeart;
    private float thinkTimer;
    private float elapsed;
    private bool loggedMissingHeart;
    private bool warnedMissingForm;

    private Vector3 cachedAshArea;
    private bool hasAshArea;
    private float nextAshAreaUpdate;

    public AIDifficulty Difficulty => difficulty;

    private ResourceManager Resources => ResourceManager.For(team);
    private int Ash => Resources != null ? Resources.Get(ResourceType.Ash) : 0;
    private int Embers => Resources != null ? Resources.Get(ResourceType.Embers) : 0;

    public override TeamId AITeam => team;

    public override string StatusReport =>
        $"Seeds: {debugSeeds ?? "-"} | Hearts: {debugHearts} | Training: {debugTraining ?? "-"} | Army: {debugArmyState ?? "-"} ({debugArmy ?? "-"})";

    public override void SetTeam(TeamId newTeam)
    {
        team = newTeam;
    }

    private void OnEnable()
    {
        Health.AnyDied += OnAnyDied;
    }

    private void OnDisable()
    {
        Health.AnyDied -= OnAnyDied;
    }

    /// <summary>One of our Ashlings died out in the field: remember the spot as dangerous.</summary>
    private void OnAnyDied(Health dead)
    {
        if (dead == null || Team.Of(dead) != team || dead.GetComponent<Builder>() == null)
        {
            return;
        }

        if (DistanceToNearestHeart(dead.transform.position) > 6f)
        {
            MarkDanger(dead.transform.position);
        }
    }

    private void MarkDanger(Vector3 position)
    {
        dangerSpots.Add(position);
        dangerTimes.Add(elapsed);
        hasAshArea = false;
    }

    private bool IsDangerous(Vector3 position)
    {
        for (int i = dangerSpots.Count - 1; i >= 0; i--)
        {
            if (elapsed - dangerTimes[i] > dangerMemory)
            {
                dangerSpots.RemoveAt(i);
                dangerTimes.RemoveAt(i);
                continue;
            }

            if (Vector2.Distance(position, dangerSpots[i]) <= dangerRadius)
            {
                return true;
            }
        }

        return false;
    }

    private void Start()
    {
        if (useMenuDifficulty && GameSettings.HasDifficulty)
        {
            difficulty = GameSettings.Difficulty;
        }

        if (useDifficultyPreset)
        {
            ApplyDifficultyPreset();
        }

        ScaleToMapSize();
        currentAttackSize = attackArmySize;
        nextAttackTime = earliestFirstAttack;
        Log($"Difficulty: {difficulty}.");

        if (seedPrefab == null || seedPrefab.GetComponent<CinderSeed>() == null)
        {
            Debug.LogWarning("[Ashborn AI] No Seed Prefab with a CinderSeed assigned: the AI can't grow any buildings.");
        }
    }

    private void Update()
    {
        if (MatchManager.Instance != null && MatchManager.Instance.IsMatchOver)
        {
            return;
        }

        elapsed += Time.deltaTime;
        thinkTimer -= Time.deltaTime;

        if (thinkTimer > 0f)
        {
            return;
        }

        thinkTimer = thinkInterval;
        Think();
    }

    /// <summary>
    /// Bigger maps: workers go further for embers, forward hearts are planted further apart
    /// (each still within reach of the last), and more hearts are allowed to bridge the distance.
    /// </summary>
    private void ScaleToMapSize()
    {
        MapGrid map = MapGrid.Instance;

        if (map == null)
        {
            return;
        }

        float factor = map.SizeFactor;

        if (maxShardDistance > 0f)
        {
            maxShardDistance *= Mathf.Sqrt(factor);
        }

        forwardHeartStep = Mathf.Min(forwardHeartStep * Mathf.Sqrt(factor), 24f);
        maxHearts += Mathf.RoundToInt((factor - 1f) * 1.5f);
    }

    private void ApplyDifficultyPreset()
    {
        switch (difficulty)
        {
            case AIDifficulty.Easy:
                targetWorkers = 6;
                minAshSweepers = 3;
                emberMiners = 1;
                maxShardDistance = 12f;
                maxSeedsAtOnce = 1;
                ashReserve = 60;
                maxNests = 1;
                maxVents = 1;
                firstVentAt = 120f;
                maxSpines = 1;
                maxHearts = 2;
                maxMaws = 0;
                maxRoots = 1;
                maxCradles = 1;
                workersBeforeArmy = 5;
                maxSoldiersInQueue = 1;
                armyAshReserve = 40;
                attackArmySize = 5;
                attackSizeGrowth = 1;
                maxAttackArmySize = 9;
                earliestFirstAttack = 360f;
                timeBetweenAttacks = 120f;
                retreatBelowRatio = 0.5f;
                maxForwardHeartWait = 180f;
                thinkInterval = 1.5f;
                break;

            case AIDifficulty.Normal:
                targetWorkers = 8;
                minAshSweepers = 3;
                emberMiners = 2;
                maxShardDistance = 22f;
                maxSeedsAtOnce = 1;
                ashReserve = 20;
                maxNests = 2;
                maxVents = 2;
                firstVentAt = 60f;
                maxSpines = 3;
                maxHearts = 4;
                maxMaws = 1;
                maxRoots = 2;
                maxCradles = 1;
                workersBeforeArmy = 4;
                maxSoldiersInQueue = 2;
                armyAshReserve = 10;
                attackArmySize = 8;
                attackSizeGrowth = 2;
                maxAttackArmySize = 18;
                earliestFirstAttack = 240f;
                timeBetweenAttacks = 50f;
                retreatBelowRatio = 0.3f;
                maxForwardHeartWait = 120f;
                thinkInterval = 1f;
                break;

            case AIDifficulty.Hard:
                targetWorkers = 10;
                minAshSweepers = 4;
                emberMiners = 3;
                maxShardDistance = 0f;
                maxSeedsAtOnce = 2;
                ashReserve = 0;
                maxNests = 3;
                maxVents = 3;
                firstVentAt = 40f;
                maxSpines = 4;
                maxHearts = 5;
                maxMaws = 1;
                maxRoots = 2;
                maxCradles = 2;
                workersBeforeArmy = 3;
                maxSoldiersInQueue = 2;
                armyAshReserve = 0;
                attackArmySize = 7;
                attackSizeGrowth = 3;
                maxAttackArmySize = 24;
                earliestFirstAttack = 180f;
                timeBetweenAttacks = 25f;
                retreatBelowRatio = 0.25f;
                maxForwardHeartWait = 90f;
                thinkInterval = 0.5f;
                break;
        }
    }

    /// <summary>Below this many Ashlings the AI spends only on new Ashlings (rebuilding after a raid).</summary>
    private const int RebuildBelowWorkers = 3;

    private void Think()
    {
        RefreshLists();

        if (mainHeart == null)
        {
            SetStatus($"No '{heartName}' of team {team} found. Check the Ashborn faction's Main Building and its Building Name.");

            if (!loggedMissingHeart)
            {
                loggedMissingHeart = true;
                Debug.LogWarning($"[Ashborn AI] {debugStatus}");
            }

            return;
        }

        TrainWorkers();
        HandleWorkerSafety();
        HandleMilitia();
        ResumeAbandonedSeeds();

        // Almost no Ashlings left (raided, a lost battle): rebuild the economy first.
        bool rebuilding = workers.Count < RebuildBelowWorkers;

        if (rebuilding)
        {
            SetStatus($"Rebuilding the economy ({workers.Count} Ashlings): only Ashlings until there are {RebuildBelowWorkers}.");
        }
        else
        {
            HandleGrownSeeds();
            HandleSeedPlanting();

            if (workers.Count >= Mathf.Min(workersBeforeArmy, 3))
            {
                TrainSoldiers();
            }
        }

        HandleAshMinimum();
        HandleEmberMining();
        RedirectDrySweepers();
        HandleIdleSweeping();
        HandleArmy();

        debugAsh = Ash;
        debugEmbers = Embers;
        debugWorkers = workers.Count;
        debugSweepers = CountSweepers();
        debugMiners = mineAssignments.Count;
        debugHearts = hearts.Count;
    }

    // ---------- Information ----------

    private void RefreshLists()
    {
        workers.Clear();
        army.Clear();
        var units = Unit.All;

        for (int i = 0; i < units.Count; i++)
        {
            Unit unit = units[i];

            if (unit == null || Team.Of(unit) != team)
            {
                continue;
            }

            if (unit.GetComponent<Builder>() != null)
            {
                workers.Add(unit);
            }
            else if (unit.GetComponent<Attacker>() != null)
            {
                army.Add(unit);
            }
        }

        ownBuildings.Clear();
        growingSeeds.Clear();
        grownSeeds.Clear();
        hearts.Clear();
        nests.Clear();

        foreach (Building building in FindObjectsByType<Building>())
        {
            if (building == null || Team.Of(building) != team)
            {
                continue;
            }

            ownBuildings.Add(building);
            CinderSeed seed = building.GetComponent<CinderSeed>();

            if (seed != null)
            {
                if (building.IsConstructed)
                {
                    grownSeeds.Add(seed);
                }
                else
                {
                    growingSeeds.Add(building);
                }

                continue;
            }

            if (!building.IsConstructed)
            {
                continue;
            }

            if (SameName(building.BuildingName, heartName))
            {
                hearts.Add(building);
            }
            else if (SameName(building.BuildingName, nestBuildingName))
            {
                UnitProducer producer = building.GetComponent<UnitProducer>();

                if (producer != null && producer.IsReady)
                {
                    nests.Add(producer);
                }
            }
        }

        // The main heart: the first one, or the closest to where it was if it died.
        if (mainHeart == null || !hearts.Contains(mainHeart))
        {
            mainHeart = hearts.Count > 0 ? hearts[0] : null;
        }

        myOrders.RemoveAll(order => order.IsCancelled || order.SiteCreated);

        var stale = new List<EmberGatherer>();

        foreach (var pair in mineAssignments)
        {
            if (pair.Key == null || !pair.Key.IsGathering || pair.Value == null)
            {
                stale.Add(pair.Key);
            }
        }

        foreach (EmberGatherer gatherer in stale)
        {
            mineAssignments.Remove(gatherer);
        }
    }

    private bool IsFleeing(Unit worker)
    {
        return fleeingUntil.TryGetValue(worker, out float until) && elapsed < until;
    }

    private bool IsIdle(Unit worker)
    {
        if (IsFleeing(worker))
        {
            return false;
        }

        Builder builder = worker.GetComponent<Builder>();
        EmberGatherer gatherer = worker.GetComponent<EmberGatherer>();
        AshSweeper sweeper = worker.GetComponent<AshSweeper>();
        Attacker attacker = worker.GetComponent<Attacker>();

        return !worker.IsMoving
            && (builder == null || !builder.IsBuilding)
            && (gatherer == null || !gatherer.IsGathering)
            && (sweeper == null || !sweeper.IsSweeping)
            && (attacker == null || attacker.Target == null);
    }

    private static bool IsSweeping(Unit worker)
    {
        AshSweeper sweeper = worker.GetComponent<AshSweeper>();
        return sweeper != null && sweeper.IsSweeping;
    }

    private static bool IsFeeding(Unit worker)
    {
        Builder builder = worker.GetComponent<Builder>();
        return builder != null && builder.IsBuilding;
    }

    private int CountSweepers()
    {
        int count = 0;

        for (int i = 0; i < workers.Count; i++)
        {
            if (IsSweeping(workers[i]))
            {
                count++;
            }
        }

        return count;
    }

    private int CountFreeWorkers()
    {
        int free = 0;

        for (int i = 0; i < workers.Count; i++)
        {
            if (!IsFeeding(workers[i]))
            {
                free++;
            }
        }

        return free;
    }

    private Unit NearestAvailableWorker(Vector3 position)
    {
        Unit best = null;
        float bestScore = float.MaxValue;

        for (int i = 0; i < workers.Count; i++)
        {
            Unit worker = workers[i];

            if (IsFeeding(worker) || IsFleeing(worker))
            {
                continue;
            }

            float score = Vector2.Distance(worker.transform.position, position) + (IsIdle(worker) ? 0f : 5f);

            if (score < bestScore)
            {
                bestScore = score;
                best = worker;
            }
        }

        return best;
    }

    // ---------- Ashlings ----------

    private void TrainWorkers()
    {
        if (workers.Count >= targetWorkers)
        {
            SetStatus($"Enough Ashlings ({workers.Count}/{targetWorkers}).");
            return;
        }

        // A Nest but a small army: soldiers first, as long as there are enough Ashlings to work
        // (and unless ash is piling up anyway).
        int armyFirstUntil = Mathf.Max(3, currentAttackSize / 2);

        if (nests.Count > 0 && workers.Count >= workersBeforeArmy && CountSoldiers() < armyFirstUntil && Ash < 150)
        {
            SetStatus($"Army first: {CountSoldiers()}/{armyFirstUntil} soldiers before more Ashlings.");
            return;
        }

        UnitProducer producer = null;

        for (int i = 0; i < hearts.Count; i++)
        {
            UnitProducer candidate = hearts[i].GetComponent<UnitProducer>();

            if (candidate != null && candidate.IsReady && candidate.QueueCount == 0)
            {
                producer = candidate;
                break;
            }
        }

        if (producer == null)
        {
            return;
        }

        ProducibleUnit worker = producer.FindUnit(workerUnitName);

        if (worker == null || worker.Prefab == null)
        {
            SetStatus($"No unit with Display Name '{workerUnitName}' (with a Prefab) in the {heartName}'s Unit Producer list.");
            return;
        }

        if (Resources == null || !Resources.CanAfford(worker.Cost))
        {
            SetStatus($"Waiting for ash to train an {workerUnitName} (has {Ash} ash).");
            return;
        }

        if (producer.TryQueue(worker))
        {
            SetStatus($"Training an {workerUnitName}.");
            Log($"Training an {workerUnitName} ({workers.Count + 1}/{targetWorkers}).");
        }
    }

    private void HandleWorkerSafety()
    {
        var expired = new List<Unit>();

        foreach (var pair in fleeingUntil)
        {
            if (pair.Key == null || elapsed >= pair.Value)
            {
                expired.Add(pair.Key);
            }
        }

        foreach (Unit unit in expired)
        {
            fleeingUntil.Remove(unit);
        }

        for (int i = 0; i < workers.Count; i++)
        {
            Unit worker = workers[i];

            if (worker == null || IsFleeing(worker) || IsFeeding(worker))
            {
                continue;
            }

            // Already near a heart: the militia and the army handle it there.
            if (DistanceToNearestHeart(worker.transform.position) < 8f)
            {
                continue;
            }

            if (!SeesEnemySoldier(worker, workerFleeRadius))
            {
                continue;
            }

            StopWork(worker);
            MarkDanger(worker.transform.position);

            Building home = NearestHeart(worker.transform.position);
            Vector3 homePosition = home != null ? home.transform.position : mainHeart.transform.position;
            Vector2 offset = Random.insideUnitCircle * 2.5f;
            worker.MoveTo(homePosition + new Vector3(offset.x, offset.y, 0f));
            fleeingUntil[worker] = elapsed + fleeDuration;
            Log("An Ashling flees to a heart.");
        }
    }

    private void StopWork(Unit worker)
    {
        EmberGatherer gatherer = worker.GetComponent<EmberGatherer>();

        if (gatherer != null)
        {
            gatherer.Cancel();
            mineAssignments.Remove(gatherer);
        }

        AshSweeper sweeper = worker.GetComponent<AshSweeper>();

        if (sweeper != null)
        {
            sweeper.Cancel();
        }

        Attacker attacker = worker.GetComponent<Attacker>();

        if (attacker != null)
        {
            attacker.OnMoveCommand();
        }
    }

    private bool SeesEnemySoldier(Unit unit, float radius)
    {
        SpatialIndex.QueryHealth(unit.transform.position, radius, nearbyHealth);

        for (int i = 0; i < nearbyHealth.Count; i++)
        {
            Health other = nearbyHealth[i];

            if (other == null || other.IsDead || !IsEnemy(other))
            {
                continue;
            }

            if (other.GetComponent<Unit>() == null || other.GetComponent<Builder>() != null || other.GetComponent<Attacker>() == null)
            {
                continue;
            }

            if (HiddenInDarkness.IsHiddenTarget(other, unit))
            {
                continue;
            }

            if (Vector2.Distance(unit.transform.position, other.transform.position) <= radius)
            {
                return true;
            }
        }

        return false;
    }

    // ---------- Militia ----------

    /// <summary>When enemy soldiers attack the base, Ashlings nearby drop their work and fight (feeders keep feeding).</summary>
    private void HandleMilitia()
    {
        Health threat = FindBaseThreat();

        if (threat == null)
        {
            return;
        }

        Vector3 attackPoint = threat.transform.position;

        // Ashlings are weak fighters and cost ash to replace: while soldiers defend, they get out of the way.
        if (CountSoldiers() >= 2)
        {
            MoveWorkersAwayFrom(attackPoint);
            return;
        }

        int called = 0;

        for (int i = 0; i < workers.Count; i++)
        {
            Unit worker = workers[i];

            if (worker == null || IsFeeding(worker) || Vector2.Distance(worker.transform.position, attackPoint) > militiaRadius)
            {
                continue;
            }

            Attacker attacker = worker.GetComponent<Attacker>();

            if (attacker == null)
            {
                continue;
            }

            if (attacker.Target != null && Vector2.Distance(attacker.Target.transform.position, attackPoint) <= militiaRadius)
            {
                continue;
            }

            Health target = ClosestEnemySoldierNear(worker.transform.position, attackPoint, 8f);

            if (target == null)
            {
                continue;
            }

            EmberGatherer gatherer = worker.GetComponent<EmberGatherer>();

            if (gatherer != null)
            {
                gatherer.Cancel();
                mineAssignments.Remove(gatherer);
            }

            AshSweeper sweeper = worker.GetComponent<AshSweeper>();

            if (sweeper != null)
            {
                sweeper.Cancel();
            }

            attacker.Attack(target);
            called++;
        }

        if (called > 0)
        {
            Log($"The base is attacked! {called} Ashlings fight.");
        }
    }

    /// <summary>Ashlings near a fight step back behind the nearest heart (away from the attack) until it's over.</summary>
    private void MoveWorkersAwayFrom(Vector3 attackPoint)
    {
        int moved = 0;

        for (int i = 0; i < workers.Count; i++)
        {
            Unit worker = workers[i];

            if (worker == null || IsFeeding(worker) || IsFleeing(worker)
                || Vector2.Distance(worker.transform.position, attackPoint) > 9f)
            {
                continue;
            }

            Building heart = NearestHeart(worker.transform.position);

            if (heart == null)
            {
                continue;
            }

            Vector3 away = heart.transform.position - attackPoint;
            away.z = 0f;
            Vector3 safe = heart.transform.position + (away.sqrMagnitude > 0.01f ? away.normalized : Vector3.down) * 4f;

            StopWork(worker);
            Vector2 offset = Random.insideUnitCircle * 1.5f;
            worker.MoveTo(safe + new Vector3(offset.x, offset.y, 0f));
            fleeingUntil[worker] = elapsed + fleeDuration;
            moved++;
        }

        if (moved > 0)
        {
            Log($"The base is attacked: {moved} Ashlings step back behind the heart.");
        }
    }

    /// <summary>The closest enemy soldier near any of our buildings.</summary>
    private Health FindBaseThreat()
    {
        Health closest = null;
        float closestDistance = float.MaxValue;
        var healths = Health.All;

        for (int i = 0; i < healths.Count; i++)
        {
            Health candidate = healths[i];

            if (!IsEnemySoldier(candidate))
            {
                continue;
            }

            for (int b = 0; b < ownBuildings.Count; b++)
            {
                if (ownBuildings[b] == null)
                {
                    continue;
                }

                float distance = Vector2.Distance(candidate.transform.position, ownBuildings[b].transform.position);

                if (distance <= militiaTriggerRadius && distance < closestDistance)
                {
                    closestDistance = distance;
                    closest = candidate;
                }
            }
        }

        return closest;
    }

    private Health ClosestEnemySoldierNear(Vector3 from, Vector3 attackPoint, float radius)
    {
        Health best = null;
        float bestDistance = float.MaxValue;
        var healths = Health.All;

        for (int i = 0; i < healths.Count; i++)
        {
            Health candidate = healths[i];

            if (!IsEnemySoldier(candidate) || Vector2.Distance(candidate.transform.position, attackPoint) > radius)
            {
                continue;
            }

            float distance = Vector2.Distance(candidate.transform.position, from);

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        return best;
    }

    private bool IsEnemySoldier(Health candidate)
    {
        return candidate != null && !candidate.IsDead && IsEnemy(candidate)
            && candidate.GetComponent<Unit>() != null
            && candidate.GetComponent<Attacker>() != null
            && candidate.GetComponent<Builder>() == null;
    }

    // ---------- Seeds ----------

    /// <summary>A growing seed whose Ashling died or was pulled away: send another one to feed it.</summary>
    private void ResumeAbandonedSeeds()
    {
        for (int s = 0; s < growingSeeds.Count; s++)
        {
            Building seed = growingSeeds[s];

            if (seed == null || HasFeeder(seed))
            {
                continue;
            }

            if (CountFreeWorkers() <= minWorkersForSeed)
            {
                return;
            }

            Unit worker = NearestAvailableWorker(seed.transform.position);

            if (worker == null)
            {
                return;
            }

            StopWork(worker);
            BuildOrder order = BuildOrder.ForExistingSite(seed, team);
            worker.GetComponent<Builder>().AssignOrder(order, false);
            Log("Sending an Ashling to feed an abandoned seed.");
        }
    }

    private bool HasFeeder(Building site)
    {
        for (int i = 0; i < workers.Count; i++)
        {
            Builder builder = workers[i].GetComponent<Builder>();

            if (builder != null && builder.IsBuilding && builder.CurrentSite == site)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Chooses a form for every grown seed (waits for resources if the wanted form is too expensive).</summary>
    private void HandleGrownSeeds()
    {
        for (int i = 0; i < grownSeeds.Count; i++)
        {
            CinderSeed seed = grownSeeds[i];

            if (seed == null)
            {
                continue;
            }

            string formName = ChooseForm(seed.transform.position);
            RebirthOption form = seed.FindForm(formName);

            // The wanted form is missing or has no prefab: take what the base needs instead of waiting forever.
            if (form == null || form.Prefab == null)
            {
                string missing = formName;
                formName = MostNeededBaseForm() ?? spineFormName;
                form = seed.FindForm(formName);

                if (form == null || form.Prefab == null)
                {
                    debugSeeds = $"The Cinder Seed's '{missing}' and '{formName}' forms are missing or have no Prefab (check its Forms list)";
                    continue;
                }

                if (!warnedMissingForm)
                {
                    warnedMissingForm = true;
                    Debug.LogWarning($"[Ashborn AI] The Cinder Seed's '{missing}' form is missing or has no Prefab: using '{formName}' instead.");
                }
            }

            if (!seed.CanRebirth(form, out string reason))
            {
                // A big form that doesn't fit, or a form that can't grow at this spot (or isn't earned yet): settle for a Spine.
                if (reason.StartsWith("Not enough free space") || reason.StartsWith("Can't grow here") || reason.StartsWith("Locked"))
                {
                    RebirthOption spine = seed.FindForm(spineFormName);

                    if (spine != null && seed.TryRebirth(spine))
                    {
                        Log($"No room for a {formName}: the seed becomes a Spine.");
                    }

                    continue;
                }

                debugSeeds = $"A seed waits to become a {formName} ({reason})";
                continue;
            }

            if (seed.TryRebirth(form))
            {
                debugSeeds = $"A seed was reborn as a {formName}";
                Log($"A seed is reborn as a {formName}.");

                if (SameName(formName, heartFormName))
                {
                    forwardHeartSince = -1f;
                }
            }
        }
    }

    /// <summary>Has the AI earned this seed form yet (its BuildCondition unlock)? Missing forms count as unlocked.</summary>
    private bool FormUnlocked(string formName)
    {
        CinderSeed seed = seedPrefab != null ? seedPrefab.GetComponent<CinderSeed>() : null;
        RebirthOption form = seed != null ? seed.FindForm(formName) : null;
        return form == null || form.Prefab == null || BuildCondition.IsUnlocked(form.Prefab, team);
    }

    /// <summary>What a seed at this spot should become.</summary>
    private string ChooseForm(Vector3 position)
    {
        // Away from every heart: it was planted to be a new heart.
        // A starving empire (not enough ash for its hearts) grows no new heart.
        if (DistanceToNearestHeart(position) > newHeartDistance && (hearts.Count < maxHearts || forwardHeartSince >= 0f)
            && !HeartHunger.IsStarving(team))
        {
            return heartFormName;
        }

        string need = MostNeededBaseForm();
        return need ?? spineFormName;
    }

    /// <summary>The form the base needs most right now, or null if it has everything.</summary>
    private string MostNeededBaseForm()
    {
        int nestCount = CountOwnBuildings(nestBuildingName) + CountRising(nestBuildingName);
        int ventCount = CountOwnBuildings(ventBuildingName) + CountRising(ventBuildingName);
        int spineCount = CountOwnBuildings(spineBuildingName) + CountRising(spineBuildingName);
        int soldiers = CountSoldiers();

        if (nestCount == 0)
        {
            return nestFormName;
        }

        if (ventCount < maxVents && elapsed >= firstVentAt && soldiers >= 2 && ventCount < 1 + nestCount / 2)
        {
            return ventFormName;
        }

        if (nestCount < maxNests && soldiers >= soldiersPerExtraNest * nestCount)
        {
            return nestFormName;
        }

        // The new forms, once the base basics stand.
        int rootCount = CountOwnBuildings(rootBuildingName) + CountRising(rootBuildingName);
        int mawCount = CountOwnBuildings(mawBuildingName) + CountRising(mawBuildingName);
        int cradleCount = CountOwnBuildings(cradleBuildingName) + CountRising(cradleBuildingName);

        if (rootCount < maxRoots && elapsed >= rootAfterSeconds && soldiers >= 3 && rootCount < hearts.Count && FormUnlocked(rootFormName))
        {
            return rootFormName;
        }

        if (cradleCount < maxCradles && elapsed >= cradleAfterSeconds && soldiers >= soldiersForCradle && FormUnlocked(cradleFormName))
        {
            return cradleFormName;
        }

        if (mawCount < maxMaws && elapsed >= mawAfterSeconds && Embers >= embersForMaw && FormUnlocked(mawFormName))
        {
            return mawFormName;
        }

        if (spineCount < Mathf.Min(maxSpines, hearts.Count * spinesPerHeart))
        {
            return spineFormName;
        }

        if (ventCount < maxVents && elapsed >= firstVentAt)
        {
            return ventFormName;
        }

        return null;
    }

    /// <summary>Plants a new seed when there's a need: a base form, a forward heart, or more command room.</summary>
    private void HandleSeedPlanting()
    {
        if (seedPrefab == null)
        {
            debugSeeds = "No Seed Prefab assigned";
            return;
        }

        int seedsNow = growingSeeds.Count + grownSeeds.Count + myOrders.Count;

        if (seedsNow >= maxSeedsAtOnce)
        {
            if (string.IsNullOrEmpty(debugSeeds) || !debugSeeds.StartsWith("A seed waits"))
            {
                debugSeeds = $"{seedsNow} seed(s) growing";
            }

            return;
        }

        if (CountFreeWorkers() <= minWorkersForSeed)
        {
            debugSeeds = $"Not enough free Ashlings to feed a seed ({CountFreeWorkers()})";
            return;
        }

        int seedTotal = SeedTotalAshCost();

        if (Ash < seedTotal + ashReserve)
        {
            debugSeeds = $"Saving up for a seed ({Ash}/{seedTotal + ashReserve} ash)";
            return;
        }

        // 1. A forward heart before a far attack, or a new heart when the army is out of room.
        bool wantsForwardHeart = forwardHeartSince >= 0f;
        bool outOfRoom = nests.Count > 0 && !CommandManager.HasRoom(team, 2);

        // A forward heart toward the enemy may go past the heart limit (its rising price and hunger are the limit),
        // otherwise the army can get stuck with the enemy beyond reach.
        if (wantsForwardHeart || (outOfRoom && hearts.Count < maxHearts))
        {
            if (TryFindNewHeartSpot(wantsForwardHeart, out Vector2Int heartCell) && PlaceSeed(heartCell))
            {
                debugSeeds = wantsForwardHeart ? "Planting a forward heart toward the enemy" : "Planting a new heart (out of command room)";
                Log(debugSeeds + ".");
                return;
            }
        }

        // 2. A form for the base.
        string need = MostNeededBaseForm();

        if (need == null)
        {
            debugSeeds = "The base has everything it needs";
            return;
        }

        Building anchor = NearestHeart(mainHeart.transform.position) ?? mainHeart;

        if (TryFindSpotNear(anchor.transform.position, 5f, 10f, out Vector2Int cell) && PlaceSeed(cell))
        {
            debugSeeds = $"Planting a seed for a {need}";
            Log(debugSeeds + ".");
        }
        else
        {
            debugSeeds = $"No free spot for a seed (for a {need})";
        }
    }

    private int SeedTotalAshCost()
    {
        int total = AshCost(seedPrefab.Cost);
        CinderSeed seed = seedPrefab.GetComponent<CinderSeed>();

        // Feeding is paid while it grows; count a typical amount on top.
        return total + (seed != null ? 40 : 0);
    }

    private bool PlaceSeed(Vector2Int cell)
    {
        MapGrid map = MapGrid.Instance;

        if (map == null)
        {
            return false;
        }

        Vector3 position = map.CellToWorldCenter(cell);
        Unit worker = NearestAvailableWorker(position);

        if (worker == null)
        {
            return false;
        }

        StopWork(worker);

        // No marker: the player shouldn't see the AI's plans.
        BuildOrder order = new BuildOrder(seedPrefab, cell, position, null, team);
        worker.GetComponent<Builder>().AssignOrder(order, false);
        myOrders.Add(order);
        return true;
    }

    /// <summary>
    /// A spot for a new heart: toward the enemy (forward) or toward the map center (more room),
    /// beyond the reach of the existing hearts but not too close to enemy buildings.
    /// </summary>
    private bool TryFindNewHeartSpot(bool towardEnemy, out Vector2Int bestCell)
    {
        bestCell = default;
        MapGrid map = MapGrid.Instance;

        if (map == null)
        {
            return false;
        }

        Building front = FrontHeart();
        Vector3 from = front.transform.position;
        Vector3 goal = towardEnemy && TryFindAttackTarget(out Vector3 target) ? target : map.transform.position;
        Vector3 direction = goal - from;
        direction.z = 0f;

        if (direction.sqrMagnitude < 1f)
        {
            direction = Random.insideUnitCircle.normalized;
        }

        Vector3 center = from + direction.normalized * forwardHeartStep;
        Building[] allBuildings = FindObjectsByType<Building>();
        float bestScore = float.MaxValue;
        bool found = false;

        for (int attempt = 0; attempt < 30; attempt++)
        {
            Vector2 jitter = Random.insideUnitCircle * 5f;
            Vector3 point = center + new Vector3(jitter.x, jitter.y, 0f);
            Vector2Int cell = map.WorldToCell(point);
            Vector3 cellCenter = map.CellToWorldCenter(cell);

            if (!IsValidSpot(cell) || DistanceToNearestHeart(cellCenter) <= newHeartDistance
                || NearEnemyBuilding(cellCenter, allBuildings, forwardSafeDistance))
            {
                continue;
            }

            float score = Vector2.Distance(cellCenter, center);

            if (score < bestScore)
            {
                bestScore = score;
                bestCell = cell;
                found = true;
            }
        }

        return found;
    }

    // ---------- Army ----------

    private void TrainSoldiers()
    {
        if (nests.Count == 0 || Resources == null || workers.Count < 2)
        {
            return;
        }

        for (int i = 0; i < nests.Count; i++)
        {
            UnitProducer nest = nests[i];

            if (nest.QueueCount >= maxSoldiersInQueue)
            {
                continue;
            }

            if (!CommandManager.HasRoom(team, 1))
            {
                debugTraining = "No command room (needs another Cinder Heart or absorbed cinders)";
                continue;
            }

            List<string> wanted = SoldierTypesByNeed();
            var skipped = new List<string>();

            for (int w = 0; w < wanted.Count; w++)
            {
                ProducibleUnit soldier = FindSoldier(nest, wanted[w]);

                if (soldier == null)
                {
                    skipped.Add($"{wanted[w]} not in the Nest list (it has: {NestListText(nest)})");
                    continue;
                }

                if (soldier.Prefab == null)
                {
                    skipped.Add($"{wanted[w]} has no prefab");
                    continue;
                }

                // Not enough room (e.g. a whole pack of Hounds): try the next type.
                if (!CommandManager.HasRoom(team, soldier.CommandSlotCost))
                {
                    skipped.Add($"{soldier.DisplayName} needs {soldier.CommandSlotCost} command slots");
                    continue;
                }

                // Keep ash for Ashlings and seeds; wait for the wanted type instead of buying a cheaper one.
                if (!Resources.CanAfford(soldier.Cost) || Ash - AshCost(soldier.Cost) < armyAshReserve)
                {
                    // Missing embers only (Seer): try the next type instead of waiting forever.
                    if (Ash - AshCost(soldier.Cost) >= armyAshReserve)
                    {
                        skipped.Add($"{soldier.DisplayName} needs embers");
                        continue;
                    }

                    debugTraining = $"Saving up for {soldier.DisplayName}" + SkippedText(skipped);
                    break;
                }

                if (nest.TryQueue(soldier))
                {
                    debugTraining = $"Training {soldier.DisplayName}" + SkippedText(skipped);
                    Log($"Training {soldier.DisplayName}.");
                }

                break;
            }
        }
    }

    /// <summary>
    /// Finds a soldier in a Nest's list: by its Display Name, or by the Unit Name on its prefab
    /// (Hounds may be called "Cinder Hound" or "Cinder Hounds" in either place).
    /// </summary>
    private ProducibleUnit FindSoldier(UnitProducer nest, string wanted)
    {
        bool isHound = SameName(wanted, houndUnitName) || SameName(wanted, houndName);
        ProducibleUnit found = nest.FindUnit(wanted);

        if (found == null && isHound)
        {
            found = nest.FindUnit(SameName(wanted, houndName) ? houndUnitName : houndName);
        }

        if (found != null)
        {
            return found;
        }

        var entries = nest.Units;

        for (int i = 0; i < entries.Count; i++)
        {
            ProducibleUnit entry = entries[i];

            if (entry == null || entry.Prefab == null)
            {
                continue;
            }

            string unitName = entry.Prefab.UnitName;

            if (SameName(unitName, wanted) || (isHound && (SameName(unitName, houndName) || SameName(unitName, houndUnitName))))
            {
                return entry;
            }
        }

        return null;
    }

    private static string NestListText(UnitProducer nest)
    {
        var names = new List<string>();
        var entries = nest.Units;

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i] != null)
            {
                names.Add($"'{entries[i].DisplayName}'");
            }
        }

        return names.Count > 0 ? string.Join(", ", names) : "nothing";
    }

    private static string SkippedText(List<string> skipped)
    {
        return skipped.Count > 0 ? $" (skipped: {string.Join(", ", skipped)})" : string.Empty;
    }

    /// <summary>Soldier types sorted by how far each is below its wanted share (most needed first).</summary>
    private List<string> SoldierTypesByNeed()
    {
        float huskShare = Mathf.Max(0f, 1f - houndShare - seerShare);
        var wants = new Dictionary<string, float>
        {
            { houndUnitName, houndShare },
            { huskUnitName, huskShare },
            { seerUnitName, seerShare }
        };

        var counts = new Dictionary<string, float>
        {
            { houndUnitName, 0f },
            { huskUnitName, 0f },
            { seerUnitName, 0f }
        };

        float total = 0f;

        for (int i = 0; i < army.Count; i++)
        {
            Unit unit = army[i];

            if (unit == null)
            {
                continue;
            }

            // A pack of 3 Hounds counts as one choice.
            if (SameName(unit.UnitName, houndName) || SameName(unit.UnitName, houndUnitName))
            {
                counts[houndUnitName] += 1f / 3f;
                total += 1f / 3f;
            }
            else if (SameName(unit.UnitName, huskUnitName))
            {
                counts[huskUnitName] += 1f;
                total += 1f;
            }
            else if (SameName(unit.UnitName, seerUnitName))
            {
                counts[seerUnitName] += 1f;
                total += 1f;
            }
        }

        var types = new List<string>(wants.Keys);
        types.Sort((a, b) =>
        {
            float needA = wants[a] - (total > 0f ? counts[a] / total : 0f);
            float needB = wants[b] - (total > 0f ? counts[b] / total : 0f);
            return needB.CompareTo(needA);
        });

        return types;
    }

    private void HandleArmy()
    {
        Building front = FrontHeart();
        Vector3 rally = RallyPoint(front);

        for (int i = 0; i < nests.Count; i++)
        {
            nests[i].SetRallyPointSilently(rally);
        }

        reorderTimer -= thinkInterval;
        bool reorderNow = reorderTimer <= 0f;

        if (reorderNow)
        {
            reorderTimer = reorderInterval;
        }

        int soldiers = CountSoldiers();
        debugArmy = $"{soldiers} soldiers (attack at {currentAttackSize}), next attack in {Mathf.Max(0f, nextAttackTime - elapsed):0}s";

        if (reorderNow && !(marchingBeyondReach && armyState == ArmyState.Attacking))
        {
            PullBackStrays();
        }

        if (armyState != ArmyState.Attacking)
        {
            marchingBeyondReach = false;
        }

        // Defending always comes first.
        Health threat = FindThreat();

        if (threat != null)
        {
            if (armyState != ArmyState.Defending)
            {
                armyState = ArmyState.Defending;
                Log("Under attack! Defending.");
                SendArmy(threat.transform.position, true);
            }
            else if (reorderNow)
            {
                SendArmy(threat.transform.position, false);
            }

            debugArmyState = armyState.ToString();
            return;
        }

        switch (armyState)
        {
            case ArmyState.Defending:
                armyState = ArmyState.Gathering;
                Log("Threat gone. Back to the hearts.");
                SendArmy(rally, true);
                break;

            case ArmyState.Gathering:
                bool ready = soldiers >= currentAttackSize && elapsed >= nextAttackTime;

                if (ready && TryFindAttackTarget(out attackTarget))
                {
                    // Too far from any heart: soldiers would crumble on the way. Grow a forward heart first;
                    // meanwhile (or if no heart can grow) only attack what lies within the hearts' reach.
                    float reach = Vector2.Distance(front.transform.position, attackTarget);
                    // A forward heart is always worth trying (even while starving: it's the way out of a stalemate).
                    bool canGrowHeart = true;

                    if (reach > forwardHeartBeyond || !IsWithinHeartReach(attackTarget))
                    {
                        if (canGrowHeart && forwardHeartSince < 0f)
                        {
                            forwardHeartSince = elapsed;
                            Log("The enemy is far: growing a forward heart before attacking.");
                        }

                        bool stillWaiting = canGrowHeart && elapsed - forwardHeartSince < maxForwardHeartWait;

                        // Waited long with a big army and no heart came: march anyway. Some will crumble on the way,
                        // but a huge army standing at home forever is worse.
                        bool marchAnyway = !stillWaiting && soldiers >= Mathf.CeilToInt(currentAttackSize * 1.5f);

                        if (marchAnyway)
                        {
                            marchingBeyondReach = true;
                            Log("No forward heart could grow: the army marches anyway, beyond the hearts' reach.");
                        }
                        else if (stillWaiting || !TryFindTargetWithinHeartReach(out attackTarget))
                        {
                            if (!stillWaiting)
                            {
                                // Nothing in reach and no heart coming: try growing one again later.
                                forwardHeartSince = -1f;
                            }

                            debugArmyState = "Gathering (the enemy is beyond the hearts' reach)";

                            if (reorderNow)
                            {
                                SendIdleArmyTo(rally, 3f);
                            }

                            return;
                        }
                    }

                    forwardHeartSince = -1f;
                    armyState = ArmyState.Attacking;
                    armySizeAtLaunch = soldiers;
                    currentAttackSize = Mathf.Min(maxAttackArmySize, currentAttackSize + attackSizeGrowth);
                    Log($"The ash rises: attacking with {soldiers} soldiers!");
                    SendArmy(attackTarget, true);
                }
                else if (reorderNow)
                {
                    SendIdleArmyTo(rally, 3f);
                }

                break;

            case ArmyState.Attacking:
                if (soldiers <= Mathf.CeilToInt(armySizeAtLaunch * retreatBelowRatio))
                {
                    armyState = ArmyState.Gathering;
                    nextAttackTime = elapsed + timeBetweenAttacks;
                    Log("The attack failed. Falling back to the hearts.");
                    SendArmy(rally, true);
                    break;
                }

                if (reorderNow)
                {
                    // Marching on purpose: keep going for the target, whatever the reach.
                    if (marchingBeyondReach)
                    {
                        if (TryFindAttackTarget(out attackTarget))
                        {
                            SendIdleArmyTo(attackTarget, 2f);
                        }
                    }
                    // Only targets the hearts can reach; nothing left in reach: back to the hearts.
                    else if (TryFindAttackTarget(out attackTarget) && IsWithinHeartReach(attackTarget))
                    {
                        SendIdleArmyTo(attackTarget, 2f);
                    }
                    else if (TryFindTargetWithinHeartReach(out attackTarget))
                    {
                        SendIdleArmyTo(attackTarget, 2f);
                    }
                    else
                    {
                        armyState = ArmyState.Gathering;
                        nextAttackTime = elapsed + timeBetweenAttacks * 0.5f;
                        Log("The enemy is beyond the hearts' reach: back to the hearts.");
                        SendArmy(rally, true);
                    }
                }

                break;
        }

        debugArmyState = armyState.ToString();
    }

    private int CountSoldiers()
    {
        return army.Count;
    }

    // ---------- Heart reach (soldiers crumble far from every heart) ----------

    /// <summary>How far from a heart soldiers may fight without crumbling (with a small safety margin).</summary>
    private float SafeReach(Building heart)
    {
        CinderHeart cinderHeart = heart != null ? heart.GetComponent<CinderHeart>() : null;
        float tether = cinderHeart != null ? cinderHeart.TetherRadius : 20f;
        return tether * 0.85f;
    }

    /// <summary>Is this point close enough to one of our hearts that soldiers fighting there don't crumble?</summary>
    private bool IsWithinHeartReach(Vector3 point)
    {
        for (int i = 0; i < hearts.Count; i++)
        {
            if (hearts[i] != null && Vector2.Distance(point, hearts[i].transform.position) <= SafeReach(hearts[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The nearest enemy building or soldier our hearts can reach (not hollows), if any.</summary>
    private bool TryFindTargetWithinHeartReach(out Vector3 target)
    {
        target = default;
        float bestDistance = float.MaxValue;
        Vector3 from = FrontHeart() != null ? FrontHeart().transform.position : mainHeart.transform.position;
        var healths = Health.All;

        for (int i = 0; i < healths.Count; i++)
        {
            Health health = healths[i];

            if (health == null || health.IsDead || !IsEnemy(health) || Team.Of(health) == TeamId.Hollow)
            {
                continue;
            }

            Vector3 position = health.transform.position;

            if (!IsWithinHeartReach(position))
            {
                continue;
            }

            float distance = Vector2.Distance(position, from);

            if (distance < bestDistance)
            {
                bestDistance = distance;
                target = position;
            }
        }

        return bestDistance < float.MaxValue;
    }

    /// <summary>Soldiers that chased too far from every heart walk back before they crumble.</summary>
    private void PullBackStrays()
    {
        for (int i = 0; i < army.Count; i++)
        {
            Unit unit = army[i];

            if (unit == null)
            {
                continue;
            }

            Building heart = NearestHeart(unit.transform.position);

            if (heart == null || Vector2.Distance(unit.transform.position, heart.transform.position) <= SafeReach(heart) * 1.05f)
            {
                continue;
            }

            Attacker attacker = unit.GetComponent<Attacker>();

            if (attacker != null)
            {
                attacker.StopAll();
            }

            unit.MoveTo(heart.transform.position);

            if (attacker != null)
            {
                attacker.OnMoveCommand();
            }
        }
    }

    private void SendArmy(Vector3 point, bool everyone)
    {
        for (int i = 0; i < army.Count; i++)
        {
            Unit unit = army[i];
            Attacker attacker = unit.GetComponent<Attacker>();

            if (attacker == null || IsBusyWithAbility(unit))
            {
                continue;
            }

            if (!everyone && (unit.IsMoving || attacker.Target != null))
            {
                continue;
            }

            Vector2 offset = Random.insideUnitCircle * 1.5f;
            attacker.AttackMove(point + new Vector3(offset.x, offset.y, 0f));
        }
    }

    private void SendIdleArmyTo(Vector3 point, float closeEnough)
    {
        for (int i = 0; i < army.Count; i++)
        {
            Unit unit = army[i];
            Attacker attacker = unit.GetComponent<Attacker>();

            if (attacker == null || unit.IsMoving || attacker.Target != null || IsBusyWithAbility(unit))
            {
                continue;
            }

            if (Vector2.Distance(unit.transform.position, point) <= closeEnough)
            {
                continue;
            }

            Vector2 offset = Random.insideUnitCircle * 1.5f;
            attacker.AttackMove(point + new Vector3(offset.x, offset.y, 0f));
        }
    }

    private static bool IsBusyWithAbility(Unit unit)
    {
        foreach (UnitAbility ability in unit.GetComponents<UnitAbility>())
        {
            if (ability.IsChanneling)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A few steps in front of the front heart, toward the enemy (well inside its tether).</summary>
    private Vector3 RallyPoint(Building front)
    {
        Vector3 basePosition = front.transform.position;
        Vector3 goal;

        if (!TryFindAttackTarget(out goal))
        {
            MapGrid map = MapGrid.Instance;
            goal = map != null ? map.transform.position : Vector3.zero;
        }

        Vector3 direction = goal - basePosition;
        direction.z = 0f;

        if (direction.sqrMagnitude < 0.01f)
        {
            direction = Vector3.down;
        }

        return basePosition + direction.normalized * rallyDistance;
    }

    /// <summary>The closest enemy unit near any of our buildings or near Ashlings at home, or null.</summary>
    private Health FindThreat()
    {
        Health closest = null;
        float closestDistance = float.MaxValue;
        var healths = Health.All;

        for (int i = 0; i < healths.Count; i++)
        {
            Health candidate = healths[i];

            if (candidate == null || candidate.IsDead || !IsEnemy(candidate) || candidate.GetComponent<Unit>() == null)
            {
                continue;
            }

            for (int b = 0; b < ownBuildings.Count; b++)
            {
                if (ownBuildings[b] == null)
                {
                    continue;
                }

                float distance = Vector2.Distance(candidate.transform.position, ownBuildings[b].transform.position);

                if (distance <= defendRadius && distance < closestDistance)
                {
                    closestDistance = distance;
                    closest = candidate;
                }
            }
        }

        return closest;
    }

    /// <summary>The enemy building closest to our front heart (lights first: the Ashborn don't fear them, they just burn).</summary>
    private bool TryFindAttackTarget(out Vector3 target)
    {
        target = default;

        if (mainHeart == null)
        {
            return false;
        }

        Building best = null;
        float bestScore = float.MaxValue;
        Vector3 from = FrontHeart().transform.position;

        foreach (Building building in FindObjectsByType<Building>())
        {
            if (building == null || !IsEnemy(building))
            {
                continue;
            }

            float score = Vector2.Distance(building.transform.position, from);

            if (score < bestScore)
            {
                bestScore = score;
                best = building;
            }
        }

        if (best == null)
        {
            return false;
        }

        target = best.transform.position;
        return true;
    }

    /// <summary>The heart closest to the enemy (where the army gathers).</summary>
    private Building FrontHeart()
    {
        if (hearts.Count <= 1)
        {
            return mainHeart;
        }

        Vector3 enemy = default;
        bool hasEnemy = false;

        foreach (StartLocation location in FindObjectsByType<StartLocation>())
        {
            if (location != null && Vector2.Distance(location.transform.position, mainHeart.transform.position) > 10f)
            {
                enemy = location.transform.position;
                hasEnemy = true;
                break;
            }
        }

        if (!hasEnemy)
        {
            return mainHeart;
        }

        Building best = mainHeart;
        float bestDistance = Vector2.Distance(mainHeart.transform.position, enemy);

        for (int i = 0; i < hearts.Count; i++)
        {
            float distance = Vector2.Distance(hearts[i].transform.position, enemy);

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = hearts[i];
            }
        }

        return best;
    }

    // ---------- Ash and embers ----------

    /// <summary>Ash comes first: make sure enough Ashlings sweep (idle ones, then miners).</summary>
    private void HandleAshMinimum()
    {
        if (AshField.Instance == null)
        {
            return;
        }

        int sweepers = CountSweepers();
        Vector3 area = AshAreaCenter();

        for (int pass = 0; pass < 2 && sweepers < minAshSweepers; pass++)
        {
            for (int i = 0; i < workers.Count && sweepers < minAshSweepers; i++)
            {
                Unit worker = workers[i];

                if (IsFeeding(worker) || IsSweeping(worker) || IsFleeing(worker))
                {
                    continue;
                }

                if (pass == 0 && !IsIdle(worker))
                {
                    continue;
                }

                AshSweeper sweeper = worker.GetComponent<AshSweeper>();

                if (sweeper == null)
                {
                    continue;
                }

                EmberGatherer gatherer = worker.GetComponent<EmberGatherer>();

                if (gatherer != null)
                {
                    gatherer.Cancel();
                    mineAssignments.Remove(gatherer);
                }

                sweeper.StartSweeping(area);
                sweepers++;
            }
        }
    }

    /// <summary>A few Ashlings mine ember shards while embers are low (spare sweepers only).</summary>
    private void HandleEmberMining()
    {
        var shards = EmberShard.All;

        if (shards.Count == 0 || Embers >= enoughEmbers || mineAssignments.Count >= emberMiners)
        {
            return;
        }

        Building[] allBuildings = FindObjectsByType<Building>();
        int sweepers = CountSweepers();

        for (int i = 0; i < workers.Count && mineAssignments.Count < emberMiners; i++)
        {
            Unit worker = workers[i];

            if (IsFeeding(worker) || IsFleeing(worker))
            {
                continue;
            }

            bool idle = IsIdle(worker);
            AshSweeper sweeper = worker.GetComponent<AshSweeper>();
            bool spareSweeper = sweeper != null && sweeper.IsSweeping && !sweeper.IsReturning && sweepers > minAshSweepers;

            if (!idle && !spareSweeper)
            {
                continue;
            }

            EmberGatherer gatherer = worker.GetComponent<EmberGatherer>();

            if (gatherer == null || gatherer.IsGathering)
            {
                continue;
            }

            EmberShard best = null;
            float bestDistance = float.MaxValue;

            for (int s = 0; s < shards.Count; s++)
            {
                EmberShard shard = shards[s];

                // Shards guarded by hollows wait until the camp is cleared (Ashlings would only die there).
                if (shard == null || shard.IsDepleted || CountMinersOn(shard) >= maxWorkersPerShard
                    || HollowCamp.AnyNear(shard.transform.position, 8f))
                {
                    continue;
                }

                if (maxShardDistance > 0f && DistanceToNearestOwnBuilding(shard.transform.position) > maxShardDistance)
                {
                    continue;
                }

                Vector3 shardPosition = shard.transform.position;

                if (NearEnemyBuilding(shardPosition, allBuildings, 8f) || IsDangerous(shardPosition)
                    || !IsOnOurSide(shardPosition) || NearEnemySoldier(shardPosition, 10f))
                {
                    continue;
                }

                float distance = Vector2.Distance(worker.transform.position, shard.transform.position);

                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = shard;
                }
            }

            if (best == null)
            {
                return;
            }

            if (spareSweeper)
            {
                sweeper.Cancel();
                sweepers--;
            }

            gatherer.StartGather(best);
            mineAssignments[gatherer] = best;
            Log("Sending an Ashling to mine an ember shard.");
        }
    }

    private int CountMinersOn(EmberShard shard)
    {
        int count = 0;

        foreach (var pair in mineAssignments)
        {
            if (pair.Value == shard)
            {
                count++;
            }
        }

        return count;
    }

    private void HandleIdleSweeping()
    {
        if (AshField.Instance == null)
        {
            return;
        }

        Vector3 area = AshAreaCenter();

        for (int i = 0; i < workers.Count; i++)
        {
            if (!IsIdle(workers[i]))
            {
                continue;
            }

            AshSweeper sweeper = workers[i].GetComponent<AshSweeper>();

            if (sweeper != null)
            {
                sweeper.StartSweeping(area);
            }
        }
    }

    private void RedirectDrySweepers()
    {
        Vector3 area = AshAreaCenter();

        for (int i = 0; i < workers.Count; i++)
        {
            AshSweeper sweeper = workers[i] != null ? workers[i].GetComponent<AshSweeper>() : null;

            if (sweeper != null && sweeper.IsWaitingForAsh)
            {
                sweeper.StartSweeping(area);
            }
        }
    }

    private Vector3 AshAreaCenter()
    {
        if (Time.time < nextAshAreaUpdate && hasAshArea)
        {
            return cachedAshArea;
        }

        nextAshAreaUpdate = Time.time + 6f;
        cachedAshArea = FindRichestAshArea();
        hasAshArea = true;

        // Ash closer to home (e.g. after an ashfall): the sweepers far out come over.
        AshSweeper.MoveToCloserArea(workers, cachedAshArea, mainHeart.transform.position);
        return cachedAshArea;
    }

    /// <summary>
    /// Where to sweep: the most ash near our buildings (corpses count too, Ashlings turn them into ash),
    /// not too far from a heart to drop it off, and away from enemy buildings.
    /// </summary>
    private Vector3 FindRichestAshArea()
    {
        Vector3 basePosition = mainHeart.transform.position;
        MapGrid map = MapGrid.Instance;
        AshField field = AshField.Instance;

        if (map == null || field == null)
        {
            return basePosition;
        }

        Building[] allBuildings = FindObjectsByType<Building>();
        Vector3 best = basePosition;
        float bestScore = float.MinValue;
        const float areaRadius = 5f;
        const float margin = 2f;
        const float ashPerCorpse = 12f;

        for (int b = 0; b < ownBuildings.Count; b++)
        {
            Building anchor = ownBuildings[b];

            if (anchor == null || !anchor.IsConstructed)
            {
                continue;
            }

            for (int ring = 0; ring <= 3; ring++)
            {
                int steps = ring == 0 ? 1 : 8;

                for (int step = 0; step < steps; step++)
                {
                    float angle = step * Mathf.PI * 2f / steps;
                    Vector3 point = anchor.transform.position + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * (ring * 5f);
                    point.x = Mathf.Clamp(point.x, map.BoundsMin.x + margin, map.BoundsMax.x - margin);
                    point.y = Mathf.Clamp(point.y, map.BoundsMin.y + margin, map.BoundsMax.y - margin);

                    // Away from enemy buildings (their army defends them) and from where Ashlings died.
                    if (NearEnemyBuilding(point, allBuildings, 14f) || IsDangerous(point)
                        || !IsOnOurSide(point) || NearEnemySoldier(point, 10f) || HollowCamp.AnyNear(point, 12f))
                    {
                        continue;
                    }

                    AshDepot depot = AshDepot.FindNearest(team, point);
                    float walk = depot != null ? Vector2.Distance(point, depot.transform.position) : 30f;
                    float ash = field.TotalAshInArea(point, areaRadius) + Corpse.CountNear(point, areaRadius) * ashPerCorpse;
                    float score = ash - walk * 2f;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = point;
                    }
                }
            }
        }

        // The ash basins further out: worth the walk when they are rich (and no hollows guard them).
        for (int i = 0; i < field.BasinCenters.Count; i++)
        {
            Vector3 point = field.BasinCenters[i];

            if (NearEnemyBuilding(point, allBuildings, 14f) || IsDangerous(point) || !IsOnOurSide(point)
                || NearEnemySoldier(point, 10f) || HollowCamp.AnyNear(point, 12f))
            {
                continue;
            }

            AshDepot depot = AshDepot.FindNearest(team, point);
            float walk = depot != null ? Vector2.Distance(point, depot.transform.position) : 30f;
            float score = field.TotalAshInArea(point, areaRadius) + Corpse.CountNear(point, areaRadius) * ashPerCorpse - walk * 2f;

            if (score > bestScore)
            {
                bestScore = score;
                best = point;
            }
        }

        return best;
    }

    // ---------- Placement ----------

    private bool TryFindSpotNear(Vector3 center, float minDistance, float maxDistance, out Vector2Int bestCell)
    {
        bestCell = default;
        MapGrid map = MapGrid.Instance;

        if (map == null)
        {
            return false;
        }

        float bestDistance = float.MaxValue;
        bool found = false;

        for (int attempt = 0; attempt < 30; attempt++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float distance = Random.Range(minDistance, maxDistance);
            Vector3 point = center + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * distance;
            Vector2Int cell = map.WorldToCell(point);

            if (!IsValidSpot(cell))
            {
                continue;
            }

            float fromCenter = Vector2.Distance(map.CellToWorldCenter(cell), center);

            if (fromCenter < bestDistance)
            {
                bestDistance = fromCenter;
                bestCell = cell;
                found = true;
            }
        }

        return found;
    }

    /// <summary>
    /// Free, walkable and inside the map, with room for the biggest form (3x3) plus a free ring around it,
    /// so whatever the seed becomes fits and doesn't wall in the base.
    /// </summary>
    private bool IsValidSpot(Vector2Int centerCell)
    {
        MapGrid map = MapGrid.Instance;

        if (map == null)
        {
            return false;
        }

        // Never next to a hollow camp: the hollows would tear it down.
        if (HollowCamp.AnyNear(map.CellToWorldCenter(centerCell), 12f))
        {
            return false;
        }

        const int edgeMargin = 3;
        List<Vector2Int> cells = BuildOrder.FootprintCells(centerCell, new Vector2Int(5, 5));

        for (int i = 0; i < cells.Count; i++)
        {
            Vector2Int cellPos = cells[i];

            if (cellPos.x < edgeMargin || cellPos.y < edgeMargin
                || cellPos.x >= map.Width - edgeMargin || cellPos.y >= map.Height - edgeMargin)
            {
                return false;
            }

            GridCell cell = map.GetCell(cellPos);

            if (cell == null || cell.Occupied || !cell.Walkable || BuildOrder.IsCellPending(cellPos) || !BuildRules.Allows(team, cellPos))
            {
                return false;
            }
        }

        return true;
    }

    // ---------- Helpers ----------

    private Vector3 enemyHome;
    private bool hasEnemyHome;

    /// <summary>The enemy's start location (the one furthest from our main heart).</summary>
    private bool TryGetEnemyHome(out Vector3 home)
    {
        if (!hasEnemyHome && mainHeart != null)
        {
            float best = 0f;

            foreach (StartLocation location in FindObjectsByType<StartLocation>())
            {
                float distance = location != null ? Vector2.Distance(location.transform.position, mainHeart.transform.position) : 0f;

                if (distance > best)
                {
                    best = distance;
                    enemyHome = location.transform.position;
                    hasEnemyHome = true;
                }
            }
        }

        home = enemyHome;
        return hasEnemyHome;
    }

    /// <summary>Clearly on our half of the map: closer to one of our hearts than to the enemy's base.</summary>
    private bool IsOnOurSide(Vector3 point)
    {
        if (!TryGetEnemyHome(out Vector3 home))
        {
            return true;
        }

        return DistanceToNearestHeart(point) + 4f < Vector2.Distance(point, home);
    }

    /// <summary>Is an enemy soldier standing near this point right now (e.g. the enemy army at its rally point)?</summary>
    private bool NearEnemySoldier(Vector3 point, float radius)
    {
        var healths = Health.All;

        for (int i = 0; i < healths.Count; i++)
        {
            Health candidate = healths[i];

            if (IsEnemySoldier(candidate) && Vector2.Distance(candidate.transform.position, point) <= radius)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsEnemy(Component other)
    {
        TeamId otherTeam = Team.Of(other);
        return otherTeam != team && otherTeam != TeamId.Neutral;
    }

    private bool NearEnemyBuilding(Vector3 point, Building[] allBuildings, float radius)
    {
        for (int i = 0; i < allBuildings.Length; i++)
        {
            Building building = allBuildings[i];

            if (building == null)
            {
                continue;
            }

            TeamId owner = Team.Of(building);

            if (owner != team && owner != TeamId.Neutral && Vector2.Distance(point, building.transform.position) < radius)
            {
                return true;
            }
        }

        return false;
    }

    private Building NearestHeart(Vector3 position)
    {
        Building best = null;
        float bestDistance = float.MaxValue;

        for (int i = 0; i < hearts.Count; i++)
        {
            float distance = Vector2.Distance(position, hearts[i].transform.position);

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = hearts[i];
            }
        }

        return best;
    }

    private float DistanceToNearestHeart(Vector3 position)
    {
        Building heart = NearestHeart(position);
        return heart != null ? Vector2.Distance(position, heart.transform.position) : float.MaxValue;
    }

    private float DistanceToNearestOwnBuilding(Vector3 position)
    {
        float best = float.MaxValue;

        for (int i = 0; i < ownBuildings.Count; i++)
        {
            if (ownBuildings[i] != null)
            {
                best = Mathf.Min(best, Vector2.Distance(position, ownBuildings[i].transform.position));
            }
        }

        return best;
    }

    private int CountOwnBuildings(string buildingName)
    {
        int count = 0;

        for (int i = 0; i < ownBuildings.Count; i++)
        {
            if (ownBuildings[i] != null && ownBuildings[i].IsConstructed && SameName(ownBuildings[i].BuildingName, buildingName))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Forms still rising from a burst seed.</summary>
    private int CountRising(string buildingName)
    {
        int count = 0;

        for (int i = 0; i < ownBuildings.Count; i++)
        {
            Building building = ownBuildings[i];

            if (building != null && !building.IsConstructed && building.GetComponent<CinderSeed>() == null
                && SameName(building.BuildingName, buildingName))
            {
                count++;
            }
        }

        return count;
    }

    private static int AshCost(IReadOnlyList<ResourceAmount> cost)
    {
        int total = 0;

        for (int i = 0; i < cost.Count; i++)
        {
            if (cost[i].Type == ResourceType.Ash)
            {
                total += cost[i].Amount;
            }
        }

        return total;
    }

    private static bool SameName(string a, string b)
    {
        string Normalize(string value) => string.IsNullOrEmpty(value) ? string.Empty : value.Replace(" ", string.Empty).ToLowerInvariant();
        return Normalize(a) == Normalize(b);
    }

    private void SetStatus(string status)
    {
        debugStatus = status;
    }

    private void Log(string message)
    {
        if (logDecisions)
        {
            Debug.Log($"[Ashborn AI] {message}");
        }
    }
}