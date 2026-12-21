using UnityEngine;

/// <summary>
/// Warden ability: raise shields. Ranged damage taken is reduced, but the unit moves slower. Press the key again to lower the shields early.
/// Enemy (AI) units raise their shields by themselves when hit by ranged attacks.
/// Put this on the Warden prefab (needs Unit and Health).
/// </summary>
[RequireComponent(typeof(Unit), typeof(Health))]
public class ShieldWall : UnitAbility
{
    [Header("Shield Wall")]
    [Tooltip("Ranged damage reduction while active (0.6 = 60% less).")]
    [Range(0f, 0.95f)]
    [SerializeField] private float rangedReduction = 0.6f;

    [Tooltip("Movement speed reduction while active (0.4 = 40% slower).")]
    [Range(0f, 0.9f)]
    [SerializeField] private float speedPenalty = 0.4f;

    [Header("AI")]
    [Tooltip("Units not controlled by the player use the ability automatically when shot.")]
    [SerializeField] private bool aiAutoCast = true;

    [Header("Visual")]
    [SerializeField] private Color shieldColor = new Color(0.45f, 0.75f, 1f, 0.45f);
    [SerializeField] private float shieldSize = 1.1f;

    private Unit unit;
    private Health health;
    private SpriteRenderer shieldRenderer;

    private static Sprite ringSprite;

    private void Awake()
    {
        unit = GetComponent<Unit>();
        health = GetComponent<Health>();
    }

    private void OnEnable()
    {
        health.HitTaken += OnHitTaken;
    }

    protected override void OnDisable()
    {
        health.HitTaken -= OnHitTaken;
        base.OnDisable();
    }

    /// <summary>Pressing the key again lowers the shields.</summary>
    public override bool CanBeCancelled => true;

    protected override bool CanActivate()
    {
        return health != null && !health.IsDead;
    }

    protected override void OnActivate()
    {
        health.RangedDamageMultiplier = 1f - rangedReduction;
        unit.SpeedMultiplier = 1f - speedPenalty;
        ShowShield(true);

        if (Team.IsPlayer(this))
        {
            Debug.Log($"{unit.UnitName}: shields up!");
        }
    }

    protected override void OnEnd()
    {
        if (health != null)
        {
            health.RangedDamageMultiplier = 1f;
        }

        if (unit != null)
        {
            unit.SpeedMultiplier = 1f;
        }

        ShowShield(false);
    }

    protected override void Update()
    {
        base.Update();

        // Gentle pulse while the shield is up.
        if (shieldRenderer != null && shieldRenderer.enabled)
        {
            float pulse = 0.8f + 0.2f * Mathf.Sin(Time.time * 6f);
            Color color = shieldColor;
            color.a *= pulse;
            shieldRenderer.color = color;
        }
    }

    private void OnHitTaken(float dealt, bool ranged)
    {
        if (ranged && aiAutoCast && AIControl.IsAI(this) && !IsActive)
        {
            TryActivate();
        }
    }

    private void ShowShield(bool visible)
    {
        if (visible && shieldRenderer == null)
        {
            CreateShieldVisual();
        }

        if (shieldRenderer != null)
        {
            shieldRenderer.enabled = visible;
        }
    }

    private void CreateShieldVisual()
    {
        EnsureSprite();

        GameObject go = new GameObject("ShieldWall");
        go.transform.SetParent(transform, false);

        // Cancel the unit's scale so the size is in world units.
        Vector3 scale = transform.lossyScale;
        float sx = Mathf.Approximately(scale.x, 0f) ? 1f : scale.x;
        float sy = Mathf.Approximately(scale.y, 0f) ? 1f : scale.y;
        go.transform.localScale = new Vector3(shieldSize / sx, shieldSize / sy, 1f);

        shieldRenderer = go.AddComponent<SpriteRenderer>();
        shieldRenderer.sprite = ringSprite;
        shieldRenderer.color = shieldColor;
        shieldRenderer.sortingOrder = 40;
        RuntimeMaterials.MakeUnlit(shieldRenderer);

        // Match the unit's sorting layer.
        SpriteRenderer unitRenderer = GetComponentInChildren<SpriteRenderer>();

        if (unitRenderer != null && unitRenderer != shieldRenderer)
        {
            shieldRenderer.sortingLayerID = unitRenderer.sortingLayerID;
            shieldRenderer.sortingOrder = unitRenderer.sortingOrder + 1;
        }
    }

    /// <summary>A soft ring, brighter at the edge.</summary>
    private static void EnsureSprite()
    {
        if (ringSprite != null)
        {
            return;
        }

        const int size = 64;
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
                float alpha = t > 1f ? 0f : Mathf.Lerp(0.25f, 1f, t * t);
                colors[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        tex.SetPixels32(colors);
        tex.Apply(false);
        ringSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
    }
}