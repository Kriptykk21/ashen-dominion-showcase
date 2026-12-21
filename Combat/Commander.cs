using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A commander (e.g. the Lantern Captain, the Eclipse Priest). Gives its team command slots,
/// so soldiers can be trained. Friendly soldiers inside its aura fight better:
/// - a commander with a LightSource (Lantern Captain): the aura is its light;
/// - a commander with a DarknessSource (Eclipse Priest): the aura is its darkness cloud.
/// When the commander dies, its slots and aura are gone.
/// </summary>
public class Commander : MonoBehaviour
{
    private static readonly List<Commander> all = new List<Commander>();

    /// <summary>All living commanders in the scene.</summary>
    public static IReadOnlyList<Commander> All => all;

    [Tooltip("How many soldiers this commander can lead.")]
    [SerializeField] private int commandSlots = 10;

    private LightSource lightSource;
    private DarknessSource darknessSource;

    /// <summary>Slots this commander gives, including bonus slots (e.g. a Cinder Heart that absorbed cinders).</summary>
    public int CommandSlots => commandSlots + BonusSlots;

    /// <summary>Extra slots on top of the base value (set by other components, e.g. CinderHeart).</summary>
    public int BonusSlots { get; set; }

    /// <summary>Radius of this commander's light, or 0 if it has none or it's out.</summary>
    public float LightRadius
    {
        get
        {
            if (lightSource == null || !lightSource.isActiveAndEnabled || !lightSource.IsLit)
            {
                return 0f;
            }

            return lightSource.Radius;
        }
    }

    /// <summary>Radius of the bonus aura: its light, or else its darkness cloud (0 if it has neither).</summary>
    public float AuraRadius
    {
        get
        {
            float light = LightRadius;

            if (light > 0f)
            {
                return light;
            }

            return darknessSource != null && darknessSource.isActiveAndEnabled ? darknessSource.Radius : 0f;
        }
    }

    private void Awake()
    {
        lightSource = GetComponent<LightSource>();
        darknessSource = GetComponent<DarknessSource>();
    }

    private void OnEnable()
    {
        if (!all.Contains(this))
        {
            all.Add(this);
        }
    }

    private void OnDisable()
    {
        all.Remove(this);
    }

    /// <summary>Is this position inside the aura (light or darkness cloud) of a commander on the same team as 'unit'?</summary>
    public static bool IsInFriendlyCommanderLight(Component unit)
    {
        if (unit == null)
        {
            return false;
        }

        TeamId team = Team.Of(unit);
        Vector3 position = unit.transform.position;

        for (int i = 0; i < all.Count; i++)
        {
            Commander commander = all[i];

            if (commander == null || Team.Of(commander) != team)
            {
                continue;
            }

            float radius = commander.AuraRadius;

            if (radius > 0f && Vector2.Distance(position, commander.transform.position) <= radius)
            {
                return true;
            }
        }

        return false;
    }

    private void OnValidate()
    {
        commandSlots = Mathf.Max(0, commandSlots);
    }
}