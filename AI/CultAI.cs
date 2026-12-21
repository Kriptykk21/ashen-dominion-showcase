using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Computer opponent for the Cult of the Long Night.
/// Plays by the same rules as the player: same costs, buildings only in darkness, Acolytes die in rituals.
/// Economy:
/// - Trains Acolytes at the Dark Altar (more than it needs, since every ritual costs one).
/// - Keeps a few Acolytes sweeping ash behind the base, sends idle ones to snuff ember shards into Umbra.
/// - Summons Eclipse Totems outward from its base, Shrines of Whispers and an Ossuary near the Altar.
/// - If an Acolyte dies before its ritual is finished, sends another one to complete it.
/// Army:
/// - Ascends Acolytes into Eclipse Priests whenever it runs short of command slots.
/// - Trains a mix of Dread Knights, Shadeblades, Hexers and Snuffers at its Shrines.
/// - Researches Ossuary upgrades for the units it has the most of.
/// - Gathers in front of the base, attacks the enemy's nearest buildings (lights first) with its Priests
///   shrouding the army, retreats when the attack fails, and defends its buildings.
/// - Snuffers are trained first and raid on their own: each one slips up to an enemy beacon, drains it,
///   waits in the dark just outside the light for its Snuff to recover, and drains it again (then the next beacon).
///   Without enemy beacons they join the main army. Hexers curse groups on their own (AI auto-cast).
/// Difficulty (from the main menu): Easy expands slowly and attacks late, Hard expands fast and attacks early.
/// Put this on the Cult's AI prefab and assign that prefab as the AI Prefab of the Cult's Faction Data.
/// </summary>
public class CultAI : FactionAI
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
    [Tooltip("Building Name of the main building (found automatically).")]
    [SerializeField] private string mainBuildingName = "Dark Altar";
    [SerializeField] private Building totemPrefab;
    [SerializeField] private Building shrinePrefab;
    [SerializeField] private Building ossuaryPrefab;

    [Tooltip("Display Name of the worker in the Dark Altar's Unit Producer list.")]
    [SerializeField] private string workerUnitName = "Acolyte";

    [Header("Economy")]
    [SerializeField] private int targetWorkers = 8;

    [Tooltip("With a Shrine standing, no new Acolytes while the army is smaller than this (if at least 'Min Workers Before Army First' Acolytes are working).")]
    [SerializeField] private int armyBeforeMoreAcolytes = 4;

    [SerializeField] private int minWorkersBeforeArmyFirst = 5;

    [Tooltip("Acolytes kept sweeping ash before any go snuffing.")]
    [SerializeField] private int minAshSweepers = 3;

    [SerializeField] private int maxWorkersPerShard = 2;

    [Tooltip("Shards further than this from the AI's buildings are ignored (0 = any distance).")]
    [SerializeField] private float maxShardDistance = 22f;


    [Header("Rituals")]
    [Tooltip("Never sacrifice an Acolyte if fewer than this many would be left.")]
    [SerializeField] private int minWorkersForRitual = 3;

    [Tooltip("Rituals running at the same time.")]
    [SerializeField] private int maxRituals = 1;

    [Tooltip("Ash kept back for training Acolytes.")]
    [SerializeField] private int ashReserve = 40;

    [Header("Eclipse Totems")]
    [SerializeField] private int maxTotems = 5;
    [SerializeField] private float firstTotemDelay = 25f;
    [SerializeField] private float totemInterval = 50f;

    [Tooltip("Distance of a new totem from the AI's existing buildings.")]
    [SerializeField] private Vector2 totemDistance = new Vector2(6f, 10f);

    [Tooltip("Each totem after the first needs this many soldiers per existing totem (2 totems need 3 soldiers, 3 need 6...).")]
    [SerializeField] private int soldiersPerExtraTotem = 3;

    [Tooltip("Totems allowed before the first Shrine of Whispers exists (the Shrine comes first).")]
    [SerializeField] private int maxTotemsBeforeShrine = 1;

    [Tooltip("Totems keep at least this distance from each other.")]
    [SerializeField] private float totemSpacing = 6f;

    [Header("Shrine of Whispers")]
    [SerializeField] private int workersBeforeShrine = 5;
    [SerializeField] private int maxShrines = 1;
    [SerializeField] private Vector2 shrineDistance = new Vector2(4f, 7f);

    [Tooltip("A second (or third) Shrine only once the AI has this many soldiers.")]
    [SerializeField] private int soldiersBeforeExtraShrine = 5;

    [Header("Ossuary")]
    [SerializeField] private bool useUpgrades = true;

    [Tooltip("Seconds into the match before the Ossuary is summoned.")]
    [SerializeField] private float ossuaryAfterSeconds = 240f;

    [Header("Night Buildings")]
    [Tooltip("Charnel Pit prefab (raises Thralls from corpses). Empty = none.")]
    [SerializeField] private Building charnelPitPrefab;

    [Tooltip("Veil Spire prefab (shoots into darkness, makes enemy lights gutter). Empty = none.")]
    [SerializeField] private Building veilSpirePrefab;

    [Tooltip("Night Gate prefab (built in pairs: units step through one and come out of the other). Empty = none.")]
    [SerializeField] private Building nightGatePrefab;

    [SerializeField] private int maxCharnelPits = 1;
    [SerializeField] private float charnelPitAfterSeconds = 200f;
    [SerializeField] private int maxVeilSpires = 2;
    [SerializeField] private float veilSpiresAfterSeconds = 240f;

    [Tooltip("Night Gates (0 or 2: they work in pairs).")]
    [SerializeField] private int maxNightGates = 2;
    [SerializeField] private float nightGatesAfterSeconds = 360f;

    [Tooltip("Where the forward gate goes: part of the way from the Altar to the map center.")]
    [Range(0.3f, 1f)]
    [SerializeField] private float forwardGateShare = 0.7f;

    [Header("Army")]
    [SerializeField] private string priestUnitName = "Eclipse Priest";
    [SerializeField] private string knightUnitName = "Dread Knight";
    [SerializeField] private string shadebladeUnitName = "Shadeblade";
    [SerializeField] private string hexerUnitName = "Hexer";
    [SerializeField] private string snufferUnitName = "Snuffer";

    [Tooltip("Wanted share of each soldier type (Dread Knights get the rest).")]
    [Range(0f, 1f)][SerializeField] private float shadebladeShare = 0.25f;
    [Range(0f, 1f)][SerializeField] private float hexerShare = 0.2f;
    [Range(0f, 1f)][SerializeField] private float snufferShare = 0.3f;

    [Tooltip("The first this many soldiers of the match are Snuffers (after that, the shares decide).")]
    [SerializeField] private int minSnuffers = 3;

    [Tooltip("Seconds into the match before Snuffers start raiding on their own (before that they stay with the army).")]
    [SerializeField] private float raidsStartAt = 180f;

    [Tooltip("Most Snuffers sent to the same beacon.")]
    [SerializeField] private int snuffersPerBeacon = 2;

    [Tooltip("Ash kept back when training soldiers (lower = more soldiers).")]
    [SerializeField] private int armyAshReserve = 10;

    [SerializeField] private int maxPriests = 2;

    [Tooltip("How far behind the army's target the Priests stay.")]
    [SerializeField] private float priestTrailDistance = 4f;

    [Tooltip("Acolytes needed before the AI spends on soldiers.")]
    [SerializeField] private int workersBeforeArmy = 5;

    [SerializeField] private int maxSoldiersInQueue = 2;

    [Header("Attacking")]
    [SerializeField] private int attackArmySize = 8;
    [SerializeField] private int attackSizeGrowth = 2;
    [SerializeField] private int maxAttackArmySize = 16;
    [SerializeField] private float earliestFirstAttack = 210f;
    [SerializeField] private float timeBetweenAttacks = 50f;

    [Tooltip("Retreat when the attacking army shrinks below this part of its starting size.")]
    [Range(0f, 1f)]
    [SerializeField] private float retreatBelowRatio = 0.3f;

    [SerializeField] private float rallyDistance = 6f;
    [SerializeField] private float defendRadius = 10f;
    [SerializeField] private float reorderInterval = 4f;

    [Header("Acolyte Safety")]
    [Tooltip("Acolytes out in the field run home when a visible enemy soldier comes this close.")]
    [SerializeField] private float acolyteFleeRadius = 6f;

    [Tooltip("Seconds a fleeing Acolyte stays out of work before the AI uses it again.")]
    [SerializeField] private float fleeDuration = 8f;

    [Header("Militia")]
    [Tooltip("Enemies this close to one of our buildings count as an attack on the base: workers take up arms.")]
    [SerializeField] private float militiaTriggerRadius = 8f;

    [Tooltip("Workers within this distance of the attack join the fight.")]
    [SerializeField] private float militiaRadius = 18f;

    [Header("Thinking")]
    [SerializeField] private float thinkInterval = 1f;

    [Header("Debug")]
    [SerializeField] private bool logDecisions = true;

    [Tooltip("Read only.")]
    [SerializeField] private int debugAsh;
    [SerializeField] private int debugUmbra;
    [SerializeField] private int debugWorkers;
    [SerializeField] private int debugSweepers;
    [SerializeField] private int debugSnuffers;
    [SerializeField] private int debugRituals;
    [SerializeField] private string debugStatus;
    [SerializeField] private string debugArmyState;
    [SerializeField] private string debugArmy;
    [SerializeField] private string debugResearch;
    [SerializeField] private string debugRaids;

    [Tooltip("Read only: why a Shrine is (not yet) being summoned.")]
    [SerializeField] private string debugShrine;

    [Tooltip("Read only: why a Priest is (not yet) being ascended.")]
    [SerializeField] private string debugPriests;

    [Tooltip("Read only: why the Ossuary is (not yet) being summoned.")]
    [SerializeField] private string debugUpgradeBuilding;

    private float upgradeSavingSince = -1f;

    private readonly List<Unit> workers = new List<Unit>();
    private readonly List<Building> ownBuildings = new List<Building>();
    private readonly List<Building> formingSites = new List<Building>();
    private readonly List<BuildOrder> myOrders = new List<BuildOrder>();
    private readonly Dictionary<EmberGatherer, EmberShard> snuffAssignments = new Dictionary<EmberGatherer, EmberShard>();

    private enum ArmyState
    {
        Gathering,
        Attacking,
        Defending
    }

    private readonly List<Unit> army = new List<Unit>();
    private readonly List<Unit> raiders = new List<Unit>();
    private readonly Dictionary<Unit, float> fleeingUntil = new Dictionary<Unit, float>();
    private static readonly List<Health> nearbyHealth = new List<Health>();
    private readonly List<BeaconFuel> enemyBeacons = new List<BeaconFuel>();
    private readonly Dictionary<Unit, BeaconFuel> raidTargets = new Dictionary<Unit, BeaconFuel>();
    private readonly List<UnitProducer> shrines = new List<UnitProducer>();
    private readonly List<UpgradeResearcher> researchers = new List<UpgradeResearcher>();

    private ArmyState armyState = ArmyState.Gathering;
    private int currentAttackSize;
    private int armySizeAtLaunch;
    private Vector3 attackTarget;
    private float reorderTimer;
    private float nextAttackTime;

    private int snuffersQueued;

    private UnitProducer altar;
    private float thinkTimer;
    private float elapsed;
    private float nextTotemTime;
    private bool loggedMissingAltar;

    public AIDifficulty Difficulty => difficulty;

    private ResourceManager Resources => ResourceManager.For(team);
    private int Ash => Resources != null ? Resources.Get(ResourceType.Ash) : 0;
    private int Umbra => Resources != null ? Resources.Get(ResourceType.Umbra) : 0;

    public override TeamId AITeam => team;

    public override string StatusReport =>
        $"Shrine: {debugShrine ?? "-"} | Priests: {debugPriests ?? "-"} | Upgrade building: {debugUpgradeBuilding ?? "-"} | Research: {debugResearch ?? "-"}";

    public override void SetTeam(TeamId newTeam)
    {
        team = newTeam;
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
        nextTotemTime = firstTotemDelay;
        currentAttackSize = attackArmySize;
        nextAttackTime = earliestFirstAttack;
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

    /// <summary>Bigger maps: workers may go further for ember shards (the falls are spread wider).</summary>
    private void ScaleToMapSize()
    {
        MapGrid map = MapGrid.Instance;

        if (map != null && maxShardDistance > 0f)
        {
            maxShardDistance *= Mathf.Sqrt(map.SizeFactor);
        }
    }

    private void ApplyDifficultyPreset()
    {
        switch (difficulty)
        {
            case AIDifficulty.Easy:
                // Slow and careful: few totems, snuffs only near home.
                targetWorkers = 6;
                minAshSweepers = 3;
                maxWorkersPerShard = 1;
                maxShardDistance = 12f;
                maxRituals = 1;
                ashReserve = 80;
                maxTotems = 2;
                firstTotemDelay = 45f;
                totemInterval = 80f;
                workersBeforeShrine = 5;
                maxShrines = 1;
                useUpgrades = false;
                maxPriests = 2;
                workersBeforeArmy = 5;
                maxSoldiersInQueue = 2;
                minSnuffers = 2;
                armyAshReserve = 40;
                attackArmySize = 5;
                attackSizeGrowth = 1;
                maxAttackArmySize = 8;
                earliestFirstAttack = 360f;
                timeBetweenAttacks = 120f;
                retreatBelowRatio = 0.5f;
                maxCharnelPits = 1;
                charnelPitAfterSeconds = 300f;
                maxVeilSpires = 2;
                veilSpiresAfterSeconds = 200f;
                maxNightGates = 0;
                thinkInterval = 1.5f;
                acolyteFleeRadius = 7f;
                break;

            case AIDifficulty.Normal:
                targetWorkers = 8;
                minAshSweepers = 3;
                maxWorkersPerShard = 2;
                maxShardDistance = 22f;
                maxRituals = 1;
                ashReserve = 40;
                maxTotems = 3;
                firstTotemDelay = 25f;
                totemInterval = 50f;
                workersBeforeShrine = 4;
                maxShrines = 2;
                useUpgrades = true;
                ossuaryAfterSeconds = 180f;
                maxPriests = 3;
                workersBeforeArmy = 4;
                maxSoldiersInQueue = 3;
                minSnuffers = 3;
                armyAshReserve = 10;
                attackArmySize = 8;
                attackSizeGrowth = 2;
                maxAttackArmySize = 16;
                earliestFirstAttack = 240f;
                timeBetweenAttacks = 50f;
                retreatBelowRatio = 0.3f;
                maxCharnelPits = 1;
                charnelPitAfterSeconds = 200f;
                maxVeilSpires = 2;
                veilSpiresAfterSeconds = 240f;
                maxNightGates = 2;
                nightGatesAfterSeconds = 360f;
                thinkInterval = 1f;
                acolyteFleeRadius = 9f;
                break;

            case AIDifficulty.Hard:
                // Spreads the night fast and snuffs every ember fall it can reach.
                targetWorkers = 10;
                minAshSweepers = 4;
                maxWorkersPerShard = 3;
                maxShardDistance = 0f;
                maxRituals = 2;
                ashReserve = 20;
                maxTotems = 5;
                firstTotemDelay = 15f;
                totemInterval = 30f;
                workersBeforeShrine = 3;
                maxShrines = 3;
                useUpgrades = true;
                ossuaryAfterSeconds = 120f;
                maxPriests = 4;
                workersBeforeArmy = 3;
                maxSoldiersInQueue = 3;
                minSnuffers = 4;
                armyAshReserve = 0;
                attackArmySize = 6;
                attackSizeGrowth = 3;
                maxAttackArmySize = 20;
                earliestFirstAttack = 180f;
                timeBetweenAttacks = 25f;
                retreatBelowRatio = 0.25f;
                maxCharnelPits = 2;
                charnelPitAfterSeconds = 150f;
                maxVeilSpires = 1;
                veilSpiresAfterSeconds = 300f;
                maxNightGates = 2;
                nightGatesAfterSeconds = 240f;
                thinkInterval = 0.5f;
                acolyteFleeRadius = 9f;
                break;
        }
    }

    /// <summary>Below this many Acolytes the AI spends only on new Acolytes (rebuilding after a raid).</summary>
    private const int RebuildBelowWorkers = 3;

    private void Think()
    {
        if (altar == null)
        {
            altar = FindAltar();

            if (altar == null)
            {
                SetStatus($"No '{mainBuildingName}' of team {team} with a Unit Producer found. Check the Cult faction's Main Building and its Building Name.");

                if (!loggedMissingAltar)
                {
                    loggedMissingAltar = true;
                    Debug.LogWarning($"[Cult AI] {debugStatus}");
                }

                return;
            }
        }

        RefreshLists();

        TrainWorkers();
        HandleAcolyteSafety();
        HandleMilitia();
        ResumeAbandonedRituals();

        // Almost no Acolytes left (raided, a lost battle): rebuild the economy first.
        bool rebuilding = workers.Count < RebuildBelowWorkers;

        if (rebuilding)
        {
            SetStatus($"Rebuilding the economy ({workers.Count} Acolytes): only Acolytes until there are {RebuildBelowWorkers}.");
        }
        else
        {
            HandleShrine();
            HandleOssuary();
            HandleTotems();
            HandleNightBuildings();

            // No Priest = no command slots = no soldiers at all, so the first Priest never waits for the economy.
            HandlePriests();

            if (workers.Count >= Mathf.Min(workersBeforeArmy, 3))
            {
                TrainSoldiers();
            }

            HandleResearch();
        }
        HandleAshMinimum();
        HandleSnuffing();
        RedirectDrySweepers();
        HandleIdleSweeping();
        HandleSnufferRaids();
        HandleArmy();

        debugAsh = Ash;
        debugUmbra = Umbra;
        debugWorkers = workers.Count;
        debugSweepers = CountSweepers();
        debugSnuffers = snuffAssignments.Count;
        debugRituals = CountRituals();
    }

    // ---------- Information ----------

    private void RefreshLists()
    {
        workers.Clear();
        army.Clear();
        raiders.Clear();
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
            else if (unit.GetComponent<Snuff>() != null)
            {
                // Snuffers raid beacons on their own.
                raiders.Add(unit);
            }
            else if (unit.GetComponent<Attacker>() != null)
            {
                // Soldiers and Priests.
                army.Add(unit);
            }
        }

        ownBuildings.Clear();
        formingSites.Clear();
        shrines.Clear();
        researchers.Clear();

        foreach (Building building in FindObjectsByType<Building>())
        {
            if (building == null || Team.Of(building) != team)
            {
                continue;
            }

            ownBuildings.Add(building);

            if (!building.IsConstructed)
            {
                formingSites.Add(building);
                continue;
            }

            if (shrinePrefab != null && building.BuildingName == shrinePrefab.BuildingName)
            {
                UnitProducer producer = building.GetComponent<UnitProducer>();

                if (producer != null && producer.IsReady)
                {
                    shrines.Add(producer);
                }
            }

            UpgradeResearcher researcher = building.GetComponent<UpgradeResearcher>();

            if (researcher != null && researcher.IsReady)
            {
                researchers.Add(researcher);
            }
        }

        // Orders whose site exists are tracked as forming sites from now on.
        myOrders.RemoveAll(order => order.IsCancelled || order.SiteCreated);

        var stale = new List<EmberGatherer>();

        foreach (var pair in snuffAssignments)
        {
            if (pair.Key == null || !pair.Key.IsGathering || pair.Value == null)
            {
                stale.Add(pair.Key);
            }
        }

        foreach (EmberGatherer gatherer in stale)
        {
            snuffAssignments.Remove(gatherer);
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
            && !IsAscending(worker)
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

    /// <summary>Busy with a ritual: summoning a building, or ascending into a Priest.</summary>
    private static bool IsInRitual(Unit worker)
    {
        Builder builder = worker.GetComponent<Builder>();
        return (builder != null && builder.IsBuilding) || IsAscending(worker);
    }

    private static bool IsAscending(Unit worker)
    {
        Ascend ascend = worker.GetComponent<Ascend>();
        return ascend != null && ascend.IsActive;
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

    /// <summary>Rituals running or about to start (forming sites plus orders on their way).</summary>
    private int CountRituals()
    {
        return formingSites.Count + myOrders.Count;
    }

    /// <summary>Acolytes not busy with a ritual. Prefers idle ones, then sweepers/snuffers.</summary>
    private Unit NearestAvailableWorker(Vector3 position)
    {
        Unit best = null;
        float bestScore = float.MaxValue;

        for (int i = 0; i < workers.Count; i++)
        {
            Unit worker = workers[i];

            if (IsInRitual(worker) || IsFleeing(worker))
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

    /// <summary>Enough Acolytes that one can be given to a ritual?</summary>
    private bool CanSpareWorker()
    {
        int free = 0;

        for (int i = 0; i < workers.Count; i++)
        {
            if (!IsInRitual(workers[i]))
            {
                free++;
            }
        }

        return free > minWorkersForRitual;
    }

    // ---------- Acolytes ----------

    private void TrainWorkers()
    {
        if (workers.Count >= targetWorkers)
        {
            SetStatus($"Enough Acolytes ({workers.Count}/{targetWorkers}).");
            return;
        }

        // A Shrine but hardly any soldiers: soldiers first, as long as there are enough Acolytes to work.
        if (shrines.Count > 0 && workers.Count >= minWorkersBeforeArmyFirst && CountSoldiers() + raiders.Count < armyBeforeMoreAcolytes)
        {
            SetStatus($"Army first: {CountSoldiers() + raiders.Count}/{armyBeforeMoreAcolytes} soldiers before more Acolytes.");
            return;
        }

        // Saving up for the first Shrine with enough Acolytes already: don't spend the ash on more.
        if (NeedsFirstShrine && workers.Count >= 4 && debugShrine != null && debugShrine.StartsWith("Saving up"))
        {
            SetStatus("Saving ash for the first Shrine.");
            return;
        }

        if (!altar.IsReady || altar.QueueCount > 0)
        {
            return;
        }

        ProducibleUnit worker = altar.FindUnit(workerUnitName);

        if (worker == null || worker.Prefab == null)
        {
            SetStatus($"No unit with Display Name '{workerUnitName}' (with a Prefab) in the {mainBuildingName}'s Unit Producer list.");
            return;
        }

        if (Resources == null || !Resources.CanAfford(worker.Cost))
        {
            SetStatus($"Waiting for ash to train an {workerUnitName} (has {Ash} ash).");
            return;
        }

        if (altar.TryQueue(worker))
        {
            SetStatus($"Training an {workerUnitName}.");
            Log($"Training an {workerUnitName} ({workers.Count + 1}/{targetWorkers}).");
        }
    }

    // ---------- Rituals ----------

    /// <summary>A forming building whose Acolyte died: send another one to finish it.</summary>
    private void ResumeAbandonedRituals()
    {
        for (int s = 0; s < formingSites.Count; s++)
        {
            Building site = formingSites[s];

            if (site == null || site.GetComponent<SummoningRitual>() == null || HasRitualist(site))
            {
                continue;
            }

            if (!CanSpareWorker())
            {
                return;
            }

            Unit worker = NearestAvailableWorker(site.transform.position);

            if (worker == null)
            {
                return;
            }

            PrepareForRitual(worker);
            worker.GetComponent<Builder>().AssignOrder(BuildOrder.ForExistingSite(site, team), false);
            Log($"Sending another Acolyte to finish the {site.BuildingName} ritual ({site.Progress01:P0}).");
        }
    }

    private bool HasRitualist(Building site)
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

    private void HandleShrine()
    {
        if (shrinePrefab == null)
        {
            debugShrine = "No Shrine Prefab assigned";
            return;
        }

        int existing = CountOwnBuildings(shrinePrefab.BuildingName) + CountPendingOrders(shrinePrefab);
        bool first = existing == 0;

        if (existing >= maxShrines)
        {
            debugShrine = $"Has {existing}/{maxShrines} Shrines";
            return;
        }

        // The first Shrine is the top priority: it only needs a few Acolytes. More Shrines wait for a bigger economy
        // and an army that already exists (a second Shrine without soldiers is wasted ash).
        if (!first && workers.Count < workersBeforeShrine)
        {
            debugShrine = $"Next Shrine at {workersBeforeShrine} Acolytes (has {workers.Count})";
            return;
        }

        int soldiersNow = CountSoldiers() + raiders.Count;

        if (!first && soldiersNow < soldiersBeforeExtraShrine)
        {
            debugShrine = $"Next Shrine at {soldiersBeforeExtraShrine} soldiers (has {soldiersNow})";
            return;
        }

        if (CountRituals() >= maxRituals)
        {
            debugShrine = "Waiting: another ritual is running";
            return;
        }

        if (first ? FreeWorkers() < 3 : !CanSpareWorker())
        {
            debugShrine = "Waiting for enough Acolytes to spare one";
            return;
        }

        // Only the small army reserve is kept: the Shrine comes before totems and extra Acolytes.
        if (Resources == null || !Resources.CanAfford(shrinePrefab.Cost) || Ash - AshCost(shrinePrefab.Cost) < armyAshReserve)
        {
            debugShrine = $"Saving up for a Shrine ({CostFormatter.Missing(shrinePrefab.Cost, Resources)})";
            return;
        }

        if (TryFindSpotNear(altar.transform.position, shrineDistance.x, shrineDistance.y, shrinePrefab, out Vector2Int cell)
            && PlaceOrder(shrinePrefab, cell))
        {
            debugShrine = "Summoning a Shrine";
            Log($"Summoning a {shrinePrefab.BuildingName}.");
        }
        else
        {
            debugShrine = "No free dark spot for a Shrine near the Altar";
        }
    }

    /// <summary>True while the AI has no Shrine yet (finished or planned): everything else waits for it.</summary>
    private bool NeedsFirstShrine =>
        shrinePrefab != null && CountOwnBuildings(shrinePrefab.BuildingName) + CountPendingOrders(shrinePrefab) == 0;

    private int FreeWorkers()
    {
        int free = 0;

        for (int i = 0; i < workers.Count; i++)
        {
            if (!IsInRitual(workers[i]))
            {
                free++;
            }
        }

        return free;
    }

    private void HandleTotems()
    {
        if (totemPrefab == null || elapsed < nextTotemTime || CountRituals() >= maxRituals || !CanSpareWorker())
        {
            return;
        }

        int existing = CountOwnBuildings(totemPrefab.BuildingName) + CountPendingOrders(totemPrefab);

        // No Shrine yet: at most one totem, so the ash goes to the Shrine (no Shrine = no army).
        if (NeedsFirstShrine && existing >= maxTotemsBeforeShrine)
        {
            return;
        }

        // A Shrine but no Priest yet: the Priest comes first (no Priest = no command slots = no soldiers).
        if (!NeedsFirstShrine && CommandManager.Total(team) == 0)
        {
            return;
        }

        // More than one totem only once there is an army to protect them.
        if (existing >= 1 && CountSoldiers() + raiders.Count < soldiersPerExtraTotem * existing)
        {
            return;
        }

        if (existing >= maxTotems || !CanAffordWithReserve(totemPrefab))
        {
            return;
        }

        if (!TryFindTotemSpot(out Vector2Int cell))
        {
            return;
        }

        if (PlaceOrder(totemPrefab, cell))
        {
            nextTotemTime = elapsed + totemInterval;
            Log($"Summoning an {totemPrefab.BuildingName} ({existing + 1}/{maxTotems}).");
        }
    }

    // ---------- Night buildings (Charnel Pit, Veil Spire, Night Gate) ----------

    /// <summary>One night building per decision, once there is a Shrine and a Priest, in this order of need.</summary>
    private void HandleNightBuildings()
    {
        if (NeedsFirstShrine || CommandManager.Total(team) == 0 || CountRituals() >= maxRituals || !CanSpareWorker())
        {
            return;
        }

        if (TryCharnelPit() || TryVeilSpire())
        {
            return;
        }

        TryNightGate();
    }

    private bool TryCharnelPit()
    {
        if (charnelPitPrefab == null || elapsed < charnelPitAfterSeconds)
        {
            return false;
        }

        if (CountOwnBuildings(charnelPitPrefab.BuildingName) + CountPendingOrders(charnelPitPrefab) >= maxCharnelPits
            || !CanAffordWithReserve(charnelPitPrefab))
        {
            return false;
        }

        if (!BuildCondition.IsUnlocked(charnelPitPrefab, team))
        {
            return false;
        }

        // Where blood was spilled: the spot with the most recent deaths on our side of the map.
        BuildCondition rule = charnelPitPrefab.GetComponent<BuildCondition>();
        Vector3 center = altar.transform.position;

        if (rule != null && rule.Placement == PlacementRule.WhereBloodWasSpilled)
        {
            if (!MatchProgress.TryFindDeathHotspot(altar.transform.position, 35f, rule.PlacementDistance, team, false,
                    rule.PlacementAmount, out center))
            {
                return false;
            }
        }

        if (TryFindSpotNear(center, 0f, Mathf.Max(4f, rule != null ? rule.PlacementDistance * 0.7f : 9f), charnelPitPrefab, out Vector2Int cell)
            && PlaceOrder(charnelPitPrefab, cell))
        {
            Log($"Summoning a {charnelPitPrefab.BuildingName}.");
            return true;
        }

        return false;
    }

    private bool TryVeilSpire()
    {
        if (veilSpirePrefab == null || elapsed < veilSpiresAfterSeconds)
        {
            return false;
        }

        int existing = CountOwnBuildings(veilSpirePrefab.BuildingName) + CountPendingOrders(veilSpirePrefab);

        if (existing >= maxVeilSpires || !CanAffordWithReserve(veilSpirePrefab))
        {
            return false;
        }

        // On the side facing the map center (where attacks come from), a little to each side.
        Vector3 direction = DirectionToCenter();
        float side = (existing % 2 == 0 ? 1f : -1f) * (25f + 15f * (existing / 2));
        Vector3 aim = altar.transform.position + Quaternion.Euler(0f, 0f, side) * direction * 9f;

        if (TryFindSpotNear(aim, 0f, 3.5f, veilSpirePrefab, out Vector2Int cell) && PlaceOrder(veilSpirePrefab, cell))
        {
            Log($"Summoning a {veilSpirePrefab.BuildingName} ({existing + 1}/{maxVeilSpires}).");
            return true;
        }

        return false;
    }

    /// <summary>A pair: one gate near the Altar, one far forward toward the map center, both in darkness.</summary>
    private bool TryNightGate()
    {
        if (nightGatePrefab == null || maxNightGates <= 0 || elapsed < nightGatesAfterSeconds)
        {
            return false;
        }

        int existing = CountOwnBuildings(nightGatePrefab.BuildingName) + CountPendingOrders(nightGatePrefab);

        if (existing >= maxNightGates || !CanAffordWithReserve(nightGatePrefab))
        {
            return false;
        }

        Vector2Int cell;
        bool found;

        if (existing % 2 == 0)
        {
            found = TryFindSpotNear(altar.transform.position, 3f, 7f, nightGatePrefab, out cell);
        }
        else
        {
            MapGrid map = MapGrid.Instance;
            float toCenter = map != null ? Vector2.Distance(altar.transform.position, map.transform.position) : 20f;
            Vector3 aim = altar.transform.position + DirectionToCenter() * toCenter * forwardGateShare;
            found = TryFindSpotNear(aim, 0f, 6f, nightGatePrefab, out cell);
        }

        if (found && PlaceOrder(nightGatePrefab, cell))
        {
            Log($"Summoning a {nightGatePrefab.BuildingName} ({existing + 1}/{maxNightGates}).");
            return true;
        }

        return false;
    }

    private Vector3 DirectionToCenter()
    {
        MapGrid map = MapGrid.Instance;
        Vector3 direction = map != null ? map.transform.position - altar.transform.position : Vector3.right;
        direction.z = 0f;
        return direction.sqrMagnitude > 0.01f ? direction.normalized : Vector3.right;
    }

    private bool CanAffordWithReserve(Building prefab)
    {
        if (Resources == null || !Resources.CanAfford(prefab.Cost))
        {
            return false;
        }

        int ashCost = 0;

        for (int i = 0; i < prefab.Cost.Count; i++)
        {
            if (prefab.Cost[i].Type == ResourceType.Ash)
            {
                ashCost += prefab.Cost[i].Amount;
            }
        }

        return Ash - ashCost >= ashReserve;
    }

    private void PrepareForRitual(Unit worker)
    {
        EmberGatherer gatherer = worker.GetComponent<EmberGatherer>();

        if (gatherer != null)
        {
            gatherer.Cancel();
            snuffAssignments.Remove(gatherer);
        }

        AshSweeper sweeper = worker.GetComponent<AshSweeper>();

        if (sweeper != null)
        {
            sweeper.Cancel();
        }
    }

    private void HandleOssuary()
    {
        if (!useUpgrades || ossuaryPrefab == null)
        {
            debugUpgradeBuilding = "Off (no upgrades on this difficulty, or no Ossuary Prefab)";
            return;
        }

        int existing = CountOwnBuildings(ossuaryPrefab.BuildingName) + CountPendingOrders(ossuaryPrefab);

        if (existing >= 1)
        {
            debugUpgradeBuilding = "Has an Ossuary";
            return;
        }

        if (elapsed < ossuaryAfterSeconds)
        {
            debugUpgradeBuilding = $"Ossuary planned at {ossuaryAfterSeconds:0}s (now {elapsed:0}s)";
            return;
        }

        if (shrines.Count == 0)
        {
            debugUpgradeBuilding = "Waiting for a finished Shrine";
            return;
        }

        if (CountRituals() >= maxRituals || !CanSpareWorker())
        {
            debugUpgradeBuilding = "Waiting for a free Acolyte (another ritual is running)";
            return;
        }

        // The upgrade building comes before more soldiers: only the small army reserve is kept.
        if (Resources == null || !Resources.CanAfford(ossuaryPrefab.Cost) || Ash - AshCost(ossuaryPrefab.Cost) < armyAshReserve)
        {
            debugUpgradeBuilding = $"Saving up for the Ossuary ({CostFormatter.Missing(ossuaryPrefab.Cost, Resources)})";
            return;
        }

        if (TryFindSpotNear(altar.transform.position, shrineDistance.x, shrineDistance.y + 3f, ossuaryPrefab, out Vector2Int cell)
            && PlaceOrder(ossuaryPrefab, cell))
        {
            debugUpgradeBuilding = "Summoning an Ossuary";
            Log($"Summoning an {ossuaryPrefab.BuildingName}.");
        }
        else
        {
            debugUpgradeBuilding = "No free dark spot for the Ossuary near the Altar";
        }
    }

    // ---------- Acolyte safety ----------

    /// <summary>
    /// Acolytes out in the field that see an enemy soldier close by drop their job and run home to the Altar
    /// (the army defends there). After a while they're free for work again. Rituals are never abandoned.
    /// </summary>
    private void HandleAcolyteSafety()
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

            if (worker == null || IsFleeing(worker) || IsInRitual(worker))
            {
                continue;
            }

            // Already home: the militia and the army handle it there.
            if (Vector2.Distance(worker.transform.position, altar.transform.position) < 8f)
            {
                continue;
            }

            if (!SeesEnemySoldier(worker, acolyteFleeRadius))
            {
                continue;
            }

            EmberGatherer gatherer = worker.GetComponent<EmberGatherer>();

            if (gatherer != null)
            {
                gatherer.Cancel();
                snuffAssignments.Remove(gatherer);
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

            Vector2 offset = Random.insideUnitCircle * 2.5f;
            worker.MoveTo(altar.transform.position + new Vector3(offset.x, offset.y, 0f));
            fleeingUntil[worker] = elapsed + fleeDuration;
            Log("An Acolyte flees home.");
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

        for (int i = 0; i < workers.Count; i++)
        {
            Unit worker = workers[i];

            if (worker == null || Vector2.Distance(worker.transform.position, attackPoint) > militiaRadius)
            {
                continue;
            }

            Builder builder = worker.GetComponent<Builder>();
            Attacker attacker = worker.GetComponent<Attacker>();

            if (attacker == null || (builder != null && builder.IsBuilding) || IsInRitual(worker))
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

            attacker.Attack(target);
            called++;
        }

        if (called > 0)
        {
            Log($"The base is attacked! {called} workers take up arms.");
        }
    }

    /// <summary>The closest enemy unit near any of our buildings (only attacks on the base, not on workers out in the field).</summary>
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

    // ---------- Army ----------

    /// <summary>Ascends an Acolyte into an Eclipse Priest when command slots run short.</summary>
    private void HandlePriests()
    {
        bool hasShrine = shrines.Count > 0 || (shrinePrefab != null && CountOwnBuildings(shrinePrefab.BuildingName) > 0);

        if (!hasShrine)
        {
            debugPriests = "Waiting for a Shrine";
            return;
        }

        if (CommandManager.HasRoom(team, 2))
        {
            debugPriests = $"Enough command slots ({CommandManager.Used(team)}/{CommandManager.Total(team)})";
            return;
        }

        int priests = 0;

        for (int i = 0; i < army.Count; i++)
        {
            if (army[i] != null && army[i].GetComponent<Commander>() != null)
            {
                priests++;
            }
        }

        for (int i = 0; i < workers.Count; i++)
        {
            if (IsAscending(workers[i]))
            {
                // One rite at a time.
                debugPriests = "An Acolyte is ascending";
                return;
            }
        }

        // The first Priest only needs one Acolyte to spare; later ones wait for a healthier economy.
        bool canSpare = priests == 0 ? FreeWorkers() >= 2 : CanSpareWorker() && workers.Count >= workersBeforeArmy;

        if (priests >= maxPriests)
        {
            debugPriests = $"Has {priests}/{maxPriests} Priests";
            return;
        }

        if (!canSpare)
        {
            debugPriests = "Waiting for enough Acolytes to spare one";
            return;
        }

        // An idle (or else any free) Acolyte close to the Altar, standing in darkness.
        Unit best = null;
        float bestScore = float.MaxValue;
        LightGrid lightGrid = LightGrid.Instance;
        Unit nearestLit = null;
        float nearestLitDistance = float.MaxValue;
        int notReady = 0;
        int inRitual = 0;
        int inLight = 0;

        for (int i = 0; i < workers.Count; i++)
        {
            Unit worker = workers[i];
            Ascend ascend = worker.GetComponent<Ascend>();

            if (ascend == null)
            {
                continue;
            }

            if (IsInRitual(worker))
            {
                inRitual++;
                continue;
            }

            if (!ascend.IsReady)
            {
                notReady++;
                continue;
            }

            if (lightGrid != null && lightGrid.IsLitAtWorld(worker.transform.position))
            {
                // Remember the closest one: it can walk into the dark.
                inLight++;
                float distance = Vector2.Distance(worker.transform.position, altar.transform.position);

                if (distance < nearestLitDistance)
                {
                    nearestLitDistance = distance;
                    nearestLit = worker;
                }

                continue;
            }

            float score = Vector2.Distance(worker.transform.position, altar.transform.position) + (IsIdle(worker) ? 0f : 4f);

            if (score < bestScore)
            {
                bestScore = score;
                best = worker;
            }
        }

        if (best == null)
        {
            Ascend sample = null;

            for (int i = 0; i < workers.Count && sample == null; i++)
            {
                sample = workers[i].GetComponent<Ascend>();
            }

            if (sample == null)
            {
                debugPriests = "The Acolytes have no Ascend ability: add Ascend to the Acolyte prefab";
            }
            else if (!sample.HasPriestPrefab)
            {
                debugPriests = "The Acolyte's Ascend has no Priest Prefab: assign the Eclipse Priest on the Acolyte prefab";
            }
            else if (Resources != null && !Resources.CanAfford(sample.Cost))
            {
                debugPriests = $"Saving up to ascend a Priest ({CostFormatter.Missing(sample.Cost, Resources)})";
            }
            else if (nearestLit != null && TryWalkIntoDarkness(nearestLit))
            {
                debugPriests = "An Acolyte walks into the dark to ascend";
            }
            else if (LightGrid.ForceAllLit)
            {
                debugPriests = "Waiting: the Sunblaze lights everything";
            }
            else
            {
                debugPriests = $"No Acolyte can ascend (in light: {inLight}, not ready: {notReady}, in rituals: {inRitual}; check Ascend's Priest Prefab)";
            }

            return;
        }

        PrepareForRitual(best);

        if (best.GetComponent<Ascend>().TryActivate())
        {
            debugPriests = "Ascending a Priest";
            Log($"An Acolyte ascends to become an {priestUnitName} ({priests + 1}/{maxPriests}).");
        }
    }

    /// <summary>Sends an Acolyte standing in light to the nearest dark ground near the Altar (to ascend there).</summary>
    private bool TryWalkIntoDarkness(Unit worker)
    {
        MapGrid map = MapGrid.Instance;
        LightGrid lightGrid = LightGrid.Instance;

        if (map == null || lightGrid == null || LightGrid.ForceAllLit)
        {
            return false;
        }

        Vector3 from = altar.transform.position;

        for (int ring = 2; ring <= 14; ring += 2)
        {
            for (int step = 0; step < 12; step++)
            {
                float angle = step * Mathf.PI * 2f / 12f;
                Vector3 point = from + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * ring;
                Vector2Int cell = map.WorldToCell(point);

                if (!map.IsInside(cell) || !GridPathfinder.IsWalkable(map, cell) || lightGrid.IsLit(cell))
                {
                    continue;
                }

                PrepareForRitual(worker);
                worker.MoveTo(map.CellToWorldCenter(cell));
                return true;
            }
        }

        return false;
    }

    private void TrainSoldiers()
    {
        if (shrines.Count == 0 || Resources == null)
        {
            return;
        }

        // Almost no workers left: rebuild the economy first, or the AI starves.
        if (workers.Count < 2)
        {
            return;
        }

        // Saving up for the Ossuary: hold back on soldiers until it's placed, but at most a minute
        // (it may need a resource the AI can't get right now).
        bool savingUp = debugUpgradeBuilding != null && debugUpgradeBuilding.StartsWith("Saving up");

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

        for (int i = 0; i < shrines.Count; i++)
        {
            UnitProducer shrine = shrines[i];

            if (shrine.QueueCount >= maxSoldiersInQueue || !CommandManager.HasRoom(team, 1))
            {
                continue;
            }

            List<string> wanted = SoldierTypesByNeed();

            for (int w = 0; w < wanted.Count; w++)
            {
                ProducibleUnit soldier = shrine.FindUnit(wanted[w]);

                if (soldier == null || !CommandManager.HasRoom(team, soldier.CommandSlotCost))
                {
                    continue;
                }

                // Keep ash for Acolytes; wait for the wanted type instead of buying a cheaper one.
                if (!Resources.CanAfford(soldier.Cost) || Ash - AshCost(soldier.Cost) < armyAshReserve)
                {
                    break;
                }

                if (shrine.TryQueue(soldier))
                {
                    Log($"Training a {soldier.DisplayName}.");

                    if (SameName(soldier.DisplayName, snufferUnitName))
                    {
                        snuffersQueued++;
                    }
                }

                break;
            }
        }
    }

    /// <summary>Soldier types sorted by how far each is below its wanted share (most needed first).</summary>
    private List<string> SoldierTypesByNeed()
    {
        float wantKnight = Mathf.Max(0f, 1f - shadebladeShare - hexerShare - snufferShare);
        var wants = new Dictionary<string, float>
        {
            { knightUnitName, wantKnight },
            { shadebladeUnitName, shadebladeShare },
            { hexerUnitName, hexerShare },
            { snufferUnitName, snufferShare }
        };

        var counts = new Dictionary<string, int>();
        int total = 0;

        foreach (string type in wants.Keys)
        {
            counts[type] = 0;
        }

        for (int i = 0; i < army.Count; i++)
        {
            Unit unit = army[i];

            if (unit == null || unit.GetComponent<Commander>() != null)
            {
                continue;
            }

            foreach (string type in wants.Keys)
            {
                if (SameName(unit.UnitName, type))
                {
                    counts[type]++;
                    total++;
                    break;
                }
            }
        }

        var types = new List<string>(wants.Keys);
        // Snuffers raiding on their own count too.
        counts[snufferUnitName] += raiders.Count;
        total += raiders.Count;

        types.Sort((a, b) =>
        {
            float needA = wants[a] - (total > 0 ? counts[a] / (float)total : 0f);
            float needB = wants[b] - (total > 0 ? counts[b] / (float)total : 0f);
            return needB.CompareTo(needA);
        });

        // The first few soldiers of the match are Snuffers (only once: lost Snuffers are replaced by the shares, not first).
        if (snuffersQueued < minSnuffers)
        {
            types.Remove(snufferUnitName);
            types.Insert(0, snufferUnitName);
        }

        return types;
    }

    /// <summary>Researches the Ossuary upgrade that helps the most of its units and buildings.</summary>
    private void HandleResearch()
    {
        if (!useUpgrades)
        {
            debugResearch = "Off";
            return;
        }

        if (researchers.Count == 0)
        {
            debugResearch = "No Ossuary yet";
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

                if (!researcher.CanResearch(option) || Ash - AshCost(option.Cost) < ashReserve)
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

    private void HandleArmy()
    {
        Vector3 rally = RallyPoint();
        altar.SetRallyPointSilently(rally);

        for (int i = 0; i < shrines.Count; i++)
        {
            shrines[i].SetRallyPointSilently(rally);
        }

        reorderTimer -= thinkInterval;
        bool reorderNow = reorderTimer <= 0f;

        if (reorderNow)
        {
            reorderTimer = reorderInterval;
        }

        int soldiers = CountSoldiers();
        debugArmy = $"{soldiers} soldiers (attack at {currentAttackSize}), next attack in {Mathf.Max(0f, nextAttackTime - elapsed):0}s";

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
                Log("Threat gone. Regrouping.");
                SendArmy(rally, true);
                break;

            case ArmyState.Gathering:
                if (soldiers >= currentAttackSize && elapsed >= nextAttackTime && TryFindAttackTarget(out attackTarget))
                {
                    armyState = ArmyState.Attacking;
                    armySizeAtLaunch = soldiers;
                    currentAttackSize = Mathf.Min(maxAttackArmySize, currentAttackSize + attackSizeGrowth);
                    Log($"The night advances: attacking with {soldiers} soldiers!");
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
                    Log("The attack failed. Falling back into the dark.");
                    SendArmy(rally, true);
                    break;
                }

                if (reorderNow && TryFindAttackTarget(out attackTarget))
                {
                    // The target may be gone: move on to the next. New units join the attack.
                    SendIdleArmyTo(attackTarget, 2f);
                }

                break;
        }

        debugArmyState = armyState.ToString();
    }

    // ---------- Snuffer raids ----------

    /// <summary>
    /// Every Snuffer works on its own enemy beacon: drain it, wait in the dark just outside its light while
    /// Snuff recovers, drain again; move on when it's burnt out. Without beacons, Snuffers join the army.
    /// </summary>
    private void HandleSnufferRaids()
    {
        enemyBeacons.Clear();

        foreach (BeaconFuel beacon in FindObjectsByType<BeaconFuel>())
        {
            if (beacon != null && beacon.isActiveAndEnabled && !beacon.IsEmpty && IsEnemy(beacon))
            {
                enemyBeacons.Add(beacon);
            }
        }

        // Forget dead raiders and burnt-out targets.
        var stale = new List<Unit>();

        foreach (var pair in raidTargets)
        {
            if (pair.Key == null || pair.Value == null || pair.Value.IsEmpty || !raiders.Contains(pair.Key))
            {
                stale.Add(pair.Key);
            }
        }

        foreach (Unit unit in stale)
        {
            raidTargets.Remove(unit);
        }

        // Early on, Snuffers stay with the army; raids start later and only in pairs or more.
        if (elapsed < raidsStartAt || raiders.Count < 2)
        {
            army.AddRange(raiders);
            debugRaids = elapsed < raidsStartAt
                ? $"Raids start at {raidsStartAt:0}s: {raiders.Count} Snuffers wait with the army"
                : $"Waiting for a second Snuffer before raiding ({raiders.Count})";
            raiders.Clear();
            return;
        }

        if (enemyBeacons.Count == 0)
        {
            // Nothing to snuff: fight with the army instead.
            army.AddRange(raiders);
            debugRaids = raiders.Count > 0 ? $"No enemy beacons: {raiders.Count} Snuffers fight with the army" : "No Snuffers";
            raiders.Clear();
            return;
        }

        int draining = 0;

        for (int i = 0; i < raiders.Count; i++)
        {
            Unit snuffer = raiders[i];
            Snuff snuff = snuffer.GetComponent<Snuff>();

            if (snuff == null)
            {
                continue;
            }

            // Already walking to a beacon or draining it.
            if (snuff.IsChanneling)
            {
                draining++;
                continue;
            }

            if (!raidTargets.TryGetValue(snuffer, out BeaconFuel target) || target == null)
            {
                target = PickBeaconFor(snuffer);

                if (target == null)
                {
                    continue;
                }

                raidTargets[snuffer] = target;
            }

            if (snuff.IsReady)
            {
                if (snuff.TryActivateAt(target.transform.position))
                {
                    draining++;
                }

                continue;
            }

            // Snuff is recovering: wait in the dark just outside the beacon's light.
            WaitNearBeacon(snuffer, target);
        }

        debugRaids = $"{raiders.Count} Snuffers raiding {enemyBeacons.Count} enemy beacons ({draining} draining)";
    }

    /// <summary>The enemy beacon with the fewest Snuffers on it, closest to this Snuffer.</summary>
    private BeaconFuel PickBeaconFor(Unit snuffer)
    {
        BeaconFuel best = null;
        float bestScore = float.MaxValue;

        for (int i = 0; i < enemyBeacons.Count; i++)
        {
            BeaconFuel beacon = enemyBeacons[i];
            int assigned = 0;

            foreach (var pair in raidTargets)
            {
                if (pair.Value == beacon)
                {
                    assigned++;
                }
            }

            if (assigned >= snuffersPerBeacon)
            {
                continue;
            }

            // Spread out first, then go for the closest; fuller beacons are worth more.
            float score = Vector2.Distance(snuffer.transform.position, beacon.transform.position)
                          + assigned * 10f - beacon.FuelRatio * 5f;

            if (score < bestScore)
            {
                bestScore = score;
                best = beacon;
            }
        }

        return best;
    }

    private void WaitNearBeacon(Unit snuffer, BeaconFuel beacon)
    {
        LightSource light = beacon.GetComponent<LightSource>();
        float lightRadius = light != null ? light.Radius : 4f;

        Vector3 away = snuffer.transform.position - beacon.transform.position;
        away.z = 0f;

        if (away.sqrMagnitude < 0.01f)
        {
            away = (altar.transform.position - beacon.transform.position);
            away.z = 0f;
        }

        Vector3 spot = beacon.transform.position + away.normalized * (lightRadius + 1.5f);

        if (Vector2.Distance(snuffer.transform.position, spot) <= 1.5f || snuffer.IsMoving)
        {
            return;
        }

        Attacker attacker = snuffer.GetComponent<Attacker>();

        if (attacker != null)
        {
            // A plain move: don't get drawn into fights on the way.
            attacker.OnMoveCommand();
        }

        snuffer.MoveTo(spot);
    }

    private int CountSoldiers()
    {
        int count = 0;

        for (int i = 0; i < army.Count; i++)
        {
            if (army[i] != null && army[i].GetComponent<Commander>() == null)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Attack-moves the army (Priests included, so their shroud covers it). 'everyone' false = only idle units.</summary>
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

            // Priests follow a few steps behind (a plain move: they don't run into the front line).
            // They are the army's command slots and its shroud: losing one costs the whole army's growth.
            if (unit.GetComponent<Commander>() != null)
            {
                Vector3 back = altar.transform.position - point;
                back.z = 0f;
                Vector3 behind = point + (back.sqrMagnitude > 0.01f ? back.normalized : Vector3.zero) * priestTrailDistance;
                attacker.OnMoveCommand();
                unit.MoveTo(behind);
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

            if (unit.GetComponent<Commander>() != null)
            {
                // Priests stay a few steps behind the point.
                Vector3 back = altar.transform.position - point;
                back.z = 0f;
                Vector3 behind = point + (back.sqrMagnitude > 0.01f ? back.normalized : Vector3.zero) * priestTrailDistance;

                if (Vector2.Distance(unit.transform.position, behind) > closeEnough)
                {
                    attacker.OnMoveCommand();
                    unit.MoveTo(behind);
                }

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

    /// <summary>A Snuffer draining a beacon or a Hexer chanting shouldn't be pulled away.</summary>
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

    private Vector3 RallyPoint()
    {
        Vector3 basePosition = altar.transform.position;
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

    /// <summary>The closest enemy unit near any of our buildings, or null.</summary>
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

            // Enemy soldiers hunting our Acolytes count too.
            if (candidate.GetComponent<Attacker>() == null || candidate.GetComponent<Builder>() != null)
            {
                continue;
            }

            for (int w = 0; w < workers.Count; w++)
            {
                // Only Acolytes near home: the army doesn't run across the map, one by one, for a lone Acolyte.
                if (workers[w] == null || DistanceToNearestOwnBuilding(workers[w].transform.position) > defendRadius)
                {
                    continue;
                }

                float distance = Vector2.Distance(candidate.transform.position, workers[w].transform.position);

                if (distance <= 6f && distance < closestDistance)
                {
                    closestDistance = distance;
                    closest = candidate;
                }
            }
        }

        return closest;
    }

    /// <summary>
    /// The enemy building closest to our base, preferring lights (beacons): snuffing the enemy's light
    /// shrinks where it can build and opens the way for the night.
    /// </summary>
    private bool TryFindAttackTarget(out Vector3 target)
    {
        target = default;
        Building best = null;
        float bestScore = float.MaxValue;
        Vector3 basePosition = altar.transform.position;

        foreach (Building building in FindObjectsByType<Building>())
        {
            if (building == null || !IsEnemy(building))
            {
                continue;
            }

            float score = Vector2.Distance(building.transform.position, basePosition);

            if (building.GetComponent<LightSource>() != null)
            {
                score -= 8f;
            }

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

    /// <summary>Belongs to a team this AI fights (the AI object itself has no team marker, so its 'team' field decides).</summary>
    private bool IsEnemy(Component other)
    {
        TeamId otherTeam = Team.Of(other);
        return otherTeam != team && otherTeam != TeamId.Neutral;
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

    // ---------- Ash and Umbra ----------

    /// <summary>Ash comes first: make sure enough Acolytes sweep (idle ones, then snuffers).</summary>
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

                if (IsInRitual(worker) || IsSweeping(worker) || IsFleeing(worker))
                {
                    continue;
                }

                // First pass: idle Acolytes only. Second pass: pull snuffers too.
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
                    snuffAssignments.Remove(gatherer);
                }

                sweeper.StartSweeping(area);
                sweepers++;
            }
        }
    }

    private void HandleSnuffing()
    {
        var shards = EmberShard.All;

        if (shards.Count == 0)
        {
            return;
        }

        Building[] allBuildings = FindObjectsByType<Building>();

        for (int i = 0; i < workers.Count; i++)
        {
            Unit worker = workers[i];
            AshSweeper idleSweeper = worker.GetComponent<AshSweeper>();

            // Idle, or sweeping but finding no ash: go snuffing instead.
            if (!IsIdle(worker) && !(idleSweeper != null && idleSweeper.IsWaitingForAsh && !IsInRitual(worker)))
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

                // Shards guarded by hollows wait until the camp is cleared (Acolytes would only die there).
                if (shard == null || shard.IsDepleted || CountSnuffersOn(shard) >= maxWorkersPerShard
                    || HollowCamp.AnyNear(shard.transform.position, 8f))
                {
                    continue;
                }

                if (maxShardDistance > 0f && DistanceToNearestOwnBuilding(shard.transform.position) > maxShardDistance)
                {
                    continue;
                }

                // Shards right under the enemy's buildings are a trap for Acolytes.
                if (NearEnemyBuilding(shard.transform.position, allBuildings, 8f))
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
                gatherer.StartGather(best);
                snuffAssignments[gatherer] = best;
                Log("Sending an Acolyte to snuff an ember shard.");
            }
        }
    }

    /// <summary>Everyone left over sweeps ash.</summary>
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

    private int CountSnuffersOn(EmberShard shard)
    {
        int count = 0;

        foreach (var pair in snuffAssignments)
        {
            if (pair.Value == shard)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>A spot behind the base (away from the map center).</summary>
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
        AshSweeper.MoveToCloserArea(workers, cachedAshArea, altar.transform.position);
        return cachedAshArea;
    }

    private Vector3 FindRichestAshArea()
    {
        Vector3 basePosition = altar.transform.position;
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

    // ---------- Placement ----------

    private bool PlaceOrder(Building prefab, Vector2Int cell)
    {
        // Not earned yet (BuildCondition): same rule as for the player.
        if (!BuildCondition.IsUnlocked(prefab, team))
        {
            return false;
        }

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

        PrepareForRitual(worker);

        // No marker: the player shouldn't see the AI's plans.
        BuildOrder order = new BuildOrder(prefab, cell, position, null, team);
        worker.GetComponent<Builder>().AssignOrder(order, false);
        myOrders.Add(order);
        return true;
    }

    /// <summary>Spreads outward: a dark spot some distance from its buildings, toward the map center, away from other totems.</summary>
    private bool TryFindTotemSpot(out Vector2Int bestCell)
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

        for (int b = 0; b < ownBuildings.Count; b++)
        {
            Building anchor = ownBuildings[b];

            if (anchor == null || !anchor.IsConstructed)
            {
                continue;
            }

            for (int step = 0; step < 12; step++)
            {
                float angle = step * 30f * Mathf.Deg2Rad + Random.Range(-0.2f, 0.2f);
                float distance = Random.Range(totemDistance.x, totemDistance.y);
                Vector3 point = anchor.transform.position + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * distance;
                Vector2Int cell = map.WorldToCell(point);

                if (!IsValidSpot(cell, totemPrefab) || TooCloseToTotem(map.CellToWorldCenter(cell)))
                {
                    continue;
                }

                // Toward the map center (where the fights and ember falls are), with a little randomness.
                float score = Vector2.Distance(map.CellToWorldCenter(cell), mapCenter) + Random.Range(0f, 3f);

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

    private bool TooCloseToTotem(Vector3 position)
    {
        for (int i = 0; i < ownBuildings.Count; i++)
        {
            Building building = ownBuildings[i];

            if (building != null && building.BuildingName == totemPrefab.BuildingName
                && Vector2.Distance(building.transform.position, position) < totemSpacing)
            {
                return true;
            }
        }

        for (int i = 0; i < myOrders.Count; i++)
        {
            if (myOrders[i].Prefab == totemPrefab && Vector2.Distance(myOrders[i].Position, position) < totemSpacing)
            {
                return true;
            }
        }

        return false;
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

    /// <summary>Same rules as the player (dark, free, walkable), plus edge margin and a free ring around it.</summary>
    private bool IsValidSpot(Vector2Int centerCell, Building prefab)
    {
        MapGrid map = MapGrid.Instance;

        if (map == null || LightGrid.Instance == null)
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

        Vector2Int padded = new Vector2Int(prefab.Footprint.x + 2, prefab.Footprint.y + 2);
        List<Vector2Int> ring = BuildOrder.FootprintCells(centerCell, padded);

        for (int i = 0; i < ring.Count; i++)
        {
            GridCell cell = map.GetCell(ring[i]);

            // Also stay out of light right next to it, so the ritual isn't stalled at once.
            if (cell != null && (cell.Occupied || BuildOrder.IsCellPending(ring[i]) || !BuildRules.Allows(team, ring[i])))
            {
                return false;
            }
        }

        return true;
    }

    // ---------- Helpers ----------

    private UnitProducer FindAltar()
    {
        foreach (Building building in FindObjectsByType<Building>())
        {
            if (building != null && Team.Of(building) == team
                && string.Equals(building.BuildingName.Trim(), mainBuildingName.Trim(), System.StringComparison.OrdinalIgnoreCase))
            {
                return building.GetComponent<UnitProducer>();
            }
        }

        return null;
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
            if (ownBuildings[i] != null && ownBuildings[i].BuildingName == buildingName)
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

    private void SetStatus(string status)
    {
        debugStatus = status;
    }

    private void Log(string message)
    {
        if (logDecisions)
        {
            Debug.Log($"[Cult AI] {message}");
        }
    }
}