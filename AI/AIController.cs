using System.Collections.Generic;
using UnityEngine;

/// <summary>AI difficulty. Each one plays its own strategy; none of them gets free resources.</summary>
public enum AIDifficulty
{
    Easy,
    Normal,
    Hard
}

/// <summary>
/// Computer opponent. Plays by the same rules as the player:
/// same costs, same resources, buildings only inside light.
/// Economy: trains Lamplighters, sweeps ash, mines ember shards, builds and refuels beacons, builds Barracks.
/// Army: trains Lantern Captains and soldiers, gathers, attacks, retreats and defends.
/// Protection: workers threatened by enemies run into the nearest friendly light (and go back to work afterwards);
/// the army also defends workers, not only buildings; a small home guard stays behind during attacks.
/// Upgrades (Normal, Hard): builds a Sunforge and researches the upgrades that help its army most.
/// Difficulty:
/// - Easy (Turtle): slow expansion, big reserve, mines only near home, late small attacks.
/// - Normal (Balanced): steady economy, nearby ember falls, mid-game attacks with mixed armies.
/// - Hard (Aggressor): fast economy, races for every ember fall, early attacks,
///   raids your beacons and workers, and adapts its army to yours.
/// Put this on an empty "EnemyAI" object in the scene.
/// </summary>
public class AIController : FactionAI
{
    [Header("Team")]
    [SerializeField] private TeamId team = TeamId.Enemy;

    [Header("Difficulty")]
    [SerializeField] private AIDifficulty difficulty = AIDifficulty.Normal;

    [Tooltip("Ticked = the difficulty sets all the numbers below when the match starts. Untick to use your own values.")]
    [SerializeField] private bool useDifficultyPreset = true;

    [Tooltip("Ticked = use the difficulty chosen in the main menu (if one was chosen). Untick to always use the difficulty set here.")]
    [SerializeField] private bool useMenuDifficulty = true;

    [Header("Buildings")]
    [Tooltip("Optional. If empty, the AI finds its building named 'Main Building Name'.")]
    [SerializeField] private UnitProducer mainBuilding;

    [SerializeField] private string mainBuildingName = "Great Lantern";
    [SerializeField] private Building beaconPrefab;
    [SerializeField] private Building barracksPrefab;

    [Tooltip("The Sunforge prefab (building with an UpgradeResearcher). Leave empty to never research upgrades.")]
    [SerializeField] private Building sunforgePrefab;

    [Tooltip("Display Name of the worker in the main building's Unit Producer list.")]
    [SerializeField] private string workerUnitName = "Lamplighter";

    [Header("Economy")]
    [SerializeField] private int targetWorkers = 6;

    [Tooltip("At most this many workers mine the same shard.")]
    [SerializeField] private int maxWorkersPerShard = 2;

    [Tooltip("Only mine shards this close to one of the AI's buildings. 0 = any distance.")]
    [SerializeField] private float maxShardDistance = 22f;

    [Tooltip("Workers that always stay on ash duty (spare sweepers may go mine ember shards).")]
    [SerializeField] private int minAshSweepers = 2;


    [Tooltip("Beacons below this fuel ratio (0-1) get refueled.")]
    [Range(0f, 1f)]
    [SerializeField] private float refuelBelowRatio = 0.4f;

    [Tooltip("Don't start refueling with fewer embers than this.")]
    [SerializeField] private int minEmbersToRefuel = 20;

    [Header("Expansion")]
    [SerializeField] private int maxBeacons = 6;
    [SerializeField] private float firstBeaconDelay = 20f;
    [SerializeField] private float beaconInterval = 45f;

    [Tooltip("Embers kept in reserve when building beacons, so there is money left for units.")]
    [SerializeField] private int emberReserve = 50;

    [Header("Barracks")]
    [SerializeField] private int workersBeforeBarracks = 4;
    [SerializeField] private int maxBarracks = 1;

    [Tooltip("How far from the main building the Barracks may be placed.")]
    [SerializeField] private Vector2 barracksDistance = new Vector2(4f, 7f);

    [Header("Kingdom Buildings")]
    [Tooltip("Lantern Watchtower prefab. Empty = no watchtowers.")]
    [SerializeField] private Building watchtowerPrefab;

    [Tooltip("Hearth Chapel prefab. Empty = no chapel.")]
    [SerializeField] private Building chapelPrefab;

    [Tooltip("Ember Vault prefab. Empty = no vaults.")]
    [SerializeField] private Building vaultPrefab;

    [SerializeField] private int maxWatchtowers = 2;

    [Tooltip("No watchtowers before this many seconds into the match.")]
    [SerializeField] private float watchtowersAfterSeconds = 150f;

    [Tooltip("No Hearth Chapel before this many seconds into the match.")]
    [SerializeField] private float chapelAfterSeconds = 200f;

    [SerializeField] private int maxVaults = 3;

    [Tooltip("Build a Vault when the ember storage is this full (0-1).")]
    [Range(0f, 1f)]
    [SerializeField] private float vaultWhenStorageFull = 0.8f;

    [Header("Repairs")]
    [Tooltip("Send a worker to repair finished buildings below this health (0.7 = 70%).")]
    [SerializeField] private float repairBelowHealth = 0.7f;

    [Tooltip("Keep at least this much ash; don't repair below it.")]
    [SerializeField] private int minAshToRepair = 20;

    [Header("Upgrades")]
    [Tooltip("Build a Sunforge and research upgrades.")]
    [SerializeField] private bool useUpgrades = true;

    [Tooltip("No Sunforge before this many seconds into the match.")]
    [SerializeField] private float sunforgeAfterSeconds = 300f;

    [Header("Army")]
    [Tooltip("Display Names in the Unit Producer lists (capital letters and spaces don't matter).")]
    [SerializeField] private string captainUnitName = "Lantern Captain";
    [SerializeField] private string wardenUnitName = "Warden";
    [SerializeField] private string crossbowmanUnitName = "Crossbowman";
    [SerializeField] private string sunlancerUnitName = "Sunlancer";

    [Tooltip("Part of the army that should be Crossbowmen.")]
    [Range(0f, 1f)]
    [SerializeField] private float crossbowmanShare = 0.4f;

    [Tooltip("Part of the army that should be Sunlancers (camel cavalry). The rest are Wardens.")]
    [Range(0f, 1f)]
    [SerializeField] private float sunlancerShare = 0.2f;

    [Tooltip("Change the army mix to counter the enemy's army.")]
    [SerializeField] private bool adaptToEnemyArmy = false;

    [SerializeField] private int maxCaptains = 2;

    [Tooltip("The AI starts building its army once it has this many workers.")]
    [SerializeField] private int workersBeforeArmy = 4;

    [Tooltip("Soldiers waiting in each Barracks queue at most.")]
    [SerializeField] private int maxSoldiersInQueue = 2;

    [Tooltip("Seconds the AI saves up for the soldier type it needs most before training a cheaper one instead.")]
    [SerializeField] private float maxSaveUpSeconds = 15f;

    [Header("Attacking")]
    [Tooltip("Army size (soldiers and captains) needed for the first attack.")]
    [SerializeField] private int attackArmySize = 8;

    [Tooltip("Each following attack waits for this many more units.")]
    [SerializeField] private int attackSizeGrowth = 2;

    [SerializeField] private int maxAttackArmySize = 16;

    [Tooltip("No attack before this many seconds into the match.")]
    [SerializeField] private float earliestFirstAttack = 180f;

    [Tooltip("Seconds to wait after a failed attack before the next one.")]
    [SerializeField] private float timeBetweenAttacks = 45f;

    [Tooltip("Retreat when the attacking army shrinks below this part of its starting size.")]
    [Range(0f, 1f)]
    [SerializeField] private float retreatBelowRatio = 0.3f;

    [Tooltip("How far in front of the main building (toward the map center) the army gathers.")]
    [SerializeField] private float rallyDistance = 5f;

    [Tooltip("Enemy units this close to any AI building trigger a defense.")]
    [SerializeField] private float defendRadius = 10f;

    [Tooltip("Seconds between re-sending idle army units to their goal.")]
    [SerializeField] private float reorderInterval = 4f;

    [Header("Protection")]
    [Tooltip("Workers flee into light when a visible enemy soldier comes this close.")]
    [SerializeField] private float workerFleeRadius = 5f;

    [Tooltip("Seconds a worker stays in the light after fleeing before going back to work.")]
    [SerializeField] private float fleeDuration = 8f;

    [Tooltip("Enemy soldiers this close to one of our workers count as an attack the army answers.")]
    [SerializeField] private float workerDefendRadius = 6f;

    [Tooltip("Soldiers that stay home to defend while the army attacks.")]
    [SerializeField] private int homeGuardSize = 2;

    [Header("Raiding")]
    [Tooltip("Send small groups to hit enemy beacons and workers.")]
    [SerializeField] private bool raidEnabled = false;

    [SerializeField] private int raidSize = 3;

    [Tooltip("Seconds between the end of one raid and the start of the next.")]
    [SerializeField] private float raidInterval = 50f;

    [Tooltip("How long a raid lasts before the raiders come home.")]
    [SerializeField] private float raidDuration = 40f;

    [Header("Militia")]
    [Tooltip("Enemies this close to one of our buildings count as an attack on the base: workers take up arms.")]
    [SerializeField] private float militiaTriggerRadius = 8f;

    [Tooltip("Workers within this distance of the attack join the fight.")]
    [SerializeField] private float militiaRadius = 18f;

    [Header("Thinking")]
    [Tooltip("Seconds between AI decisions. Lower = reacts faster.")]
    [SerializeField] private float thinkInterval = 1f;

    [Header("Debug")]
    [SerializeField] private bool logDecisions = true;

    [Tooltip("Read only: the AI's current embers, updated while playing.")]
    [SerializeField] private int debugEmbers;

    [Tooltip("Read only: the AI's current ash.")]
    [SerializeField] private int debugAsh;

    [Tooltip("Read only: how many workers the AI has right now.")]
    [SerializeField] private int debugWorkers;

    [Tooltip("Read only: how many workers are sweeping ash.")]
    [SerializeField] private int debugSweepers;

    [Tooltip("Read only: what the AI's main building is doing, or why it can't train.")]
    [SerializeField] private string debugTrainingStatus;

    [Tooltip("Read only: what the AI is researching.")]
    [SerializeField] private string debugResearch;

    [Tooltip("Read only: why the upgrade building is (not yet) being built.")]
    [SerializeField] private string debugUpgradeBuilding;

    private float upgradeSavingSince = -1f;

