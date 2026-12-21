using UnityEngine;

/// <summary>
/// Lantern Captain ability: a burst of light. Friendly soldiers around the Captain deal more damage
/// and attack faster for a while. A golden ring expands from the Captain when it's used.
/// Enemy (AI) Captains use it by themselves when enough of their soldiers are fighting nearby.
/// Put this on the Lantern Captain prefab. Set Duration to the bonus time (e.g. 8).
/// </summary>
public class RallyLight : UnitAbility
{
    [Header("Rally Light")]
    [Tooltip("Soldiers within this distance of the Captain get the bonus.")]
    [SerializeField] private float radius = 5f;

    [Tooltip("Extra damage (0.3 = +30%).")]
    [SerializeField] private float damageBonus = 0.3f;

    [Tooltip("Faster attacks (0.25 = 25% more attacks per second).")]
    [SerializeField] private float attackSpeedBonus = 0.25f;

    [Header("AI")]
    [SerializeField] private bool aiAutoCast = true;

    [Tooltip("The AI uses it when at least this many of its soldiers nearby are fighting.")]
    [SerializeField] private int aiMinFighting = 4;

    [Header("Visual")]
    [SerializeField] private Color ringColor = new Color(1f, 0.8f, 0.35f, 0.7f);

    private float aiCheckTimer;

    protected override void OnActivate()
    {
        int count = 0;
        var all = new System.Collections.Generic.List<Health>();
        SpatialIndex.QueryHealth(transform.position, radius, all);

        for (int i = 0; i < all.Count; i++)
        {
            Health health = all[i];

            if (health == null || health.IsDead || Team.Of(health) != Team.Of(this))
            {
                continue;
            }

            Attacker attacker = health.GetComponent<Attacker>();

            if (attacker == null || Vector2.Distance(transform.position, health.transform.position) > radius)
            {
                continue;
            }

            attacker.ApplyRally(damageBonus, attackSpeedBonus, Duration);
            count++;
        }

        ShowRing();

        if (Team.IsPlayer(this))
        {
            Debug.Log($"Rally Light! {count} units fight harder for {Duration:0} s.");
        }
    }

    protected override void Update()
    {
        base.Update();

        if (aiAutoCast && AIControl.IsAI(this))
        {
            UpdateAI();
        }
    }

    private void UpdateAI()
    {
        aiCheckTimer -= Time.deltaTime;

        if (aiCheckTimer > 0f || !IsReady)
        {
            return;
        }

        aiCheckTimer = 0.5f;
        int fighting = 0;
        var all = new System.Collections.Generic.List<Health>();
        SpatialIndex.QueryHealth(transform.position, radius, all);

        for (int i = 0; i < all.Count; i++)
        {
            Health health = all[i];

            if (health == null || Team.Of(health) != Team.Of(this))
            {
                continue;
            }

            Attacker attacker = health.GetComponent<Attacker>();

            if (attacker != null && attacker.Target != null
                && Vector2.Distance(transform.position, health.transform.position) <= radius)
            {
                fighting++;
            }
        }

        if (fighting >= aiMinFighting)
        {
            TryActivate();
        }
    }

    private void ShowRing()
    {
        // Hidden in the fog for enemy Captains.
        FogOfWar fog = FogOfWar.Instance;

        if (!Team.IsPlayer(this) && fog != null && fog.FogEnabled && !fog.IsVisibleAtWorld(transform.position))
        {
            return;
        }

        SpriteRenderer ring = CreateRingEffect("RallyLight", transform.position, 1f, ringColor, 5);
        ring.gameObject.AddComponent<FadeAndDestroy>().Begin(0.6f, radius * 2f);
    }
}