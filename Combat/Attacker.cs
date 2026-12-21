using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lets a unit fight. Works for melee (short range) and ranged (projectiles).
/// - Attack(target): chase and attack a specific enemy.
/// - AttackMove(point): walk to a point, fighting any enemy met on the way.
/// - HoldPosition(): stand still and only attack enemies already in range (no chasing).
/// - Patrol(point): walk back and forth between here and the point, fighting anything met on the way.
/// - Idle units automatically attack enemies that come close.
/// - A normal move order ignores enemies until the unit arrives.
/// - Deals bonus damage while inside a friendly commander's light (e.g. a Lantern Captain).
/// - Optional bonus damage against buildings, and an optional cavalry charge:
///   after running a distance without stopping, the next hit deals bonus damage.
/// - Rally (from a Lantern Captain's Rally Light): more damage and faster attacks for a while.
/// - Waits while one of the unit's abilities is channeling (e.g. a Volley winding up, a Trample charge).
/// - Workers (units with Builder, Refueler, EmberGatherer, AshSweeper or Repairer) don't start fights on their own,
///   but when they are hit, they drop their job (not a building or ritual) and fight back. Ordered attacks still work.
/// - Cult: a Dread Knight (DarkStrength) hits harder in darkness; a Shadeblade (Ambush) deals double damage
///   with its first strike out of the dark; Cursed units are blinded and notice enemies much later.
/// Attach to soldiers (and workers, with low damage) together with Unit and Health.
/// </summary>
[RequireComponent(typeof(Unit))]
public class Attacker : MonoBehaviour
{
    [Header("Attack")]
    [SerializeField] private float damage = 10f;

    [Tooltip("Distance from the target's edge at which the unit can attack.")]
    [SerializeField] private float attackRange = 0.5f;

    [Tooltip("Seconds between attacks.")]
    [SerializeField] private float attackCooldown = 1f;

    [Tooltip("Idle units automatically attack enemies within this distance.")]
    [SerializeField] private float aggroRange = 5f;

    [Header("Bonus Damage")]
    [Tooltip("Extra damage against buildings (1 = +100%, so double damage).")]
    [SerializeField] private float bonusVsBuildings = 0f;

    [Header("Charge (optional)")]
    [Tooltip("After running a distance without stopping, the next hit deals bonus damage (cavalry).")]
    [SerializeField] private bool hasCharge = false;

    [Tooltip("Distance the unit must run without stopping to charge up.")]
    [SerializeField] private float chargeDistance = 3f;

    [Tooltip("Extra damage of a charged hit (1.5 = +150%).")]
    [SerializeField] private float chargeBonus = 1.5f;

    [Tooltip("Standing still this long loses the charge.")]
    [SerializeField] private float chargeLossDelay = 0.4f;

    [Header("Commander Light")]
    [Tooltip("Extra damage while inside a friendly commander's light (0.25 = +25%).")]
    [SerializeField] private float commanderLightBonus = 0.25f;

    [Header("Ranged (optional)")]
    [SerializeField] private bool isRanged = false;
    [SerializeField] private float projectileSpeed = 12f;
    [SerializeField] private Color projectileColor = new Color(1f, 0.85f, 0.5f, 1f);
    [SerializeField] private Vector2 projectileSize = new Vector2(0.35f, 0.06f);

    [Header("Self-Defense (workers)")]
    [Tooltip("Busy workers drop their job and fight back when they're hit (not while building or performing a ritual).")]
    [SerializeField] private bool fightBackWhenHit = true;

    [Tooltip("Seconds a worker keeps defending itself after the last hit.")]
    [SerializeField] private float fightBackDuration = 6f;

    [Tooltip("Ticked = idle workers attack enemies that come close, like soldiers. Unticked = they only fight when hit or ordered.")]
    [SerializeField] private bool workersAutoAttack = false;

    [Header("Chasing")]
    [Tooltip("How often a chasing unit updates its path to a moving target.")]
    [SerializeField] private float repathInterval = 0.4f;

    [Tooltip("Auto-acquired targets are dropped when they get this many times the aggro range away.")]
    [SerializeField] private float leashMultiplier = 2f;

    private static readonly List<Health> nearby = new List<Health>();

    private Unit unit;
    private Builder builder;
    private Refueler refueler;
    private EmberGatherer gatherer;
    private AshSweeper sweeper;
    private Repairer repairer;
    private UnitAbility[] abilities;
    private DarkStrength darkStrength;
    private Ambush ambush;

    private float rallyUntil;
    private float fightingBackUntil;
    private Health health;
    private float rallyDamageBonus;
    private float rallySpeedBonus;

