using UnityEngine;

/// <summary>
/// A unit choking in an Ashborn ash cloud: slowed for a moment. Refreshed every tick while it stays inside,
/// and removes itself shortly after the unit gets out. Doesn't stack with itself (the strongest slow counts).
/// If the unit is also Cursed, the Curse keeps control of the slow.
/// Added automatically by AshHazard (AshChoked.Apply); no setup needed.
/// </summary>
public class AshChoked : MonoBehaviour
{
    private Unit unit;
    private float remaining;
    private float slowFactor = 1f;

    /// <summary>Slows a unit for a short time (only units). slow 0.6 = moves at 60%.</summary>
    public static void Apply(Component target, float duration, float slow)
    {
        if (target == null || target.GetComponent<Unit>() == null)
        {
            return;
        }

        AshChoked choked = target.GetComponent<AshChoked>();

        if (choked == null)
        {
            choked = target.gameObject.AddComponent<AshChoked>();
        }

        choked.remaining = Mathf.Max(choked.remaining, duration);
        choked.slowFactor = Mathf.Min(choked.slowFactor, Mathf.Clamp01(slow));
        choked.ApplySlow();
    }

    private void Awake()
    {
        unit = GetComponent<Unit>();
    }

    private void Update()
    {
        remaining -= Time.deltaTime;

        if (remaining <= 0f)
        {
            Destroy(this);
        }
    }

    private void OnDestroy()
    {
        // Give the speed back (unless a Curse is still slowing the unit).
        if (unit != null && GetComponent<Cursed>() == null)
        {
            unit.SlowMultiplier = 1f;
        }
    }

    private void ApplySlow()
    {
        if (unit != null && GetComponent<Cursed>() == null)
        {
            unit.SlowMultiplier = slowFactor;
        }
    }
}