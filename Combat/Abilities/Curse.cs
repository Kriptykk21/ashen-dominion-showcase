using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hexer ability: press the key, then left-click a spot. The Hexer walks into range, chants briefly
/// and curses every enemy unit in a circle: 40% slower and blinded (much shorter sight and aggro range)
/// for a few seconds. Buildings are not affected.
/// Enemy (AI) Hexers curse by themselves when 3+ enemy units stand together near their target.
/// Put this on the Hexer prefab (needs Unit and Attacker). Set Duration to 0 (the curse has its own time).
/// </summary>
[RequireComponent(typeof(Unit))]
public class Curse : UnitAbility
{
    [Header("Curse")]
    [Tooltip("How far away the curse can be cast.")]
    [SerializeField] private float castRange = 7f;

    [Tooltip("Radius of the cursed area.")]
    [SerializeField] private float areaRadius = 2f;

    [Tooltip("Seconds the curse lasts on each unit.")]
    [SerializeField] private float curseDuration = 6f;

    [Tooltip("Speed while cursed (0.6 = 40% slower).")]
    [Range(0.1f, 1f)]
    [SerializeField] private float slowFactor = 0.6f;

    [Tooltip("Sight and aggro range while cursed (0.4 = 40% of normal).")]
    [Range(0.05f, 1f)]
    [SerializeField] private float sightFactor = 0.4f;

    [Tooltip("Seconds of chanting before the curse lands (the Hexer stands still).")]
    [SerializeField] private float windUp = 0.6f;

    [SerializeField] private Color curseColor = new Color(0.7f, 0.3f, 1f, 0.55f);

    [Header("AI")]
    [Tooltip("Units not controlled by the player curse by themselves.")]
    [SerializeField] private bool aiAutoCast = true;

    [Tooltip("The AI curses when at least this many enemy units are in the area.")]
    [SerializeField] private int aiMinTargets = 3;

    private static readonly List<Health> found = new List<Health>();

    private Unit unit;
    private Attacker attacker;

    private bool hasOrder;
    private Vector3 orderPoint;
    private bool isWindingUp;
    private float windUpTimer;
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
        HideMarker();
        int cursed = CurseArea(orderPoint);

        // A violet burst everyone can see where it's visible.
        SpriteRenderer burst = CreateRingEffect("CurseBurst", orderPoint, areaRadius * 2f, curseColor, 6);
        burst.gameObject.AddComponent<FadeAndDestroy>().Begin(0.8f, 1.15f);

        FogOfWar fog = FogOfWar.Instance;

        if (fog != null && fog.FogEnabled && !fog.IsVisibleAtWorld(orderPoint))
        {
            burst.enabled = false;
        }

        if (Team.IsPlayer(this))
        {
            Debug.Log($"{unit.UnitName}: curse! ({cursed} enemies cursed)");
        }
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
        if (!isWindingUp && Vector2.Distance(transform.position, orderPoint) > castRange)
        {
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

    private int CurseArea(Vector3 center)
    {
        SpatialIndex.QueryHealth(center, areaRadius + 1f, found);
        var targets = new List<Health>();

        for (int i = 0; i < found.Count; i++)
        {
            Health health = found[i];

            if (health != null && !health.IsDead && Team.AreEnemies(this, health)
                && health.GetComponent<Unit>() != null
                && Vector2.Distance(center, health.transform.position) <= areaRadius + health.Radius)
            {
                targets.Add(health);
            }
        }

        int count = 0;

        for (int i = 0; i < targets.Count; i++)
        {
            if (Cursed.Apply(targets[i], curseDuration, slowFactor, sightFactor))
            {
                count++;
            }
        }

        return count;
    }

    private int CountEnemyUnits(Vector3 center)
    {
        SpatialIndex.QueryHealth(center, areaRadius, found);
        int count = 0;

        for (int i = 0; i < found.Count; i++)
        {
            Health health = found[i];

            if (health != null && !health.IsDead && Team.AreEnemies(this, health)
                && health.GetComponent<Unit>() != null && health.GetComponent<Cursed>() == null
                && Vector2.Distance(center, health.transform.position) <= areaRadius)
            {
                count++;
            }
        }

        return count;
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

        if (Vector2.Distance(transform.position, center) <= castRange && CountEnemyUnits(center) >= aiMinTargets)
        {
            TryActivateAt(center);
        }
    }

    private void ShowMarker(Vector3 point)
    {
        if (!Team.IsPlayer(this))
        {
            return;
        }

        HideMarker();
        marker = CreateRingEffect("CurseMarker", point, areaRadius * 2f, new Color(curseColor.r, curseColor.g, curseColor.b, 0.3f), 5);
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