    private Health target;
    private bool targetWasOrdered;
    private bool isAttackMoving;
    private Vector3 attackMovePoint;
    private bool isPlainMoving;

    private bool isHolding;
    private bool isPatrolling;
    private Vector3 patrolStart;
    private Vector3 patrolEnd;
    private float patrolTurnTimer;

    private float cooldownTimer;
    private float repathTimer;
    private float acquireTimer;

    private float chargeRun;
    private float stillTimer;
    private Vector3 lastPosition;

    public Health Target => target;
    public float AttackRange => attackRange;

    /// <summary>Damage per hit as set on the prefab (no upgrades or bonuses). For tooltips.</summary>
    public float BaseDamage => damage;

    /// <summary>Seconds between attacks as set on the prefab. For tooltips.</summary>
    public float BaseAttackCooldown => attackCooldown;

    /// <summary>Does this unit shoot (projectiles) instead of fighting in melee?</summary>
    public bool IsRanged => isRanged;

    /// <summary>Multiplies the aggro range (e.g. 0.4 while blinded by a Curse). 1 = normal.</summary>
    public float AggroMultiplier { get; set; } = 1f;

    /// <summary>Standing still and only fighting enemies in range.</summary>
    public bool IsHolding => isHolding;

    /// <summary>Walking back and forth between two points.</summary>
    public bool IsPatrolling => isPatrolling;

    /// <summary>Does this unit have a charge attack (cavalry)?</summary>
    public bool HasCharge => hasCharge;

    /// <summary>Is the next hit a charged hit?</summary>
    public bool IsChargeReady => hasCharge && chargeRun >= ChargeDistance;

    /// <summary>Run needed for a charge, shortened by upgrades (e.g. Brass Hearts).</summary>
    public float ChargeDistance => Mathf.Max(0.5f, chargeDistance - Upgrades.GetBonus(this, UpgradeEffect.ChargeDistance));

    /// <summary>Damage per hit right now, including upgrades and the commander light bonus.</summary>
    public float CurrentDamage
    {
        get
        {
            float baseDamage = damage + Upgrades.GetBonus(this, UpgradeEffect.Damage);

            if (Commander.IsInFriendlyCommanderLight(this))
            {
                baseDamage *= 1f + commanderLightBonus;
            }

            if (darkStrength != null)
            {
                baseDamage *= darkStrength.DamageMultiplier;
            }

            return IsRallied ? baseDamage * (1f + rallyDamageBonus) : baseDamage;
        }
    }

    /// <summary>Is this unit busy building, refueling, mining, sweeping or repairing? Then it doesn't fight.</summary>
    public bool IsBusyWithWork =>
        (builder != null && builder.IsBuilding)
        || (refueler != null && refueler.IsRefueling)
        || (gatherer != null && gatherer.IsGathering)
        || (sweeper != null && sweeper.IsSweeping)
        || (repairer != null && repairer.IsRepairing);

    /// <summary>Is a Rally Light bonus active on this unit?</summary>
    public bool IsRallied => Time.time < rallyUntil;

    /// <summary>Gives this unit a temporary rally bonus (0.3 = +30%). A stronger or longer rally replaces a weaker one.</summary>
    public void ApplyRally(float damageBonus, float attackSpeedBonus, float duration)
    {
        if (IsRallied)
        {
            rallyDamageBonus = Mathf.Max(rallyDamageBonus, damageBonus);
            rallySpeedBonus = Mathf.Max(rallySpeedBonus, attackSpeedBonus);
            rallyUntil = Mathf.Max(rallyUntil, Time.time + duration);
            return;
        }

        rallyDamageBonus = damageBonus;
        rallySpeedBonus = attackSpeedBonus;
        rallyUntil = Time.time + duration;
    }

    private void Awake()
    {
        unit = GetComponent<Unit>();
        builder = GetComponent<Builder>();
        refueler = GetComponent<Refueler>();
        gatherer = GetComponent<EmberGatherer>();
        sweeper = GetComponent<AshSweeper>();
        repairer = GetComponent<Repairer>();
        abilities = GetComponents<UnitAbility>();
        health = GetComponent<Health>();
        darkStrength = GetComponent<DarkStrength>();
        ambush = GetComponent<Ambush>();
        lastPosition = transform.position;

        // Spread target searches over different frames, so 100 units don't all search on the same frame.
        acquireTimer = Random.Range(0f, 0.25f);
    }

    private void OnEnable()
    {
        if (health != null)
        {
            health.HitTaken += OnHitTaken;
        }
    }

    private void OnDisable()
    {
        if (health != null)
        {
            health.HitTaken -= OnHitTaken;
        }
    }

