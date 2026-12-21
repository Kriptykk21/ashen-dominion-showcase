using UnityEngine;

/// <summary>
/// Ash Husk: when it dies, it bursts into a choking ash cloud. Enemies inside are slowed and hurt
/// (damage ignores armor). So killing Husks in melee costs the enemy; ranged units avoid it.
/// Put this on the Ash Husk prefab (needs Health).
/// </summary>
[RequireComponent(typeof(Health))]
public class AshCloudOnDeath : MonoBehaviour
{
    [Tooltip("Radius of the ash cloud.")]
    [SerializeField] private float radius = 2.5f;

    [Tooltip("Seconds the cloud stays.")]
    [SerializeField] private float duration = 6f;

    [Tooltip("Damage per second to every enemy inside (ignores armor).")]
    [SerializeField] private float damagePerSecond = 4f;

    [Tooltip("Enemies inside move at this speed (0.6 = 60%).")]
    [Range(0.1f, 1f)]
    [SerializeField] private float slow = 0.6f;

    [Tooltip("Part of the damage buildings take (0 = buildings are safe).")]
    [Range(0f, 1f)]
    [SerializeField] private float buildingDamageFactor = 0f;

    [SerializeField] private Color cloudColor = new Color(0.55f, 0.52f, 0.48f, 0.6f);

    private Health health;

    private void Awake()
    {
        health = GetComponent<Health>();
    }

    private void OnEnable()
    {
        if (health != null)
        {
            health.Died += OnDied;
        }
    }

    private void OnDisable()
    {
        if (health != null)
        {
            health.Died -= OnDied;
        }
    }

    private void OnDied(Health dead)
    {
        AshHazard.Create(this, transform.position, radius, duration, damagePerSecond, buildingDamageFactor, slow, cloudColor, true);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.6f, 0.6f, 0.6f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, radius);
    }
}