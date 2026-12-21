using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Base class for active unit abilities: a hotkey, a duration and a cooldown.
/// Select units and press the hotkey (Q/W/E/R by default, rebindable as Command 1–4),
/// or click the ability's button on the info card. Every selected unit with that ability uses it.
/// - Instant abilities (e.g. Shield Wall, Rally Light) start on the key press.
/// - Targeted abilities (e.g. Volley, Trample) wait for a left click on the map (right click / Esc cancels).
/// - Cancellable abilities (e.g. Shield Wall) end early when the key is pressed again;
///   the cooldown still counts from the moment they were activated.
/// - While an ability is channeling (winding up, charging), the unit doesn't attack or chase on its own.
/// To make a new ability: inherit from this class and override OnActivate / OnEnd
/// (targeted: also NeedsTarget and OnTargetOrdered, and call CommitActivation when it really fires).
/// </summary>
public abstract class UnitAbility : MonoBehaviour
{
    [Header("Ability")]
    [SerializeField] private string displayName = "Ability";

    [Tooltip("Default key. The player's key bindings decide the actual key (Q = Command 1, W = Command 2...).")]
    [SerializeField] private Key hotkey = Key.Q;

    [Tooltip("Seconds the effect lasts (0 = instant).")]
    [SerializeField] private float duration = 8f;

    [Tooltip("Seconds before it can be used again, counted from activation.")]
    [SerializeField] private float cooldown = 20f;

    [TextArea]
    [SerializeField] private string description = string.Empty;

    private float activeTimer;
    private float cooldownTimer;

    public string DisplayName => displayName;
    public string Description => description;
    public Key Hotkey => hotkey;
    public float Duration => duration;
    public float Cooldown => cooldown;

    /// <summary>True while the effect is running.</summary>
    public bool IsActive => activeTimer > 0f;

    /// <summary>True when the ability can be used now.</summary>
    public bool IsReady => cooldownTimer <= 0f && !IsPending && CanActivate();

