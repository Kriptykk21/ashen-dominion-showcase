using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Smolder Seer ability: press the key, then left-click a spot. The Seer walks into range if needed,
/// winds up briefly and hurls a smoldering ember that sets the ground on fire.
/// Enemies standing in the fire burn every second (damage ignores armor); buildings take part of it.
/// Good against enemies that hold a spot (Shield Wall, sieges); bad against fast units that just walk out.
/// An orange circle marks the target while the ember flies (only for the player).
/// Enemy (AI) Seers ignite groups of 2+ enemies by themselves.
/// Put this on the Smolder Seer prefab (needs Unit and Attacker). Set Duration to 0.
/// </summary>
[RequireComponent(typeof(Unit))]
public class Ignite : UnitAbility
{
    [Header("Ignite")]
    [Tooltip("How far away the ember can be thrown.")]
    [SerializeField] private float castRange = 6f;

    [Tooltip("Radius of the burning ground.")]
    [SerializeField] private float areaRadius = 1.8f;

    [Tooltip("Seconds the ground burns.")]
    [SerializeField] private float burnTime = 8f;

    [Tooltip("Damage per second to every enemy standing in the fire (ignores armor).")]
    [SerializeField] private float damagePerSecond = 6f;

    [Tooltip("Part of the damage buildings take (0.5 = half).")]
    [Range(0f, 1f)]
    [SerializeField] private float buildingDamageFactor = 0.5f;

    [Tooltip("Seconds the Seer aims before throwing (it stands still).")]
    [SerializeField] private float windUp = 0.6f;

    [SerializeField] private float emberSpeed = 8f;
    [SerializeField] private Color fireColor = new Color(1f, 0.42f, 0.1f, 0.55f);
    [SerializeField] private Color emberColor = new Color(1f, 0.55f, 0.15f, 1f);
    [SerializeField] private Vector2 emberSize = new Vector2(0.3f, 0.3f);
    [SerializeField] private Color markerColor = new Color(1f, 0.5f, 0.15f, 0.45f);

    [Header("AI")]
    [Tooltip("Units not controlled by the player ignite by themselves.")]
    [SerializeField] private bool aiAutoCast = true;

    [Tooltip("The AI ignites when at least this many enemies are in the area.")]
    [SerializeField] private int aiMinTargets = 2;

    private static readonly List<Health> nearby = new List<Health>();

    private Unit unit;
    private Attacker attacker;

    private bool hasOrder;
    private Vector3 orderPoint;
    private float windUpTimer;
    private bool isWindingUp;
    private float repathTimer;
    private float aiCheckTimer;
    private SpriteRenderer marker;

    public override bool NeedsTarget => true;
    public override bool IsPending => hasOrder;

    private void Awake()
    {
        unit = GetComponent<Unit>();
        attacker = GetComponent<Attacker>();
    }

    protected override bool OnTargetOrdered(Vector3 point)
    {
        hasOrder = true;
        orderPoint = point;
        isWindingUp = false;
        repathTimer = 0f;
        ShowMarker(point);
        return true;
    }

    public override void CancelPending()
    {
        if (!hasOrder)
        {
            return;
        }

        hasOrder = false;
        isWindingUp = false;
        HideMarker();
    }

    protected override void OnActivate()
    {
        Throw(orderPoint);
    }

    protected override void Update()
    {
        base.Update();

        if (hasOrder)
        {
            UpdateOrder();
        }
        else if (aiAutoCast && AIControl.IsAI(this))
        {
            UpdateAI();
        }
    }

    private void UpdateOrder()
    {
        float distance = Vector2.Distance(transform.position, orderPoint);

        if (!isWindingUp && distance > castRange)
        {
            // Walk into range.
            repathTimer -= Time.deltaTime;

            if (repathTimer <= 0f || !unit.IsMoving)
            {
                repathTimer = 0.5f;
                unit.MoveTo(orderPoint);
            }

            return;
        }

        if (!isWindingUp)
        {
            isWindingUp = true;
            windUpTimer = windUp;
            unit.Stop();
        }

        windUpTimer -= Time.deltaTime;

        if (windUpTimer > 0f)
        {
            return;
        }

        hasOrder = false;
        isWindingUp = false;
        CommitActivation();
    }

    private void Throw(Vector3 point)
    {
        Projectile.FireAtPoint(transform.position, point, emberSpeed, emberColor, emberSize, Land);

        if (Team.IsPlayer(this))
        {
            Debug.Log($"{unit.UnitName}: ignite!");
        }
    }

    private void Land(Vector3 point)
    {
        // The Seer died while the ember was flying: the fire is lost.
        if (this == null)
        {
            return;
        }

        HideMarker();

        AshHazard.Create(this, point, areaRadius, burnTime, damagePerSecond, buildingDamageFactor, 1f, fireColor, false);
    }

    private void UpdateAI()
    {
        aiCheckTimer -= Time.deltaTime;

        if (aiCheckTimer > 0f || !IsReady || attacker == null || attacker.Target == null)
        {
            return;
        }

        aiCheckTimer = 0.5f;
        Vector3 center = attacker.Target.transform.position;

        if (Vector2.Distance(transform.position, center) > castRange)
        {
            return;
        }

        int count = 0;
        SpatialIndex.QueryHealth(center, areaRadius, nearby);

        for (int i = 0; i < nearby.Count; i++)
        {
            Health health = nearby[i];

            if (health != null && !health.IsDead && Team.AreEnemies(this, health)
                && health.GetComponent<Unit>() != null
                && Vector2.Distance(center, health.transform.position) <= areaRadius)
            {
                count++;
            }
        }

        if (count >= aiMinTargets)
        {
            TryActivateAt(center);
        }
    }

    private void ShowMarker(Vector3 point)
    {
        // Only the player sees where their own fire lands; enemy fire shows up as the ember.
        if (!Team.IsPlayer(this))
        {
            return;
        }

        HideMarker();
        marker = CreateRingEffect("IgniteMarker", point, areaRadius * 2f, markerColor, 5);
    }

    private void HideMarker()
    {
        if (marker != null)
        {
            Destroy(marker.gameObject);
            marker = null;
        }
    }

    private void OnDestroy()
    {
        HideMarker();
    }
}