    [Tooltip("Read only: what the army is doing.")]
    [SerializeField] private ArmyState debugArmyState;

    [Tooltip("Read only: army size right now / size needed for the next attack.")]
    [SerializeField] private string debugArmySize;

    [Tooltip("Read only: when the next attack is allowed.")]
    [SerializeField] private string debugNextAttack;

    [Tooltip("Read only: what the raiders are doing.")]
    [SerializeField] private string debugRaid;

    private enum ArmyState
    {
        Gathering,
        Attacking,
        Defending
    }

    private readonly List<Unit> workers = new List<Unit>();
    private readonly List<Unit> army = new List<Unit>();
    private readonly List<Unit> raiders = new List<Unit>();
    private readonly List<Building> ownBuildings = new List<Building>();
    private readonly List<UnitProducer> barracksProducers = new List<UnitProducer>();
    private readonly List<UpgradeResearcher> researchers = new List<UpgradeResearcher>();
    private readonly List<BeaconFuel> beacons = new List<BeaconFuel>();
    private readonly List<BuildOrder> myOrders = new List<BuildOrder>();
    private readonly Dictionary<EmberGatherer, EmberShard> gatherAssignments = new Dictionary<EmberGatherer, EmberShard>();
    private readonly Dictionary<BeaconFuel, Refueler> refuelAssignments = new Dictionary<BeaconFuel, Refueler>();
    private readonly Dictionary<Unit, float> fleeingUntil = new Dictionary<Unit, float>();
    private readonly HashSet<Unit> homeGuards = new HashSet<Unit>();
    private static readonly List<Health> nearbyEnemies = new List<Health>();

    private ArmyState armyState = ArmyState.Gathering;
    private int currentAttackSize;
    private int armySizeAtLaunch;
    private Vector3 attackTarget;
    private float reorderTimer;
    private float nextAttackTime;
    private float soldierWaitStart = -1f;

    private Health raidTarget;
    private float raidEndTime;
    private float nextRaidTime;

    private float thinkTimer;
    private float elapsed;
    private float nextBeaconTime;

    public AIDifficulty Difficulty => difficulty;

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
        ResetTimers();

        if (mainBuilding == null)
        {
            mainBuilding = FindMainBuilding();
        }

        Log($"Difficulty: {difficulty}.");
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

    /// <summary>Sets which team this AI plays (call right after spawning it, before its Start runs).</summary>
    public override TeamId AITeam => team;

    public override string StatusReport =>
        $"Upgrade building: {debugUpgradeBuilding ?? "-"} | Research: {debugResearch ?? "-"}";

    public override void SetTeam(TeamId newTeam)
    {
        team = newTeam;
    }

    /// <summary>Changes the difficulty (e.g. from a menu before the match starts).</summary>
    public void SetDifficulty(AIDifficulty newDifficulty)
    {
        difficulty = newDifficulty;

        if (useDifficultyPreset)
        {
            ApplyDifficultyPreset();
        }

        ResetTimers();
    }

    /// <summary>Bigger maps: workers may go further for ember shards (the falls are spread wider).</summary>
    private void ScaleToMapSize()
    {
        MapGrid map = MapGrid.Instance;

        if (map != null && maxShardDistance > 0f)
        {
            maxShardDistance *= Mathf.Sqrt(map.SizeFactor);
        }
    }

    private void ResetTimers()
    {
        nextBeaconTime = firstBeaconDelay;
        currentAttackSize = attackArmySize;
        nextAttackTime = earliestFirstAttack;
        nextRaidTime = earliestFirstAttack * 0.5f;
    }

    /// <summary>Sets all the numbers for the chosen difficulty's strategy.</summary>
    private void ApplyDifficultyPreset()
    {
        switch (difficulty)
        {
            case AIDifficulty.Easy:
                // Turtle: slow, careful, stays home, attacks late with small waves.
                targetWorkers = 5;
                maxWorkersPerShard = 2;
                maxShardDistance = 12f;
                minAshSweepers = 2;
                maxBeacons = 4;
                firstBeaconDelay = 40f;
                beaconInterval = 75f;
                emberReserve = 100;
                workersBeforeBarracks = 5;
                maxBarracks = 1;
                crossbowmanShare = 0.3f;
                sunlancerShare = 0.1f;
                adaptToEnemyArmy = false;
                maxCaptains = 1;
                workersBeforeArmy = 5;
                maxSoldiersInQueue = 1;
                attackArmySize = 5;
                attackSizeGrowth = 1;
                maxAttackArmySize = 8;
                earliestFirstAttack = 360f;
                timeBetweenAttacks = 120f;
                retreatBelowRatio = 0.5f;
                raidEnabled = false;
                useUpgrades = false;
                maxWatchtowers = 3;
                watchtowersAfterSeconds = 120f;
                chapelAfterSeconds = 240f;
                maxVaults = 2;
                thinkInterval = 1.5f;
                break;

            case AIDifficulty.Normal:
                // Balanced: steady economy, nearby ember falls, mid-game attacks.
                targetWorkers = 6;
                maxWorkersPerShard = 2;
                maxShardDistance = 22f;
                minAshSweepers = 3;
                maxBeacons = 6;
                firstBeaconDelay = 20f;
                beaconInterval = 45f;
                emberReserve = 50;
                workersBeforeBarracks = 4;
                maxBarracks = 1;
                crossbowmanShare = 0.35f;
                sunlancerShare = 0.2f;
                adaptToEnemyArmy = false;
                maxCaptains = 2;
                workersBeforeArmy = 4;
                maxSoldiersInQueue = 2;
                attackArmySize = 8;
                attackSizeGrowth = 2;
                maxAttackArmySize = 16;
                earliestFirstAttack = 240f;
                timeBetweenAttacks = 45f;
                retreatBelowRatio = 0.3f;
                raidEnabled = false;
                useUpgrades = true;
                sunforgeAfterSeconds = 180f;
                maxWatchtowers = 2;
                watchtowersAfterSeconds = 150f;
                chapelAfterSeconds = 200f;
                maxVaults = 3;
                thinkInterval = 1f;
                break;

            case AIDifficulty.Hard:
                // Aggressor: fast economy, every ember fall, early pressure, raids, counters.
                targetWorkers = 8;
                maxWorkersPerShard = 3;
                maxShardDistance = 0f;
                minAshSweepers = 4;
                maxBeacons = 8;
                firstBeaconDelay = 15f;
                beaconInterval = 30f;
                emberReserve = 25;
                workersBeforeBarracks = 3;
                maxBarracks = 2;
                crossbowmanShare = 0.35f;
                sunlancerShare = 0.3f;
                adaptToEnemyArmy = true;
                maxCaptains = 3;
                workersBeforeArmy = 3;
                maxSoldiersInQueue = 3;
                attackArmySize = 6;
                attackSizeGrowth = 3;
                maxAttackArmySize = 20;
                earliestFirstAttack = 180f;
                timeBetweenAttacks = 20f;
                retreatBelowRatio = 0.25f;
                raidEnabled = true;
                raidSize = 3;
                raidInterval = 50f;
                raidDuration = 40f;
                useUpgrades = true;
                sunforgeAfterSeconds = 120f;
                maxWatchtowers = 1;
                watchtowersAfterSeconds = 240f;
                chapelAfterSeconds = 150f;
                maxVaults = 3;
                thinkInterval = 0.5f;
                break;
        }
    }

    /// <summary>Below this many workers the AI spends only on new workers (rebuilding after a raid).</summary>
    private const int RebuildBelowWorkers = 3;

    private void Think()
    {
        if (mainBuilding == null)
        {
            mainBuilding = FindMainBuilding();

            if (mainBuilding == null)
            {
                // Without its main building the AI can't train anything: say why instead of silently idling.
                SetTrainingStatus($"No '{mainBuildingName}' of team {team} found. Check the Start Location's Team and the faction's Main Building.", true);
                LogBuildingsOnce();
                return;
            }
        }

        RefreshLists();

        debugEmbers = Embers;
        debugAsh = Ash;
        debugWorkers = workers.Count;

        // Almost no workers left (raided, a lost battle): rebuild the economy first. Every bit of ash and
        // embers goes to new Lamplighters until there are enough again, instead of being spent elsewhere.
        bool rebuilding = workers.Count < RebuildBelowWorkers;

        // Captains share the main building's queue with workers, so they go first once the economy is running.
        if (!rebuilding && workers.Count >= workersBeforeArmy)
        {
            TrainCaptains();
        }

        TrainWorkers();
        HandleWorkerSafety();
        HandleMilitia();
        HandleRepairs();
        HandleMining();
        RedirectDrySweepers();
        HandleAsh();

        // Enemy soldiers at the base: soldiers are trained even while the economy is small or rebuilding,
        // otherwise raiders keep killing every new Lamplighter and the Kingdom never gets an army.
        bool baseAttacked = FindBaseThreat() != null;

        if (rebuilding)
        {
            SetTrainingStatus($"Rebuilding the economy ({workers.Count} workers): only Lamplighters until there are {RebuildBelowWorkers}.", false);

            // Dark beacons are the Kingdom's death: keep them burning while rebuilding.
            HandleRefueling();

            if (baseAttacked)
            {
                TrainSoldiers(true);
            }
        }
        else
        {
            HandleRefueling();
            HandleBarracks();
            HandleSunforge();
            HandleBeacons();
            HandleVaults();
            HandleChapel();
            HandleWatchtowers();
            HandleResearch();

            if (workers.Count >= workersBeforeArmy || baseAttacked)
            {
                TrainSoldiers(baseAttacked);
            }
        }

        HandleRaid();
        HandleArmy();
        UpdateDebugInfo();
    }