    /// <summary>A busy worker that gets hit drops its job and defends itself.</summary>
    private void OnHitTaken(float damage, bool ranged)
    {
        if (!fightBackWhenHit || !IsBusyWithWork)
        {
            if (fightingBackUntil > Time.time)
            {
                fightingBackUntil = Time.time + fightBackDuration;
            }

            return;
        }

        // Buildings and rituals are not dropped.
        if (builder != null && builder.IsBuilding)
        {
            return;
        }

        if (gatherer != null)
        {
            gatherer.Cancel();
        }

        if (sweeper != null)
        {
            sweeper.Cancel();
        }

        if (refueler != null && refueler.IsRefueling)
        {
            refueler.Cancel();
        }

        if (repairer != null && repairer.IsRepairing)
        {
            repairer.Cancel();
        }

        fightingBackUntil = Time.time + fightBackDuration;
        isPlainMoving = false;
        acquireTimer = 0f;
        unit.Stop();
    }

    /// <summary>True for a few seconds after a worker was hit and started fighting back.</summary>
    public bool IsFightingBack => Time.time < fightingBackUntil;

    private void Update()
    {
        cooldownTimer -= Time.deltaTime;
        patrolTurnTimer -= Time.deltaTime;
        TrackCharge();

        // An ability is winding up or charging: it controls the unit for now.
        if (UnitAbility.IsAnyChanneling(abilities))
        {
            return;
        }

        // Workers with a job leave fighting to the soldiers.
        if (IsBusyWithWork)
        {
            target = null;
            targetWasOrdered = false;
            isAttackMoving = false;
            return;
        }

        // Normal move order: ignore enemies until we arrive.
        if (isPlainMoving)
        {
            if (unit.IsMoving)
            {
                return;
            }

            isPlainMoving = false;
        }

        // Target died or was destroyed.
        if (target != null && target.IsDead)
        {
            target = null;
        }

        if (target == null)
        {
            targetWasOrdered = false;

            // Workers don't start fights on their own (enemy workers would otherwise brawl at every shard);
            // they fight when hit, when ordered, or when sent with attack-move / hold / patrol.
            if (builder != null && !workersAutoAttack && !IsFightingBack && !isAttackMoving && !isHolding)
            {
                return;
            }

            AcquireTarget();

            if (target == null)
            {
                if (isAttackMoving && !unit.IsMoving)
                {
                    if (isPatrolling)
                    {
                        // Reached one end of the patrol: turn around.
                        TurnPatrol();
                    }
                    else
                    {
                        // Attack-move finished: reached the point with nothing left to fight.
                        isAttackMoving = false;
                    }
                }

                return;
            }
        }

        EngageTarget();
    }

    /// <summary>Orders this unit to attack a specific target.</summary>
    public void Attack(Health newTarget)
    {
        if (newTarget == null || newTarget.IsDead || !Team.AreEnemies(this, newTarget))
        {
            return;
        }

        target = newTarget;
        targetWasOrdered = true;
        isAttackMoving = false;
        isPlainMoving = false;
        isHolding = false;
        isPatrolling = false;
        repathTimer = 0f;
    }

    /// <summary>Walks to a point and fights any enemy met on the way.</summary>
    public void AttackMove(Vector3 point)
    {
        target = null;
        targetWasOrdered = false;
        isAttackMoving = true;
        isPlainMoving = false;
        isHolding = false;
        isPatrolling = false;
        attackMovePoint = point;
        unit.MoveTo(point);
    }

    /// <summary>Stops and holds this spot: attacks enemies in range, but never chases them.</summary>
    public void HoldPosition()
    {
        StopAll();
        isHolding = true;
    }

    /// <summary>Walks back and forth between the current position and the point, attacking enemies on the way.</summary>
    public void Patrol(Vector3 point)
    {
        AttackMove(point);
        isPatrolling = true;
        patrolStart = transform.position;
        patrolEnd = point;
        patrolTurnTimer = 0f;
    }

    private void TurnPatrol()
    {
        // Small delay, so an unreachable point doesn't make the unit turn every frame.
        if (patrolTurnTimer > 0f)
        {
            return;
        }

        patrolTurnTimer = 0.5f;
        bool headingToEnd = Vector2.Distance(attackMovePoint, patrolEnd) < 0.01f;
        attackMovePoint = headingToEnd ? patrolStart : patrolEnd;
        unit.MoveTo(attackMovePoint);
    }

    /// <summary>Call when the player gives a normal move order: ignore enemies until arrival.</summary>
    public void OnMoveCommand()
    {
        target = null;
        targetWasOrdered = false;
        isAttackMoving = false;
        isPlainMoving = true;
        isHolding = false;
        isPatrolling = false;
    }