    /// <summary>Seconds until the ability is ready again.</summary>
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);

    /// <summary>Seconds left of the running effect.</summary>
    protected float RemainingTime => Mathf.Max(0f, activeTimer);

    /// <summary>Makes a running effect last longer (e.g. a ritual stalled by light).</summary>
    protected void ExtendBy(float seconds)
    {
        if (activeTimer > 0f && seconds > 0f)
        {
            activeTimer += seconds;
        }
    }

    /// <summary>Can the player end this ability early by pressing its key again? Override to allow it.</summary>
    public virtual bool CanBeCancelled => false;

    /// <summary>Does this ability need a point on the map (left click after the key)? Override for targeted abilities.</summary>
    public virtual bool NeedsTarget => false;

    /// <summary>A targeted ability was ordered but hasn't fired yet (e.g. walking into range, winding up).</summary>
    public virtual bool IsPending => false;

    /// <summary>While true, the unit's Attacker does nothing on its own (no auto-attacks, no chasing).</summary>
    public virtual bool IsChanneling => IsPending;

    /// <summary>Ends a running ability early (only if it can be cancelled). Returns true if it was ended.</summary>
    public bool Cancel()
    {
        if (!IsActive || !CanBeCancelled)
        {
            return false;
        }

        EndEffect();
        return true;
    }

    /// <summary>A new order was given: drop a targeted ability that hasn't fired yet. Override in targeted abilities.</summary>
    public virtual void CancelPending()
    {
    }

    /// <summary>Uses an instant ability if it's ready. Returns true if it was used.</summary>
    public bool TryActivate()
    {
        if (!isActiveAndEnabled || !IsReady || NeedsTarget)
        {
            return false;
        }

        CommitActivation();
        return true;
    }

    /// <summary>Orders a targeted ability at a point. Returns true if the order was accepted.</summary>
    public bool TryActivateAt(Vector3 point)
    {
        if (!isActiveAndEnabled || !IsReady)
        {
            return false;
        }

        if (!NeedsTarget)
        {
            CommitActivation();
            return true;
        }

        point.z = 0f;
        return OnTargetOrdered(point);
    }

    /// <summary>Starts the effect and the cooldown. Targeted abilities call this when they really fire.</summary>
    protected void CommitActivation()
    {
        cooldownTimer = cooldown;
        activeTimer = duration;
        OnActivate();

        if (duration <= 0f)
        {
            OnEnd();
        }
    }

    /// <summary>Ends the running effect now (e.g. a charge that reached its end).</summary>
    protected void EndEffect()
    {
        if (activeTimer <= 0f)
        {
            return;
        }

        activeTimer = 0f;
        OnEnd();
    }

    protected virtual void Update()
    {
        if (cooldownTimer > 0f)
        {
            cooldownTimer -= Time.deltaTime;
        }

        if (activeTimer > 0f)
        {
            activeTimer -= Time.deltaTime;

            if (activeTimer <= 0f)
            {
                activeTimer = 0f;
                OnEnd();
            }
        }
    }

    protected virtual void OnDisable()
    {
        CancelPending();

        if (activeTimer > 0f)
        {
            activeTimer = 0f;
            OnEnd();
        }
    }

    /// <summary>Extra conditions (e.g. not while dead). Default: always allowed.</summary>
    protected virtual bool CanActivate()
    {
        return true;
    }

    /// <summary>Targeted abilities: remember the point and start walking / winding up. Return false to refuse.</summary>
    protected virtual bool OnTargetOrdered(Vector3 point)
    {
        CommitActivation();
        return true;
    }

    /// <summary>Start the effect.</summary>
    protected abstract void OnActivate();

    /// <summary>End the effect (also called for instant abilities right after OnActivate).</summary>
    protected virtual void OnEnd()
    {
    }

    // ---------- Helpers for groups of units ----------

    private static readonly List<UnitAbility> buffer = new List<UnitAbility>();

    private static List<UnitAbility> Collect(IReadOnlyList<Unit> units, Key defaultKey)
    {
        var matches = new List<UnitAbility>();

        for (int i = 0; i < units.Count; i++)
        {
            if (units[i] == null)
            {
                continue;
            }

            units[i].GetComponents(buffer);

            for (int a = 0; a < buffer.Count; a++)
            {
                if (buffer[a].Hotkey == defaultKey)
                {
                    matches.Add(buffer[a]);
                }
            }
        }

        return matches;
    }

    /// <summary>
    /// Presses an ability key for a group of units (instant abilities only):
    /// - if any unit can start the ability, every unit that can starts it;
    /// - otherwise every unit running a cancellable ability on this key ends it (toggle off).
    /// Returns true if at least one unit had an instant ability on this key.
    /// </summary>
    public static bool ActivateOnUnits(IReadOnlyList<Unit> units, Key defaultKey)
    {
        List<UnitAbility> matches = Collect(units, defaultKey);
        matches.RemoveAll(ability => ability.NeedsTarget);

        bool anyCanStart = false;

        for (int i = 0; i < matches.Count; i++)
        {
            if (!matches[i].IsActive && matches[i].IsReady)
            {
                anyCanStart = true;
                break;
            }
        }

        for (int i = 0; i < matches.Count; i++)
        {
            if (anyCanStart)
            {
                if (!matches[i].IsActive)
                {
                    matches[i].TryActivate();
                }
            }
            else
            {
                matches[i].Cancel();
            }
        }

        return matches.Count > 0;
    }

    /// <summary>True if any of the units has a targeted ability on this key that is ready (so a click is needed).</summary>
    public static bool AnyTargetedReady(IReadOnlyList<Unit> units, Key defaultKey)
    {
        List<UnitAbility> matches = Collect(units, defaultKey);

        for (int i = 0; i < matches.Count; i++)
        {
            if (matches[i].NeedsTarget && matches[i].IsReady)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Every unit with a ready targeted ability on this key uses it at the point.</summary>
    public static void ActivateOnUnitsAt(IReadOnlyList<Unit> units, Key defaultKey, Vector3 point)
    {
        List<UnitAbility> matches = Collect(units, defaultKey);

        for (int i = 0; i < matches.Count; i++)
        {
            if (matches[i].NeedsTarget)
            {
                matches[i].TryActivateAt(point);
            }
        }
    }

    /// <summary>All distinct abilities among the units (one per hotkey, for the info card buttons).</summary>
    public static List<UnitAbility> DistinctAbilities(IReadOnlyList<Unit> units)
    {
        var result = new List<UnitAbility>();

        for (int i = 0; i < units.Count; i++)
        {
            if (units[i] == null)
            {
                continue;
            }

            units[i].GetComponents(buffer);

            for (int a = 0; a < buffer.Count; a++)
            {
                bool known = false;

                for (int r = 0; r < result.Count; r++)
                {
                    if (result[r].Hotkey == buffer[a].Hotkey)
                    {
                        known = true;
                        break;
                    }
                }

                if (!known)
                {
                    result.Add(buffer[a]);
                }
            }
        }

        return result;
    }

    /// <summary>True if any of the units can start, or cancel, an ability on this key right now.</summary>
    public static bool AnyReady(IReadOnlyList<Unit> units, Key defaultKey)
    {
        List<UnitAbility> matches = Collect(units, defaultKey);

        for (int i = 0; i < matches.Count; i++)
        {
            UnitAbility ability = matches[i];

            if ((!ability.IsActive && ability.IsReady) || (ability.IsActive && ability.CanBeCancelled))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True if any ability on this unit is channeling (the Attacker should wait).</summary>
    public static bool IsAnyChanneling(UnitAbility[] abilities)
    {
        if (abilities == null)
        {
            return false;
        }

        for (int i = 0; i < abilities.Length; i++)
        {
            if (abilities[i] != null && abilities[i].isActiveAndEnabled && abilities[i].IsChanneling)
            {
                return true;
            }
        }

        return false;
    }

    // ---------- Shared visuals ----------

    private static Sprite ringSprite;

    /// <summary>A soft ring sprite (brighter at the edge) for ability effects.</summary>
    protected static Sprite RingSprite
    {
        get
        {
            if (ringSprite == null)
            {
                ringSprite = CreateRing(64, 0.25f);
            }

            return ringSprite;
        }
    }

    /// <summary>Creates a world-space ring effect object (not parented). Size is the diameter in world units.</summary>
    protected static SpriteRenderer CreateRingEffect(string objectName, Vector3 position, float size, Color color, int sortingOrder)
    {
        GameObject go = new GameObject(objectName);
        go.transform.position = GroundHeight.OnGround(position, 0.02f);
        go.transform.localScale = new Vector3(size, size, 1f);

        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = RingSprite;
        renderer.color = color;
        renderer.sortingOrder = sortingOrder;
        RuntimeMaterials.MakeUnlit(renderer);
        return renderer;
    }

    private static Sprite CreateRing(int size, float innerAlpha)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        var colors = new Color32[size * size];
        float radius = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - radius;
                float dy = y + 0.5f - radius;
                float t = Mathf.Sqrt(dx * dx + dy * dy) / radius;
                float alpha = t > 1f ? 0f : Mathf.Lerp(innerAlpha, 1f, t * t);
                colors[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        tex.SetPixels32(colors);
        tex.Apply(false);
        return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ringSprite = null;
    }
}