    // ---------- Gathering information ----------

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
                // Soldiers and captains (workers can fight too, but they are not part of the army).
                army.Add(unit);
            }
        }

        // Raiders are handled separately from the main army.
        raiders.RemoveAll(unit => unit == null || !unit.isActiveAndEnabled);
        army.RemoveAll(unit => raiders.Contains(unit));

        // Our buildings, and the finished Barracks that can train soldiers.
        ownBuildings.Clear();
        barracksProducers.Clear();
        researchers.Clear();
        Building[] allBuildings = FindObjectsByType<Building>();

        for (int i = 0; i < allBuildings.Length; i++)
        {
            Building building = allBuildings[i];

            if (building == null || Team.Of(building) != team)
            {
                continue;
            }

            ownBuildings.Add(building);

            UpgradeResearcher researcher = building.GetComponent<UpgradeResearcher>();

            if (researcher != null && researcher.IsReady)
            {
                researchers.Add(researcher);
            }

            if (barracksPrefab != null && building.BuildingName == barracksPrefab.BuildingName)
            {
                UnitProducer producer = building.GetComponent<UnitProducer>();

                if (producer != null && producer.IsReady)
                {
                    barracksProducers.Add(producer);
                }
            }
        }

        beacons.Clear();
        BeaconFuel[] allBeacons = FindObjectsByType<BeaconFuel>();

        for (int i = 0; i < allBeacons.Length; i++)
        {
            if (allBeacons[i] != null && allBeacons[i].isActiveAndEnabled && Team.Of(allBeacons[i]) == team)
            {
                beacons.Add(allBeacons[i]);
            }
        }

        // Forget finished or cancelled build orders.
        myOrders.RemoveAll(order => order.IsCancelled || order.SiteCreated);

        // Forget workers that stopped mining or refueling.
        var stale = new List<EmberGatherer>();

        foreach (var pair in gatherAssignments)
        {
            if (pair.Key == null || !pair.Key.IsGathering || pair.Value == null)
            {
                stale.Add(pair.Key);
            }
        }

        foreach (EmberGatherer gatherer in stale)
        {
            gatherAssignments.Remove(gatherer);
        }

        var staleBeacons = new List<BeaconFuel>();

        foreach (var pair in refuelAssignments)
        {
            if (pair.Key == null || pair.Value == null || !pair.Value.IsRefueling)
            {
                staleBeacons.Add(pair.Key);
            }
        }

        foreach (BeaconFuel beacon in staleBeacons)
        {
            refuelAssignments.Remove(beacon);
        }
    }

    private int Embers => Resources != null ? Resources.Get(ResourceType.Embers) : 0;

    private int Ash => Resources != null ? Resources.Get(ResourceType.Ash) : 0;

    private ResourceManager Resources => ResourceManager.For(team);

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
        Refueler refueler = worker.GetComponent<Refueler>();
        EmberGatherer gatherer = worker.GetComponent<EmberGatherer>();
        Attacker attacker = worker.GetComponent<Attacker>();
        Repairer repairer = worker.GetComponent<Repairer>();

        return !worker.IsMoving
            && (repairer == null || !repairer.IsRepairing)
            && (builder == null || !builder.IsBuilding)
            && (refueler == null || !refueler.IsRefueling)
            && (gatherer == null || !gatherer.IsGathering)
            && !IsSweeping(worker)
            && (attacker == null || attacker.Target == null);
    }

    private static bool IsSweeping(Unit worker)
    {
        AshSweeper sweeper = worker.GetComponent<AshSweeper>();
        return sweeper != null && sweeper.IsSweeping;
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

    /// <summary>Idle or mining workers can be pulled for other jobs; builders and refuelers are busy.</summary>
    private bool IsAvailable(Unit worker)
    {
        if (IsFleeing(worker))
        {
            return false;
        }

        Builder builder = worker.GetComponent<Builder>();
        Refueler refueler = worker.GetComponent<Refueler>();
        Repairer repairer = worker.GetComponent<Repairer>();

        return (builder == null || !builder.IsBuilding)
            && (refueler == null || !refueler.IsRefueling)
            && (repairer == null || !repairer.IsRepairing);
    }

    /// <summary>One worker per damaged building repairs it, while there is ash to spare.</summary>
    private void HandleRepairs()
    {
        if (Ash < minAshToRepair)
        {
            return;
        }

        for (int i = 0; i < ownBuildings.Count; i++)
        {
            Building building = ownBuildings[i];

            if (building == null || !building.IsConstructed)
            {
                continue;
            }

            Health health = building.GetComponent<Health>();

            if (health == null || health.IsDead || health.Ratio >= repairBelowHealth || Repairer.CountRepairing(health) > 0)
            {
                continue;
            }

            Unit worker = NearestAvailableWorker(building.transform.position);

            if (worker == null)
            {
                return;
            }

            Repairer repairer = worker.GetComponent<Repairer>();

            if (repairer == null || !repairer.CanRepair(health))
            {
                continue;
            }

            EmberGatherer gatherer = worker.GetComponent<EmberGatherer>();

            if (gatherer != null)
            {
                gatherer.Cancel();
            }

            AshSweeper sweeper = worker.GetComponent<AshSweeper>();

            if (sweeper != null)
            {
                sweeper.Cancel();
            }

            repairer.StartRepair(health);
            Log($"Repairing {building.BuildingName}.");
        }
    }

    private Unit NearestAvailableWorker(Vector3 position)
    {
        Unit best = null;
        float bestScore = float.MaxValue;

        for (int i = 0; i < workers.Count; i++)
        {
            Unit worker = workers[i];

            if (!IsAvailable(worker))
            {
                continue;
            }

            // Prefer idle workers over ones that are mining.
            float score = Vector2.Distance(worker.transform.position, position) + (IsIdle(worker) ? 0f : 5f);

            if (score < bestScore)
            {
                bestScore = score;
                best = worker;
            }
        }

        return best;
    }

    private float DistanceToNearestOwnBuilding(Vector3 position)
    {
        float best = float.MaxValue;

        for (int i = 0; i < ownBuildings.Count; i++)
        {
            if (ownBuildings[i] == null)
            {
                continue;
            }

            float distance = Vector2.Distance(position, ownBuildings[i].transform.position);

            if (distance < best)
            {
                best = distance;
            }
        }

        return best;
    }

    // ---------- Militia ----------

    /// <summary>
    /// When enemies attack the base (near our buildings), every worker nearby drops its job and fights:
    /// each one goes for the closest enemy around the attack. Workers performing a ritual or building keep at it.
    /// After the attack they're idle and get their jobs back automatically.
    /// </summary>
    private void HandleMilitia()
    {
        Health threat = FindBaseThreat();

        if (threat == null)
        {
            return;
        }

        Vector3 attackPoint = threat.transform.position;
        int called = 0;

        // Workers only take up arms against a small raid. Against a real army they'd just die
        // (and the Kingdom loses its whole economy), so they run to the Great Lantern instead.
        int raiders = CountEnemySoldiersNear(attackPoint, 8f);
        int defenders = CountOwnSoldiersNear(attackPoint, 10f);

        if (raiders > MaxRaidersForMilitia + defenders)
        {
            SendWorkersHome(attackPoint);
            return;
        }

        for (int i = 0; i < workers.Count; i++)
        {
            Unit worker = workers[i];

            if (worker == null || Vector2.Distance(worker.transform.position, attackPoint) > militiaRadius)
            {
                continue;
            }

            Builder builder = worker.GetComponent<Builder>();
            Attacker attacker = worker.GetComponent<Attacker>();

            if (attacker == null || (builder != null && builder.IsBuilding) || IsFleeing(worker))
            {
                continue;
            }

            // Already fighting someone near the attack.
            if (attacker.Target != null && Vector2.Distance(attacker.Target.transform.position, attackPoint) <= militiaRadius)
            {
                continue;
            }

            Health target = ClosestEnemyNear(worker.transform.position, attackPoint, 8f);

            if (target == null)
            {
                continue;
            }

            EmberGatherer gatherer = worker.GetComponent<EmberGatherer>();

            if (gatherer != null)
            {
                gatherer.Cancel();
            }

            AshSweeper sweeper = worker.GetComponent<AshSweeper>();

            if (sweeper != null)
            {
                sweeper.Cancel();
            }

            Refueler refueler = worker.GetComponent<Refueler>();

            if (refueler != null && refueler.IsRefueling)
            {
                refueler.Cancel();
            }

            Repairer repairer = worker.GetComponent<Repairer>();

            if (repairer != null && repairer.IsRepairing)
            {
                repairer.Cancel();
            }

            attacker.Attack(target);
            called++;
        }

        if (called > 0)
        {
            Log($"The base is attacked! {called} workers take up arms.");
        }
    }

    /// <summary>The closest enemy unit near any of our buildings (only attacks on the base, not on workers out in the field).</summary>
    /// <summary>Workers fight back only if there are at most this many enemy soldiers (plus one per own soldier there).</summary>
    private const int MaxRaidersForMilitia = 2;

    private int CountEnemySoldiersNear(Vector3 point, float radius)
    {
        int count = 0;
        var units = Unit.All;

        for (int i = 0; i < units.Count; i++)
        {
            Unit unit = units[i];

            if (unit == null || unit.GetComponent<Attacker>() == null || unit.GetComponent<Builder>() != null)
            {
                continue;
            }

            TeamId unitTeam = Team.Of(unit);

            if (unitTeam != team && unitTeam != TeamId.Neutral && Vector2.Distance(unit.transform.position, point) <= radius)
            {
                count++;
            }
        }

        return count;
    }

    private int CountOwnSoldiersNear(Vector3 point, float radius)
    {
        int count = 0;

        for (int i = 0; i < army.Count; i++)
        {
            if (army[i] != null && Vector2.Distance(army[i].transform.position, point) <= radius)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Workers near a big attack drop their work and run to the far side of the main building.</summary>
    private void SendWorkersHome(Vector3 attackPoint)
    {
        if (mainBuilding == null)
        {
            return;
        }

        Vector3 home = mainBuilding.transform.position;
        Vector2 away = (Vector2)(home - attackPoint);
        Vector3 safeSpot = home + (Vector3)(away.sqrMagnitude > 0.01f ? away.normalized * 3f : Vector2.zero);
        int sent = 0;

        for (int i = 0; i < workers.Count; i++)
        {
            Unit worker = workers[i];

            if (worker == null || IsFleeing(worker) || Vector2.Distance(worker.transform.position, attackPoint) > militiaRadius)
            {
                continue;
            }

            Builder builder = worker.GetComponent<Builder>();

            if (builder != null && builder.IsBuilding && Vector2.Distance(worker.transform.position, attackPoint) > 8f)
            {
                continue;
            }

            Flee(worker, safeSpot);
            sent++;
        }

        if (sent > 0)
        {
            Log($"A big attack at the base: {sent} workers run to the {mainBuildingName}.");
        }
    }

    private Health FindBaseThreat()
    {
        Health closest = null;
        float closestDistance = float.MaxValue;
        var healths = Health.All;

        for (int i = 0; i < healths.Count; i++)
        {
            Health candidate = healths[i];

            // Enemy soldiers only: enemy workers passing by (e.g. at a shard) don't call the militia.
            if (candidate == null || candidate.IsDead || candidate.GetComponent<Unit>() == null
                || candidate.GetComponent<Attacker>() == null || candidate.GetComponent<Builder>() != null)
            {
                continue;
            }

            TeamId candidateTeam = Team.Of(candidate);

            if (candidateTeam == team || candidateTeam == TeamId.Neutral)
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

    /// <summary>The enemy unit closest to 'from' within 'radius' of the attack point (that the workers can see).</summary>
    private Health ClosestEnemyNear(Vector3 from, Vector3 attackPoint, float radius)
    {
        Health best = null;
        float bestDistance = float.MaxValue;
        var healths = Health.All;

        for (int i = 0; i < healths.Count; i++)
        {
            Health candidate = healths[i];

            // Enemy soldiers only: enemy workers passing by (e.g. at a shard) don't call the militia.
            if (candidate == null || candidate.IsDead || candidate.GetComponent<Unit>() == null
                || candidate.GetComponent<Attacker>() == null || candidate.GetComponent<Builder>() != null)
            {
                continue;
            }

            TeamId candidateTeam = Team.Of(candidate);

            if (candidateTeam == team || candidateTeam == TeamId.Neutral)
            {
                continue;
            }

            if (Vector2.Distance(candidate.transform.position, attackPoint) > radius)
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

    // ---------- Protecting workers ----------

    /// <summary>
    /// Workers that see an enemy soldier close by drop their job and run into the nearest friendly light,
    /// where the Kingdom is strong (and Cult stealth fails). After a while they're free for work again.
    /// Builders finishing a building stay.
    /// </summary>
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

        LightGrid lightGrid = LightGrid.Instance;

        for (int i = 0; i < workers.Count; i++)
        {
            Unit worker = workers[i];

            if (worker == null || IsFleeing(worker))
            {
                continue;
            }

            Builder builder = worker.GetComponent<Builder>();

            if (builder != null && builder.IsBuilding)
            {
                continue;
            }

            // Already safe in light.
            if (lightGrid != null && lightGrid.IsLitAtWorld(worker.transform.position))
            {
                continue;
            }

            if (!SeesEnemySoldier(worker, workerFleeRadius))
            {
                continue;
            }

            if (!TryFindSafeLight(worker.transform.position, out Vector3 safeSpot))
            {
                continue;
            }

            Flee(worker, safeSpot);
            Log("A worker flees into the light.");
        }
    }

    /// <summary>The worker drops whatever it's doing and runs to the spot, then goes back to work later.</summary>
    private void Flee(Unit worker, Vector3 safeSpot)
    {
        EmberGatherer gatherer = worker.GetComponent<EmberGatherer>();

        if (gatherer != null)
        {
            gatherer.Cancel();
            gatherAssignments.Remove(gatherer);
        }

        AshSweeper sweeper = worker.GetComponent<AshSweeper>();

        if (sweeper != null)
        {
            sweeper.Cancel();
        }

        Refueler refueler = worker.GetComponent<Refueler>();

        if (refueler != null && refueler.IsRefueling)
        {
            refueler.Cancel();
        }

        Repairer repairer = worker.GetComponent<Repairer>();

        if (repairer != null && repairer.IsRepairing)
        {
            repairer.Cancel();
        }

        Attacker attacker = worker.GetComponent<Attacker>();

        if (attacker != null)
        {
            attacker.OnMoveCommand();
        }

        worker.MoveTo(safeSpot);
        fleeingUntil[worker] = elapsed + fleeDuration;
    }

    /// <summary>Is there an enemy soldier (with an Attacker) this unit can see within the radius?</summary>
    private bool SeesEnemySoldier(Unit unit, float radius)
    {
        SpatialIndex.QueryHealth(unit.transform.position, radius, nearbyEnemies);

        for (int i = 0; i < nearbyEnemies.Count; i++)
        {
            Health other = nearbyEnemies[i];

            if (other == null || other.IsDead || !IsEnemyTeam(other))
            {
                continue;
            }

            // Soldiers only (enemy workers aren't a danger), and only ones it can see.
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

    /// <summary>A point inside the nearest lit friendly building light (beacons, the Great Lantern).</summary>
    private bool TryFindSafeLight(Vector3 from, out Vector3 spot)
    {
        spot = default;
        float bestDistance = float.MaxValue;
        bool found = false;
        var lights = LightSource.Active;

        for (int i = 0; i < lights.Count; i++)
        {
            LightSource light = lights[i];

            if (light == null || !light.IsLit || Team.Of(light) != team || light.GetComponent<Unit>() != null)
            {
                continue;
            }

            float distance = Vector2.Distance(from, light.transform.position);

            if (distance < bestDistance)
            {
                bestDistance = distance;

                // Not into the building itself: just inside the light, on our side.
                Vector3 toward = from - light.transform.position;
                toward.z = 0f;
                float inside = Mathf.Min(light.Radius * 0.5f, Mathf.Max(1.5f, toward.magnitude));
                spot = light.transform.position + (toward.sqrMagnitude > 0.01f ? toward.normalized : Vector3.down) * inside;
                found = true;
            }
        }

        return found;
    }

    private bool IsEnemyTeam(Component other)
    {
        TeamId otherTeam = Team.Of(other);
        return otherTeam != team && otherTeam != TeamId.Neutral;
    }

    // ---------- Economy ----------

    private void TrainWorkers()
    {
        // Ash piling up: a couple more Lamplighters (they mine embers with the spare ash's help).
        int wantedWorkers = targetWorkers + (Ash >= 400 ? 2 : 0);

        if (workers.Count >= wantedWorkers)
        {
            SetTrainingStatus($"Enough workers ({workers.Count}/{targetWorkers}).", false);
            return;
        }

        if (!mainBuilding.IsReady)
        {
            SetTrainingStatus($"{mainBuildingName} is not finished yet.", true);
            return;
        }

        if (mainBuilding.QueueCount > 0)
        {
            SetTrainingStatus($"Training ({mainBuilding.QueueCount} in queue).", false);
            return;
        }

        ProducibleUnit worker = mainBuilding.FindUnit(workerUnitName);

        if (worker == null)
        {
            SetTrainingStatus($"No unit with Display Name '{workerUnitName}' in the {mainBuildingName}'s Unit Producer list. Check the spelling.", true);
            return;
        }

        if (worker.Prefab == null)
        {
            SetTrainingStatus($"The '{workerUnitName}' entry has no Prefab assigned.", true);
            return;
        }

        if (Resources == null)
        {
            SetTrainingStatus($"No ResourceManager with Team = {team} in the scene.", true);
            return;
        }

        if (!Resources.CanAfford(worker.Cost))
        {
            SetTrainingStatus($"Waiting for resources to train a {workerUnitName} (has {Ash} ash, {Embers} embers).", false);
            return;
        }

        if (mainBuilding.TryQueue(worker))
        {
            SetTrainingStatus($"Training a {workerUnitName}.", false);
            Log($"Training a {workerUnitName} ({workers.Count + 1}/{targetWorkers}).");
        }
        else
        {
            SetTrainingStatus($"The {mainBuildingName} refused to train (queue full?).", true);
        }
    }

    /// <summary>Shows the status in the Inspector, and logs real problems once when they change.</summary>
    private void SetTrainingStatus(string status, bool isProblem)
    {
        if (status == debugTrainingStatus)
        {
            return;
        }

        debugTrainingStatus = status;

        if (isProblem)
        {
            Debug.LogWarning($"[AI] Can't train workers: {status}");
        }
    }

    private void HandleRefueling()
    {
        if (Embers < minEmbersToRefuel)
        {
            return;
        }

        // Too few workers: the embers go to new Lamplighters first, not to fuel.
        if (workers.Count < 3)
        {
            return;
        }

        for (int i = 0; i < beacons.Count; i++)
        {
            BeaconFuel beacon = beacons[i];

            if (beacon.FuelRatio >= refuelBelowRatio || refuelAssignments.ContainsKey(beacon))
            {
                continue;
            }

            Unit worker = NearestAvailableWorker(beacon.transform.position);

            if (worker == null)
            {
                return;
            }

            Refueler refueler = worker.GetComponent<Refueler>();

            if (refueler == null)
            {
                continue;
            }

            EmberGatherer gatherer = worker.GetComponent<EmberGatherer>();

            if (gatherer != null)
            {
                gatherer.Cancel();
                gatherAssignments.Remove(gatherer);
            }

            refueler.StartRefuel(beacon);
            refuelAssignments[beacon] = refueler;
            Log($"Refueling {beacon.name} ({beacon.FuelRatio:P0} fuel).");
        }
    }

    private void HandleMining()
    {
        var shards = EmberShard.All;

        if (shards.Count == 0)
        {
            return;
        }

        int sweepers = CountSweepers();

        // Plenty of ash but few embers: most sweepers may go mining (one keeps sweeping).
        int keepSweepers = Ash >= 250 && Embers < 150 ? 1 : minAshSweepers;

        for (int i = 0; i < workers.Count; i++)
        {
            Unit worker = workers[i];

            // Idle workers go mining; so do sweepers, as long as enough stay on ash duty.
            bool idle = IsIdle(worker);
            bool spareSweeper = !idle && IsSweeping(worker) && sweepers > keepSweepers;

            if (!idle && !spareSweeper)
            {
                continue;
            }

            EmberGatherer gatherer = worker.GetComponent<EmberGatherer>();

            if (gatherer == null)
            {
                continue;
            }

            EmberShard best = null;
            float bestDistance = float.MaxValue;

            for (int s = 0; s < shards.Count; s++)
            {
                EmberShard shard = shards[s];

                // Shards guarded by hollows wait until the camp is cleared (workers would only die there).
                if (shard == null || shard.IsDepleted || CountGatherersOn(shard) >= maxWorkersPerShard
                    || HollowCamp.AnyNear(shard.transform.position, 8f))
                {
                    continue;
                }

                // Cautious AIs leave far-away shards alone.
                if (maxShardDistance > 0f && DistanceToNearestOwnBuilding(shard.transform.position) > maxShardDistance)
                {
                    continue;
                }

                // Sweepers pulled off ash duty only go to safe shards: inside our light or close to our buildings
                // (raiders hunt lone workers far out; in the light the Light Ward protects them).
                if (spareSweeper && !IsSafeShard(shard))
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

            if (best != null)
            {
                if (spareSweeper)
                {
                    worker.GetComponent<AshSweeper>().Cancel();
                    sweepers--;
                }

                gatherer.StartGather(best);
                gatherAssignments[gatherer] = best;
                Log("Sending a worker to mine an ember shard.");
            }
        }
    }

    private bool IsSafeShard(EmberShard shard)
    {
        Vector3 position = shard.transform.position;
        LightGrid lightGrid = LightGrid.Instance;

        if (lightGrid != null && lightGrid.IsLitAtWorld(position))
        {
            return true;
        }

        return DistanceToNearestOwnBuilding(position) <= 12f;
    }

    /// <summary>Every idle worker sweeps ash in the AI's ash area.</summary>
    private void HandleAsh()
    {
        if (AshField.Instance == null)
        {
            debugSweepers = 0;
            return;
        }

        Vector3 area = AshAreaCenter();

        for (int i = 0; i < workers.Count; i++)
        {
            Unit worker = workers[i];

            if (!IsIdle(worker))
            {
                continue;
            }

            AshSweeper sweeper = worker.GetComponent<AshSweeper>();

            if (sweeper != null)
            {
                sweeper.StartSweeping(area);
            }
        }

        debugSweepers = CountSweepers();
    }

    /// <summary>A spot behind the base (away from the map center), where it's darker and safer.</summary>
    /// <summary>
    /// Where to sweep: the richest ash near our buildings, not too far from a drop-off (AshDepot),
    /// and away from enemy buildings. Looked up again every few seconds, since ashfalls change the map.
    /// </summary>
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
        AshSweeper.MoveToCloserArea(workers, cachedAshArea, mainBuilding.transform.position);
        return cachedAshArea;
    }

    private Vector3 FindRichestAshArea()
    {
        Vector3 basePosition = mainBuilding.transform.position;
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

                    if (NearEnemyBuilding(point, allBuildings, 10f) || HollowCamp.AnyNear(point, 12f))
                    {
                        continue;
                    }

                    // Lots of ash, but a long walk to the drop-off costs time.
                    AshDepot depot = AshDepot.FindNearest(team, point);
                    float walk = depot != null ? Vector2.Distance(point, depot.transform.position) : 30f;
                    float score = field.TotalAshInArea(point, areaRadius) - walk * 2f;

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

            if (NearEnemyBuilding(point, allBuildings, 12f) || HollowCamp.AnyNear(point, 12f))
            {
                continue;
            }

            AshDepot depot = AshDepot.FindNearest(team, point);
            float walk = depot != null ? Vector2.Distance(point, depot.transform.position) : 30f;
            float score = field.TotalAshInArea(point, areaRadius) - walk * 2f;

            if (score > bestScore)
            {
                bestScore = score;
                best = point;
            }
        }

        return best;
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

    /// <summary>Sweepers standing around in a swept-clean area move to where the ash is now.</summary>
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

    private Vector3 cachedAshArea;
    private bool hasAshArea;
    private float nextAshAreaUpdate;

    private int CountGatherersOn(EmberShard shard)
    {
        int count = 0;

        foreach (var pair in gatherAssignments)
        {
            if (pair.Value == shard)
            {
                count++;
            }
        }

        return count;
    }

    private void HandleBarracks()
    {
        if (barracksPrefab == null || workers.Count < workersBeforeBarracks)
        {
            return;
        }

        int existing = CountOwnBuildings(barracksPrefab.BuildingName) + CountPendingOrders(barracksPrefab);

        if (existing >= maxBarracks || Resources == null || !Resources.CanAfford(barracksPrefab.Cost))
        {
            return;
        }

        if (!TryFindSpotNear(mainBuilding.transform.position, barracksDistance.x, barracksDistance.y, barracksPrefab, out Vector2Int cell))
        {
            return;
        }

        if (PlaceOrder(barracksPrefab, cell))
        {
            Log("Building a Barracks.");
        }
    }

    // ---------- Upgrades ----------

    private void HandleSunforge()
    {
        if (!useUpgrades || sunforgePrefab == null)
        {
            debugUpgradeBuilding = "Off (no upgrades on this difficulty, or no Sunforge Prefab)";
            return;
        }

        int existing = CountOwnBuildings(sunforgePrefab.BuildingName) + CountPendingOrders(sunforgePrefab);

        if (existing >= 1)
        {
            debugUpgradeBuilding = "Has a Sunforge";
            return;
        }

        if (elapsed < sunforgeAfterSeconds)
        {
            debugUpgradeBuilding = $"Sunforge planned at {sunforgeAfterSeconds:0}s (now {elapsed:0}s)";
            return;
        }

        if (barracksProducers.Count == 0)
        {
            debugUpgradeBuilding = "Waiting for a finished Barracks";
            return;
        }

        // Not earned yet (e.g. needs 3 burning beacons): don't save up for it, the army comes first.
        if (!BuildCondition.IsUnlocked(sunforgePrefab, team, out string missing))
        {
            debugUpgradeBuilding = $"Locked: {missing}";
            return;
        }

        if (Resources == null || !Resources.CanAfford(sunforgePrefab.Cost))
        {
            debugUpgradeBuilding = $"Saving up for the Sunforge ({CostFormatter.Missing(sunforgePrefab.Cost, Resources)})";
            return;
        }

        if (!TryFindSpotNear(mainBuilding.transform.position, barracksDistance.x, barracksDistance.y + 3f, sunforgePrefab, out Vector2Int cell))
        {
            debugUpgradeBuilding = "No free lit spot for the Sunforge near the base";
            return;
        }

        if (PlaceOrder(sunforgePrefab, cell))
        {
            debugUpgradeBuilding = "Building a Sunforge";
            Log("Building a Sunforge.");
        }
    }

    /// <summary>Researches the upgrade that helps the most units and buildings the AI owns.</summary>
    private void HandleResearch()
    {
        if (!useUpgrades)
        {
            debugResearch = "Off";
            return;
        }

        if (researchers.Count == 0)
        {
            debugResearch = "No Sunforge yet";
            return;
        }

        for (int r = 0; r < researchers.Count; r++)
        {
            UpgradeResearcher researcher = researchers[r];

            if (researcher.IsResearching)
            {
                debugResearch = $"Researching {researcher.CurrentName} ({researcher.Progress01:P0})";
                continue;
            }

            UpgradeOption best = null;
            int bestScore = 0;
            var options = researcher.Options;

            for (int i = 0; i < options.Count; i++)
            {
                UpgradeOption option = options[i];

                if (!researcher.CanResearch(option))
                {
                    continue;
                }

                // Keep a few embers for refueling beacons.
                if (Embers - TotalEmberCost(option.Cost) < minEmbersToRefuel)
                {
                    continue;
                }

                int score = CountUpgradeTargets(option);

                if (score > bestScore)
                {
                    bestScore = score;
                    best = option;
                }
            }

            if (best != null && researcher.TryResearch(best))
            {
                debugResearch = $"Researching {best.DisplayName}";
                Log($"Researching {best.DisplayName}.");
            }
            else
            {
                debugResearch = "Waiting for resources";
            }
        }
    }

    /// <summary>How many of our units and buildings an upgrade would help.</summary>
    private int CountUpgradeTargets(UpgradeOption option)
    {
        int count = 0;

        for (int m = 0; m < option.Modifiers.Count; m++)
        {
            string target = option.Modifiers[m].TargetName;

            for (int i = 0; i < army.Count; i++)
            {
                if (army[i] != null && SameName(army[i].UnitName, target))
                {
                    count++;
                }
            }

            for (int i = 0; i < raiders.Count; i++)
            {
                if (raiders[i] != null && SameName(raiders[i].UnitName, target))
                {
                    count++;
                }
            }

            for (int i = 0; i < ownBuildings.Count; i++)
            {
                if (ownBuildings[i] != null && SameName(ownBuildings[i].BuildingName, target))
                {
                    count++;
                }
            }
        }

        return count;
    }

    private void HandleBeacons()
    {
        if (beaconPrefab == null || elapsed < nextBeaconTime)
        {
            return;
        }

        // Count real beacons only (watchtowers burn fuel too, but aren't beacons).
        int existing = CountOwnBuildings(beaconPrefab.BuildingName) + CountPendingOrders(beaconPrefab);

        // Before there is an army (a Barracks and a Captain), at most 2 beacons: expanding without
        // soldiers only feeds the enemy and the hollows, and burns the embers the army needs.
        bool hasArmyBase = barracksProducers.Count > 0 && CommandManager.Total(team) > 0;
        int allowed = hasArmyBase ? maxBeacons : Mathf.Min(maxBeacons, 2);

        if (existing >= allowed)
        {
            return;
        }

        int cost = TotalEmberCost(beaconPrefab);

        if (Embers < cost + emberReserve || Resources == null || !Resources.CanAfford(beaconPrefab.Cost))
        {
            return;
        }

        if (!TryFindBeaconSpot(out Vector2Int cell))
        {
            return;
        }

        if (PlaceOrder(beaconPrefab, cell))
        {
            nextBeaconTime = elapsed + beaconInterval;
            Log("Building a beacon to spread the light.");
        }
    }

    // ---------- Kingdom buildings ----------

    /// <summary>An Ember Vault when the ember storage is nearly full, next to the main building.</summary>
    private void HandleVaults()
    {
        if (vaultPrefab == null || Resources == null || !Resources.IsCapped(ResourceType.Embers))
        {
            return;
        }

        int capacity = Resources.Capacity(ResourceType.Embers);

        // Not in the opening: the starting embers fill the first storage quickly, and ash is needed elsewhere then.
        if (elapsed < 300f || Embers < capacity * vaultWhenStorageFull)
        {
            return;
        }

        int existing = CountOwnBuildings(vaultPrefab.BuildingName) + CountPendingOrders(vaultPrefab);

        if (existing >= maxVaults || !Resources.CanAfford(vaultPrefab.Cost))
        {
            return;
        }

        if (TryFindSpotNear(mainBuilding.transform.position, 3f, 7f, vaultPrefab, out Vector2Int cell) && PlaceOrder(vaultPrefab, cell))
        {
            Log($"Building an Ember Vault (storage {Embers}/{capacity}).");
        }
    }

    /// <summary>One Hearth Chapel next to the Barracks, so training goes faster and the army heals at home.</summary>
    private void HandleChapel()
    {
        if (chapelPrefab == null || elapsed < chapelAfterSeconds || barracksProducers.Count == 0)
        {
            return;
        }

        // The chapel is cheap in embers and heals the army at home: it doesn't wait for the full ember reserve.
        if (CountOwnBuildings(chapelPrefab.BuildingName) + CountPendingOrders(chapelPrefab) >= 1
            || Resources == null || !Resources.CanAfford(chapelPrefab.Cost))
        {
            return;
        }

        if (!BuildCondition.IsUnlocked(chapelPrefab, team))
        {
            return;
        }

        // Next to the Barracks if that is inside the inner ring, else anywhere near the Great Lantern.
        Vector3 barracks = barracksProducers[0].transform.position;
        Vector2Int cell;
        bool found = TryFindSpotNear(barracks, 2.5f, 5f, chapelPrefab, out cell)
            || TryFindSpotNear(mainBuilding.transform.position, 3f, 8f, chapelPrefab, out cell);

        if (found && PlaceOrder(chapelPrefab, cell))
        {
            Log("Building a Hearth Chapel next to the Barracks.");
        }
    }

    /// <summary>Watchtowers on the side facing the map center (where attacks come from), inside the light.</summary>
    private void HandleWatchtowers()
    {
        if (watchtowerPrefab == null || elapsed < watchtowersAfterSeconds || barracksProducers.Count == 0)
        {
            return;
        }

        int towers = CountOwnBuildings(watchtowerPrefab.BuildingName) + CountPendingOrders(watchtowerPrefab);

        // The first tower guards the workers, so it doesn't wait for the ember reserve.
        bool affordable = towers == 0
            ? Resources != null && Resources.CanAfford(watchtowerPrefab.Cost)
            : CanAffordWithReserve(watchtowerPrefab);

        if (towers >= maxWatchtowers || !affordable)
        {
            return;
        }

        MapGrid map = MapGrid.Instance;

        if (map == null || !BuildCondition.IsUnlocked(watchtowerPrefab, team))
        {
            return;
        }

        // The first tower: at the edge of the light closest to where the Lamplighters sweep, so raiders
        // hunting them run into its bolts.
        if (towers == 0 && hasAshArea)
        {
            Vector3 work = cachedAshArea;
            LightSource closest = null;
            float closestDistance = float.MaxValue;
            var ownLights = LightSource.Active;

            for (int i = 0; i < ownLights.Count; i++)
            {
                LightSource light = ownLights[i];

                if (light == null || !light.IsLit || Team.Of(light) != team || light.GetComponent<Unit>() != null)
                {
                    continue;
                }

                float distance = Vector2.Distance(light.transform.position, work);

                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closest = light;
                }
            }

            if (closest != null)
            {
                Vector3 toWork = work - closest.transform.position;
                toWork.z = 0f;
                Vector3 rim = closest.transform.position + (toWork.sqrMagnitude > 0.01f ? toWork.normalized : Vector3.right) * closest.Radius * 0.8f;

                if (TryFindSpotNear(rim, 0f, 3f, watchtowerPrefab, out Vector2Int guardCell) && PlaceOrder(watchtowerPrefab, guardCell))
                {
                    Log("Building a Lantern Watchtower to guard the Lamplighters.");
                    return;
                }
            }
        }

        Vector3 home = mainBuilding.transform.position;
        Vector3 toCenter = map.transform.position - home;
        toCenter.z = 0f;

        if (toCenter.sqrMagnitude < 0.01f)
        {
            toCenter = Vector3.right;
        }

        toCenter.Normalize();

        // Spread the towers a little to each side of the line toward the center.
        int index = CountOwnBuildings(watchtowerPrefab.BuildingName) + CountPendingOrders(watchtowerPrefab);
        float sideAngle = (index % 2 == 0 ? 1f : -1f) * (20f + 15f * (index / 2));
        Vector3 direction = Quaternion.Euler(0f, 0f, sideAngle) * toCenter;

        if (!BuildCondition.IsUnlocked(watchtowerPrefab, team))
        {
            return;
        }

        for (float distance = 9f; distance >= 5f; distance -= 2f)
        {
            if (TryFindSpotNear(home + direction * distance, 0f, 2.5f, watchtowerPrefab, out Vector2Int cell))
            {
                if (PlaceOrder(watchtowerPrefab, cell))
                {
                    Log("Building a Lantern Watchtower.");
                }

                return;
            }
        }

        // The edge of the light may lie elsewhere: try the rims of our lights.
        var lights = LightSource.Active;

        for (int i = 0; i < lights.Count; i++)
        {
            LightSource light = lights[i];

            if (light == null || !light.IsLit || Team.Of(light) != team || light.GetComponent<Unit>() != null)
            {
                continue;
            }

            if (TryFindSpotNear(light.transform.position, light.Radius * 0.7f, light.Radius * 0.95f, watchtowerPrefab, out Vector2Int rimCell)
                && PlaceOrder(watchtowerPrefab, rimCell))
            {
                Log("Building a Lantern Watchtower at the edge of the light.");
                return;
            }
        }
    }

    /// <summary>Can pay for it and still keep the ember reserve for units and fuel.</summary>
    private bool CanAffordWithReserve(Building prefab)
    {
        return Resources != null && Resources.CanAfford(prefab.Cost) && Embers - TotalEmberCost(prefab) >= emberReserve;
    }

    // ---------- Army ----------

    private void TrainCaptains()
    {
        // Only needed once there is (or soon will be) a Barracks to train soldiers for.
        bool hasBarracks = barracksProducers.Count > 0
            || (barracksPrefab != null && (CountOwnBuildings(barracksPrefab.BuildingName) + CountPendingOrders(barracksPrefab)) > 0);

        if (!hasBarracks || mainBuilding.QueueCount > 0 || !mainBuilding.IsReady)
        {
            return;
        }

        int captains = CountCaptains();

        if (captains >= maxCaptains)
        {
            return;
        }

        // The first Captain right away; more as soon as the army is close to filling the command slots
        // (Captains die in battle, so a spare one keeps the Barracks working).
        if (captains > 0 && CommandManager.HasRoom(team, 4))
        {
            return;
        }

        ProducibleUnit captain = mainBuilding.FindUnit(captainUnitName);

        if (captain == null)
        {
            SetTrainingStatus($"No unit with Display Name '{captainUnitName}' in the {mainBuildingName}'s Unit Producer list.", true);
            return;
        }

        if (Resources != null && Resources.CanAfford(captain.Cost) && mainBuilding.TryQueue(captain))
        {
            Log($"Training a {captainUnitName}.");
        }
    }

    /// <summary>defending: the base is attacked, so soldiers come first (no saving up, even with few workers).</summary>
    private void TrainSoldiers(bool defending = false)
    {
        if (barracksProducers.Count == 0 || Resources == null)
        {
            return;
        }

        // Almost no workers left: rebuild the economy first, or the AI starves (unless the base needs defenders).
        if (workers.Count < 2 && !defending)
        {
            return;
        }

        // Saving up for the Sunforge: hold back on soldiers until it's placed, but at most a minute
        // (it may need a resource the AI can't get right now).
        // Only with a real army standing: a small army is never held back for the Sunforge.
        bool savingUp = !defending && army.Count >= 6 && debugUpgradeBuilding != null && debugUpgradeBuilding.StartsWith("Saving up");

        if (!savingUp)
        {
            upgradeSavingSince = -1f;
        }
        else
        {
            if (upgradeSavingSince < 0f)
            {
                upgradeSavingSince = elapsed;
            }

            if (elapsed - upgradeSavingSince < 60f)
            {
                return;
            }
        }

        for (int i = 0; i < barracksProducers.Count; i++)
        {
            UnitProducer barracks = barracksProducers[i];

            if (barracks.QueueCount >= maxSoldiersInQueue || !CommandManager.HasRoom(team, 1))
            {
                continue;
            }

            // Try the most wanted type first; fall back to the next if this Barracks can't train it.
            List<string> wanted = SoldierTypesByNeed();

            for (int w = 0; w < wanted.Count; w++)
            {
                ProducibleUnit soldier = barracks.FindUnit(wanted[w]);

                if (soldier == null)
                {
                    continue;
                }

                // Keep a few embers for refueling beacons. Can't afford the wanted type:
                // save up for it for a while, then settle for the next type that is affordable.
                bool affordable = Resources.CanAfford(soldier.Cost) && Embers - TotalEmberCost(soldier.Cost) >= minEmbersToRefuel;

                if (!affordable)
                {
                    if (w == 0 && soldierWaitStart < 0f)
                    {
                        soldierWaitStart = elapsed;
                    }

                    if (elapsed - soldierWaitStart < maxSaveUpSeconds)
                    {
                        break;
                    }

                    continue;
                }

                if (barracks.TryQueue(soldier))
                {
                    Log($"Training a {soldier.DisplayName}.");
                    soldierWaitStart = -1f;
                }

                break;
            }
        }
    }

    /// <summary>
    /// Soldier types sorted by how much the army needs them to reach the wanted mix (most needed first).
    /// Counter triangle: Sunlancers beat Crossbowmen, Wardens beat Sunlancers, Crossbowmen beat Wardens.
    /// </summary>
    private List<string> SoldierTypesByNeed()
    {
        float wantCross = crossbowmanShare;
        float wantLancer = sunlancerShare;

        // Hard AI counters whatever the enemy has the most of.
        if (adaptToEnemyArmy)
        {
            int enemyWardens = 0;
            int enemyCrossbowmen = 0;
            int enemyLancers = 0;
            var units = Unit.All;

            for (int i = 0; i < units.Count; i++)
            {
                Unit unit = units[i];

                if (unit == null || Team.Of(unit) == team || Team.Of(unit) == TeamId.Neutral)
                {
                    continue;
                }

                if (SameName(unit.UnitName, wardenUnitName))
                {
                    enemyWardens++;
                }
                else if (SameName(unit.UnitName, crossbowmanUnitName))
                {
                    enemyCrossbowmen++;
                }
                else if (SameName(unit.UnitName, sunlancerUnitName))
                {
                    enemyLancers++;
                }
            }

            if (enemyWardens > enemyCrossbowmen && enemyWardens > enemyLancers)
            {
                // Many Wardens: shoot them with Crossbowmen.
                wantCross = 0.55f;
                wantLancer = 0.15f;
            }
            else if (enemyCrossbowmen > enemyWardens && enemyCrossbowmen > enemyLancers)
            {
                // Many Crossbowmen: run them down with Sunlancers.
                wantCross = 0.2f;
                wantLancer = 0.45f;
            }
            else if (enemyLancers > enemyWardens && enemyLancers > enemyCrossbowmen)
            {
                // Many Sunlancers: hold them with Wardens.
                wantCross = 0.3f;
                wantLancer = 0.1f;
            }
        }

        float wantWarden = Mathf.Max(0f, 1f - wantCross - wantLancer);

        int wardens = 0;
        int crossbowmen = 0;
        int lancers = 0;
        CountSoldierMix(army, ref wardens, ref crossbowmen, ref lancers);
        CountSoldierMix(raiders, ref wardens, ref crossbowmen, ref lancers);

        int total = wardens + crossbowmen + lancers;

        // How far each type is below its wanted share.
        float needWarden = wantWarden - (total > 0 ? wardens / (float)total : 0f);
        float needCross = wantCross - (total > 0 ? crossbowmen / (float)total : 0f);
        float needLancer = wantLancer - (total > 0 ? lancers / (float)total : 0f);

        var types = new List<string> { wardenUnitName, crossbowmanUnitName, sunlancerUnitName };
        var needs = new Dictionary<string, float>
        {
            { wardenUnitName, needWarden },
            { crossbowmanUnitName, needCross },
            { sunlancerUnitName, needLancer }
        };

        types.Sort((a, b) => needs[b].CompareTo(needs[a]));
        return types;
    }

    private void CountSoldierMix(List<Unit> units, ref int wardens, ref int crossbowmen, ref int lancers)
    {
        for (int i = 0; i < units.Count; i++)
        {
            if (units[i] == null || units[i].GetComponent<Commander>() != null)
            {
                continue;
            }

            string unitName = units[i].UnitName;

            if (SameName(unitName, crossbowmanUnitName))
            {
                crossbowmen++;
            }
            else if (SameName(unitName, sunlancerUnitName))
            {
                lancers++;
            }
            else
            {
                wardens++;
            }
        }
    }

    private void HandleArmy()
    {
        Vector3 rally = RallyPoint();
        UpdateRallyPoints(rally);

        reorderTimer -= thinkInterval;
        bool reorderNow = reorderTimer <= 0f;

        if (reorderNow)
        {
            reorderTimer = reorderInterval;
        }

        UpdateHomeGuards();

        // Defending always comes first.
        Health threat = FindThreat();

        // While the army is away attacking, the home guard deals with threats at home.
        if (threat != null && armyState == ArmyState.Attacking && homeGuards.Count > 0)
        {
            SendGuards(threat.transform.position);
            threat = null;
        }

        if (threat != null)
        {
            if (armyState != ArmyState.Defending)
            {
                armyState = ArmyState.Defending;
                Log("Under attack! Defending the base.");
                SendArmy(threat.transform.position, true);
            }
            else if (reorderNow)
            {
                SendArmy(threat.transform.position, false);
            }

            return;
        }

        switch (armyState)
        {
            case ArmyState.Defending:
                armyState = ArmyState.Gathering;
                Log("Threat gone. Regrouping.");
                SendArmy(rally, true);
                break;

            case ArmyState.Gathering:
                if (army.Count >= currentAttackSize && elapsed >= nextAttackTime && TryFindAttackTarget(out attackTarget))
                {
                    armyState = ArmyState.Attacking;
                    armySizeAtLaunch = army.Count;
                    currentAttackSize = Mathf.Min(maxAttackArmySize, currentAttackSize + attackSizeGrowth);
                    Log($"Attacking with {army.Count - homeGuards.Count} units ({homeGuards.Count} stay home)!");
                    SendArmy(attackTarget, true, true);
                }
                else if (reorderNow)
                {
                    SendIdleArmyTo(rally, 3f);
                }

                break;

            case ArmyState.Attacking:
                if (army.Count <= Mathf.CeilToInt(armySizeAtLaunch * retreatBelowRatio))
                {
                    armyState = ArmyState.Gathering;
                    nextAttackTime = elapsed + timeBetweenAttacks;
                    Log("Attack failed. Retreating.");
                    SendArmy(rally, true);
                    break;
                }

                if (reorderNow)
                {
                    // The target building may be gone: pick the next one. New units join the attack.
                    if (TryFindAttackTarget(out attackTarget))
                    {
                        SendIdleArmyTo(attackTarget, 2f, true);
                    }

                    // Guards wait at the rally point.
                    SendGuards(rally, true);
                }

                break;
        }
    }

    /// <summary>Attack-moves the army to a point. With 'everyone' false, only idle units are re-sent.</summary>
    private void SendArmy(Vector3 point, bool everyone, bool skipGuards = false)
    {
        for (int i = 0; i < army.Count; i++)
        {
            Unit unit = army[i];
            Attacker attacker = unit.GetComponent<Attacker>();

            if (attacker == null || (skipGuards && homeGuards.Contains(unit)))
            {
                continue;
            }

            if (!everyone && (unit.IsMoving || attacker.Target != null))
            {
                continue;
            }

            Vector2 spread = Random.insideUnitCircle * 1.5f;
            attacker.AttackMove(point + new Vector3(spread.x, spread.y, 0f));
        }
    }

    /// <summary>Sends idle army units that are far from a point to it (e.g. freshly trained units).</summary>
    private void SendIdleArmyTo(Vector3 point, float closeEnough, bool skipGuards = false)
    {
        for (int i = 0; i < army.Count; i++)
        {
            Unit unit = army[i];
            Attacker attacker = unit.GetComponent<Attacker>();

            if (attacker == null || unit.IsMoving || attacker.Target != null || (skipGuards && homeGuards.Contains(unit)))
            {
                continue;
            }

            if (Vector2.Distance(unit.transform.position, point) <= closeEnough)
            {
                continue;
            }

            Vector2 spread = Random.insideUnitCircle * 1.5f;
            attacker.AttackMove(point + new Vector3(spread.x, spread.y, 0f));
        }
    }

    // ---------- Home guard ----------

    /// <summary>Keeps a few soldiers (not Captains) as the home guard; replaces fallen ones.</summary>
    private void UpdateHomeGuards()
    {
        homeGuards.RemoveWhere(unit => unit == null || !army.Contains(unit));

        if (homeGuards.Count >= homeGuardSize)
        {
            return;
        }

        // Pick the soldiers closest to the base.
        Vector3 basePosition = mainBuilding.transform.position;
        var candidates = new List<Unit>();

        for (int i = 0; i < army.Count; i++)
        {
            Unit unit = army[i];

            if (unit != null && !homeGuards.Contains(unit) && unit.GetComponent<Commander>() == null)
            {
                candidates.Add(unit);
            }
        }

        candidates.Sort((a, b) =>
            Vector2.Distance(a.transform.position, basePosition).CompareTo(Vector2.Distance(b.transform.position, basePosition)));

        // Never keep more than a third of the army home.
        int wanted = Mathf.Min(homeGuardSize, army.Count / 3);

        for (int i = 0; i < candidates.Count && homeGuards.Count < wanted; i++)
        {
            homeGuards.Add(candidates[i]);
        }
    }

    private void SendGuards(Vector3 point, bool idleOnly = false)
    {
        foreach (Unit guard in homeGuards)
        {
            Attacker attacker = guard != null ? guard.GetComponent<Attacker>() : null;

            if (attacker == null)
            {
                continue;
            }

            if (idleOnly && (guard.IsMoving || attacker.Target != null || Vector2.Distance(guard.transform.position, point) < 3f))
            {
                continue;
            }

            Vector2 offset = Random.insideUnitCircle * 1.5f;
            attacker.AttackMove(point + new Vector3(offset.x, offset.y, 0f));
        }
    }

    // ---------- Raiding ----------

    private void HandleRaid()
    {
        // A raid is running.
        if (raiders.Count > 0)
        {
            if (!raidEnabled || elapsed >= raidEndTime)
            {
                Log("Raid over. Raiders return home.");
                EndRaid();
                return;
            }

            if (raidTarget == null || raidTarget.IsDead)
            {
                raidTarget = FindRaidTarget();

                if (raidTarget == null)
                {
                    EndRaid();
                    return;
                }

                Log($"Raiders moving on to {raidTarget.name}.");
            }

            for (int i = 0; i < raiders.Count; i++)
            {
                Attacker attacker = raiders[i].GetComponent<Attacker>();

                if (attacker != null && attacker.Target == null && !raiders[i].IsMoving)
                {
                    attacker.Attack(raidTarget);
                }
            }

            return;
        }

        // Start a new raid only while the main army is gathering at home.
        if (!raidEnabled || armyState != ArmyState.Gathering || elapsed < nextRaidTime)
        {
            return;
        }

        // Sunlancers are the best raiders (fast, bonus against buildings), so they go first.
        var candidates = new List<Unit>();

        for (int i = 0; i < army.Count; i++)
        {
            if (army[i].GetComponent<Commander>() == null && SameName(army[i].UnitName, sunlancerUnitName))
            {
                candidates.Add(army[i]);
            }
        }

        for (int i = 0; i < army.Count; i++)
        {
            if (army[i].GetComponent<Commander>() == null && !SameName(army[i].UnitName, sunlancerUnitName))
            {
                candidates.Add(army[i]);
            }
        }

        if (candidates.Count < raidSize)
        {
            return;
        }

        Health target = FindRaidTarget();

        if (target == null)
        {
            return;
        }

        for (int i = 0; i < raidSize; i++)
        {
            raiders.Add(candidates[i]);
            army.Remove(candidates[i]);
        }

        raidTarget = target;
        raidEndTime = elapsed + raidDuration;
        nextRaidTime = raidEndTime + raidInterval;

        for (int i = 0; i < raiders.Count; i++)
        {
            Attacker attacker = raiders[i].GetComponent<Attacker>();

            if (attacker != null)
            {
                attacker.Attack(raidTarget);
            }
        }

        Log($"Raiding your {raidTarget.name} with {raiders.Count} units!");
    }

    private void EndRaid()
    {
        Vector3 rally = RallyPoint();

        for (int i = 0; i < raiders.Count; i++)
        {
            if (raiders[i] == null)
            {
                continue;
            }

            Attacker attacker = raiders[i].GetComponent<Attacker>();

            if (attacker != null)
            {
                Vector2 spread = Random.insideUnitCircle * 1.5f;
                attacker.AttackMove(rally + new Vector3(spread.x, spread.y, 0f));
            }
        }

        // They rejoin the main army on the next think.
        raiders.Clear();
        raidTarget = null;
    }

    /// <summary>The enemy beacon or worker closest to our base. Beacons come first: putting out the light hurts most.</summary>
    private Health FindRaidTarget()
    {
        Health best = null;
        float bestScore = float.MaxValue;
        Vector3 basePosition = mainBuilding.transform.position;
        var healths = Health.All;

        for (int i = 0; i < healths.Count; i++)
        {
            Health candidate = healths[i];

            if (candidate == null || candidate.IsDead || Team.Of(candidate) == team || Team.Of(candidate) == TeamId.Neutral)
            {
                continue;
            }

            bool isBeacon = candidate.GetComponent<BeaconFuel>() != null;
            bool isWorker = candidate.GetComponent<Builder>() != null;

            if (!isBeacon && !isWorker)
            {
                continue;
            }

            float score = Vector2.Distance(candidate.transform.position, basePosition);

            if (isBeacon)
            {
                score -= 8f;
            }

            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }

        return best;
    }

    // ---------- Army helpers ----------

    /// <summary>A gathering spot in front of the main building, toward the map center.</summary>
    private Vector3 RallyPoint()
    {
        Vector3 basePosition = mainBuilding.transform.position;
        MapGrid map = MapGrid.Instance;
        Vector3 mapCenter = map != null ? map.transform.position : Vector3.zero;
        Vector3 direction = mapCenter - basePosition;
        direction.z = 0f;

        if (direction.sqrMagnitude < 0.01f)
        {
            direction = Vector3.down;
        }

        return basePosition + direction.normalized * rallyDistance;
    }

    private void UpdateRallyPoints(Vector3 rally)
    {
        mainBuilding.SetRallyPointSilently(rally);

        for (int i = 0; i < barracksProducers.Count; i++)
        {
            barracksProducers[i].SetRallyPointSilently(rally);
        }
    }

    /// <summary>The closest enemy unit near any of our buildings, or null.</summary>
    private Health FindThreat()
    {
        Health closest = null;
        float closestDistance = float.MaxValue;
        var healths = Health.All;

        for (int i = 0; i < healths.Count; i++)
        {
            Health candidate = healths[i];

            if (candidate == null || candidate.IsDead || Team.Of(candidate) == team || Team.Of(candidate) == TeamId.Neutral)
            {
                continue;
            }

            // Only units count as threats; enemy buildings near ours don't move.
            if (candidate.GetComponent<Unit>() == null)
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

            // Enemy soldiers hunting our workers count too (enemy workers passing by don't).
            if (candidate.GetComponent<Attacker>() == null || candidate.GetComponent<Builder>() != null)
            {
                continue;
            }

            for (int w = 0; w < workers.Count; w++)
            {
                if (workers[w] == null)
                {
                    continue;
                }

                float distance = Vector2.Distance(candidate.transform.position, workers[w].transform.position);

                if (distance <= workerDefendRadius && distance < closestDistance)
                {
                    closestDistance = distance;
                    closest = candidate;
                }
            }
        }

        return closest;
    }

    /// <summary>The enemy's main building, or else their building closest to our base.</summary>
    private bool TryFindAttackTarget(out Vector3 target)
    {
        target = default;
        Building best = null;
        float bestDistance = float.MaxValue;
        Building[] buildings = FindObjectsByType<Building>();
        Vector3 basePosition = mainBuilding.transform.position;

        for (int i = 0; i < buildings.Length; i++)
        {
            Building building = buildings[i];

            if (building == null || Team.Of(building) == team || Team.Of(building) == TeamId.Neutral)
            {
                continue;
            }

            if (SameName(building.BuildingName, mainBuildingName))
            {
                target = building.transform.position;
                return true;
            }

            float distance = Vector2.Distance(building.transform.position, basePosition);

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = building;
            }
        }

        if (best != null)
        {
            target = best.transform.position;
            return true;
        }

        return false;
    }

    private int CountCaptains()
    {
        int count = 0;
        var commanders = Commander.All;

        for (int i = 0; i < commanders.Count; i++)
        {
            if (commanders[i] != null && Team.Of(commanders[i]) == team)
            {
                count++;
            }
        }

        return count;
    }

    private static bool SameName(string a, string b)
    {
        string Normalize(string value) => string.IsNullOrEmpty(value) ? string.Empty : value.Replace(" ", string.Empty).ToLowerInvariant();
        return Normalize(a) == Normalize(b);
    }

    private void UpdateDebugInfo()
    {
        debugArmyState = armyState;
        debugArmySize = $"{army.Count} / {currentAttackSize}";

        if (armyState == ArmyState.Attacking)
        {
            debugNextAttack = "Attacking now";
        }
        else if (elapsed >= nextAttackTime)
        {
            debugNextAttack = "Allowed once the army is big enough";
        }
        else
        {
            debugNextAttack = $"Not before {nextAttackTime - elapsed:0}s";
        }

        if (!raidEnabled)
        {
            debugRaid = "Off";
        }
        else if (raiders.Count > 0)
        {
            debugRaid = $"{raiders.Count} raiding {(raidTarget != null ? raidTarget.name : "...")}";
        }
        else
        {
            debugRaid = $"Next raid in {Mathf.Max(0f, nextRaidTime - elapsed):0}s";
        }
    }

    // ---------- Placement ----------

    private bool PlaceOrder(Building prefab, Vector2Int cell)
    {
        MapGrid map = MapGrid.Instance;

        // Not earned yet (BuildCondition): same rule as for the player.
        if (map == null || !BuildCondition.IsUnlocked(prefab, team))
        {
            return false;
        }

        Vector3 position = map.CellToWorldCenter(cell);
        Unit worker = NearestAvailableWorker(position);

        if (worker == null)
        {
            return false;
        }

        Builder builder = worker.GetComponent<Builder>();
        EmberGatherer gatherer = worker.GetComponent<EmberGatherer>();

        if (gatherer != null)
        {
            gatherer.Cancel();
            gatherAssignments.Remove(gatherer);
        }

        // The AI has no planned-building marker; the player shouldn't see its plans.
        BuildOrder order = new BuildOrder(prefab, cell, position, null, team);
        builder.AssignOrder(order, false);
        myOrders.Add(order);
        return true;
    }

    private bool TryFindBeaconSpot(out Vector2Int bestCell)
    {
        bestCell = default;
        MapGrid map = MapGrid.Instance;

        if (map == null)
        {
            return false;
        }

        Vector3 mapCenter = map.transform.position;
        float bestScore = float.MaxValue;
        bool found = false;
        var lights = LightSource.Active;

        // Try spots near the edge of our own lights, and prefer ones closer to the map center.
        for (int i = 0; i < lights.Count; i++)
        {
            LightSource light = lights[i];

            if (light == null || !light.IsLit || Team.Of(light) != team || light.GetComponent<Unit>() != null)
            {
                continue;
            }

            for (int step = 0; step < 12; step++)
            {
                float angle = step * 30f * Mathf.Deg2Rad + Random.Range(-0.2f, 0.2f);
                float distance = light.Radius * Random.Range(0.6f, 0.85f);
                Vector3 point = light.transform.position + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * distance;
                Vector2Int cell = map.WorldToCell(point);

                if (!IsValidSpot(cell, beaconPrefab))
                {
                    continue;
                }

                float score = Vector2.Distance(map.CellToWorldCenter(cell), mapCenter) + Random.Range(0f, 2f);

                if (score < bestScore)
                {
                    bestScore = score;
                    bestCell = cell;
                    found = true;
                }
            }
        }

        return found;
    }

    private bool TryFindSpotNear(Vector3 center, float minDistance, float maxDistance, Building prefab, out Vector2Int bestCell)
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

            if (!IsValidSpot(cell, prefab))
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

    /// <summary>Same rules as the player's placement, plus a one-cell gap so the AI doesn't wall itself in.</summary>
    private bool IsValidSpot(Vector2Int centerCell, Building prefab)
    {
        MapGrid map = MapGrid.Instance;
        LightGrid lightGrid = LightGrid.Instance;

        if (map == null || lightGrid == null)
        {
            return false;
        }

        // Never next to a hollow camp: the hollows would tear it down.
        if (HollowCamp.AnyNear(map.CellToWorldCenter(centerCell), 12f))
        {
            return false;
        }

        // The building's own placement rule (inner ring, edge of light, deep darkness, where blood was spilled...).
        if (!BuildCondition.CanPlace(prefab, team, map.CellToWorldCenter(centerCell)))
        {
            return false;
        }

        List<Vector2Int> cells = BuildOrder.FootprintCells(centerCell, prefab.Footprint);
        const int edgeMargin = 2;

        for (int i = 0; i < cells.Count; i++)
        {
            Vector2Int cellPos = cells[i];

            // Stay a few cells away from the map edge, so buildings never sit on the border.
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

        // Keep a free ring around the building.
        Vector2Int padded = new Vector2Int(prefab.Footprint.x + 2, prefab.Footprint.y + 2);
        List<Vector2Int> ring = BuildOrder.FootprintCells(centerCell, padded);

        for (int i = 0; i < ring.Count; i++)
        {
            GridCell cell = map.GetCell(ring[i]);

            if (cell != null && (cell.Occupied || BuildOrder.IsCellPending(ring[i])))
            {
                return false;
            }
        }

        return true;
    }

    // ---------- Helpers ----------

    private bool loggedBuildings;

    /// <summary>Debug help: lists every building with its name, team and producer, once.</summary>
    private void LogBuildingsOnce()
    {
        if (loggedBuildings)
        {
            return;
        }

        loggedBuildings = true;
        var sb = new System.Text.StringBuilder("[AI] Buildings in the scene:");

        foreach (Building building in FindObjectsByType<Building>())
        {
            sb.Append($"\n- object '{building.name}', Building Name '{building.BuildingName}', team {Team.Of(building)}, " +
                      $"UnitProducer: {(building.GetComponent<UnitProducer>() != null ? "yes" : "NO")}, " +
                      $"active: {building.isActiveAndEnabled}");
        }

        Debug.LogWarning(sb.ToString());
    }

    private UnitProducer FindMainBuilding()
    {
        Building[] buildings = FindObjectsByType<Building>();

        for (int i = 0; i < buildings.Length; i++)
        {
            Building building = buildings[i];

            if (building != null && Team.Of(building) == team && SameName(building.BuildingName, mainBuildingName))
            {
                return building.GetComponent<UnitProducer>();
            }
        }

        return null;
    }

    private int CountOwnBuildings(string buildingName)
    {
        int count = 0;
        Building[] buildings = FindObjectsByType<Building>();

        for (int i = 0; i < buildings.Length; i++)
        {
            if (buildings[i] != null && Team.Of(buildings[i]) == team && buildings[i].BuildingName == buildingName)
            {
                count++;
            }
        }

        return count;
    }

    private int CountPendingOrders(Building prefab)
    {
        int count = 0;

        for (int i = 0; i < myOrders.Count; i++)
        {
            if (myOrders[i].Prefab == prefab)
            {
                count++;
            }
        }

        return count;
    }

    private static int TotalEmberCost(Building prefab)
    {
        return TotalEmberCost(prefab.Cost);
    }

    private static int TotalEmberCost(IReadOnlyList<ResourceAmount> cost)
    {
        int total = 0;

        for (int i = 0; i < cost.Count; i++)
        {
            if (cost[i].Type == ResourceType.Embers)
            {
                total += cost[i].Amount;
            }
        }

        return total;
    }

    private void Log(string message)
    {
        if (logDecisions)
        {
            Debug.Log($"[AI] {message}");
        }
    }
}