    /// <summary>Stops everything: no target, no movement.</summary>
    public void StopAll()
    {
        target = null;
        targetWasOrdered = false;
        isAttackMoving = false;
        isPlainMoving = false;
        isHolding = false;
        isPatrolling = false;
        unit.Stop();
    }

    private void AcquireTarget()
    {
        acquireTimer -= Time.deltaTime;

        if (acquireTimer > 0f)
        {
            return;
        }

        acquireTimer = 0.25f;

        Health best = null;

        // Holding units only look as far as they can hit.
        float bestDistance = isHolding ? attackRange : aggroRange * AggroMultiplier;

        // Defending itself: look a bit further, so ranged attackers are found too.
        if (IsFightingBack)
        {
            bestDistance = Mathf.Max(bestDistance, aggroRange * 1.6f);
        }

        // Only check objects in the nearby grid buckets (+ room for big buildings, measured to their edge).
        SpatialIndex.QueryHealth(transform.position, bestDistance + SpatialIndex.MaxObjectRadius, nearby);
        var candidates = nearby;

        for (int i = 0; i < candidates.Count; i++)
        {
            Health candidate = candidates[i];

            if (candidate == null || candidate.IsDead || !Team.AreEnemies(this, candidate))
            {
                continue;
            }

            // Can't attack what it can't see (Cult buildings hidden in darkness).
            if (HiddenInDarkness.IsHiddenTarget(candidate, this))
            {
                continue;
            }

            float distance = Vector2.Distance(transform.position, candidate.transform.position) - candidate.Radius;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        if (best != null)
        {
            target = best;
            repathTimer = 0f;
        }
    }

    private void EngageTarget()
    {
        float centerDistance = Vector2.Distance(transform.position, target.transform.position);
        float edgeDistance = centerDistance - target.Radius;

        // Auto-acquired targets that run too far away are dropped.
        if (!targetWasOrdered && edgeDistance > aggroRange * leashMultiplier)
        {
            target = null;

            if (isAttackMoving)
            {
                unit.MoveTo(attackMovePoint);
            }

            return;
        }

        if (edgeDistance > attackRange && isHolding)
        {
            // Holding units never chase.
            target = null;
            return;
        }

        if (edgeDistance > attackRange)
        {
            // Chase.
            repathTimer -= Time.deltaTime;

            if (repathTimer <= 0f || !unit.IsMoving)
            {
                repathTimer = repathInterval;
                unit.MoveTo(target.transform.position);
            }

            return;
        }

        // In range: stand and attack.
        if (unit.IsMoving)
        {
            unit.Stop();
        }

        if (cooldownTimer <= 0f)
        {
            cooldownTimer = IsRallied ? attackCooldown / (1f + rallySpeedBonus) : attackCooldown;
            PerformAttack();
        }
    }

    /// <summary>Builds up the charge while the unit keeps running, and loses it when it stands still.</summary>
    private void TrackCharge()
    {
        if (!hasCharge)
        {
            return;
        }

        Vector3 position = transform.position;
        float moved = Vector2.Distance(position, lastPosition);
        lastPosition = position;

        if (unit.IsMoving && moved > 0.0001f)
        {
            chargeRun += moved;
            stillTimer = 0f;
            return;
        }

        stillTimer += Time.deltaTime;

        if (stillTimer >= chargeLossDelay)
        {
            chargeRun = 0f;
        }
    }

    private void PerformAttack()
    {
        float hitDamage = CurrentDamage;

        if (bonusVsBuildings > 0f && target.GetComponent<Building>() != null)
        {
            hitDamage *= 1f + bonusVsBuildings;
        }

        if (IsChargeReady)
        {
            hitDamage *= 1f + chargeBonus;

            if (Team.IsPlayer(this))
            {
                Debug.Log($"{unit.UnitName} charges for {hitDamage:0} damage!");
            }
        }

        // Every attack uses up the charge.
        chargeRun = 0f;

        // Shadeblade: the first strike out of the darkness hits much harder (and reveals it).
        if (ambush != null)
        {
            hitDamage *= ambush.ConsumeStrike();
        }

        if (isRanged)
        {
            Projectile.Fire(transform.position, target, projectileSpeed, hitDamage, projectileColor, projectileSize);
        }
        else
        {
            target.TakeDamage(hitDamage, false);
        }

        // When attack-moving and the target dies, continue toward the attack-move point.
        if (target != null && target.IsDead)
        {
            target = null;

            if (isAttackMoving)
            {
                unit.MoveTo(attackMovePoint);
            }
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, attackRange);

        Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.25f);
        Gizmos.DrawWireSphere(transform.position, aggroRange);
    }
}