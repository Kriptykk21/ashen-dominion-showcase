using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Anything that gives light: beacons, the Great Lantern, Lantern Captains.
/// Feeds the LightGrid (gameplay) and drives a real 3D point light (visuals) that hangs above it
/// and casts shadows. The point light is created automatically if none is assigned.
/// The visual light is only on while this component is enabled AND lit,
/// so construction sites and empty beacons don't glow.
/// A visible flame (a small glowing orb with a soft halo) hangs where the light is, so you can see
/// what is shining, and a warm glow on the ground shows how far the light reaches (its gameplay radius).
/// Both flicker with the light and go out with it. The light is always placed above the object's
/// 3D body (Visual3D), so a roof never blocks it.
/// </summary>
public class LightSource : MonoBehaviour
{
    private static readonly List<LightSource> active = new List<LightSource>();

    /// <summary>All enabled light sources in the scene.</summary>
    public static IReadOnlyList<LightSource> Active => active;

    [Header("Light (gameplay)")]
    [Tooltip("Light radius on the ground in world units.")]
    [SerializeField] private float radius = 5f;

    [Tooltip("Part of the radius that is fully lit before the light starts fading (0-1).")]
    [Range(0f, 1f)]
    [SerializeField] private float innerRadiusRatio = 0.4f;

    [Tooltip("Brightness of this light for gameplay (0-1).")]
    [Range(0f, 1f)]
    [SerializeField] private float intensity = 1f;

    [SerializeField] private bool isLit = true;

    [Header("Visual Light (3D)")]
    [Tooltip("Optional. A point Light to drive. Empty = one is created automatically above this object.")]
    [SerializeField] private Light visualLight;

    [SerializeField] private bool syncVisualLight = true;

    [Tooltip("Height of the automatic light above the ground.")]
    [SerializeField] private float lightHeight = 2.5f;

    [SerializeField] private Color lightColor = new Color(1f, 0.72f, 0.4f, 1f);

    [Tooltip("Brightness of the visual light.")]
    [SerializeField] private float visualIntensity = 3f;

    [Tooltip("The visual light reaches a bit past the gameplay radius so the edge fades softly.")]
    [SerializeField] private float rangeMultiplier = 1.2f;

    [SerializeField] private bool castShadows = true;

    [Header("Flame (visible light source)")]
    [Tooltip("Show a glowing orb and halo where the light hangs.")]
    [SerializeField] private bool showFlame = true;

    [Tooltip("Diameter of the glowing orb in world units.")]
    [SerializeField] private float flameSize = 0.35f;

    [Tooltip("Diameter of the soft halo around it.")]
    [SerializeField] private float haloSize = 2.2f;

    [Range(0f, 1f)]
    [SerializeField] private float haloAlpha = 0.45f;

    [Header("Ground Glow")]
    [Tooltip("Show a warm glow on the ground over the lit area (the gameplay radius).")]
    [SerializeField] private bool showGroundGlow = true;

    [Range(0f, 1f)]
    [SerializeField] private float groundGlowAlpha = 0.22f;

    private static Sprite poolSprite;
    private SpriteRenderer groundGlow;

    private static Sprite haloSprite;
    private static Material flameMaterial;

    private Transform flame;
    private MeshRenderer flameRenderer;
    private SpriteRenderer halo;
    private float fogTimer;

    private Vector3 lastPosition;
    private float visualBrightness = 1f;

    public float Radius => radius;
    public float InnerRadiusRatio => innerRadiusRatio;
    public float Intensity => intensity;
    public bool IsLit => isLit;

    /// <summary>The 3D light this source drives (may be created at runtime).</summary>
    public Light VisualLight => visualLight;

    private void Awake()
    {
        if (visualLight == null && syncVisualLight)
        {
            CreateVisualLight();
        }

        if (showFlame && visualLight != null)
        {
            CreateFlame();
        }

        if (showGroundGlow)
        {
            CreateGroundGlow();
        }
    }

    private void LateUpdate()
    {
        // Enemy flames only show where the player can see right now.
        if ((flameRenderer != null || groundGlow != null) && !Team.IsPlayer(this))
        {
            fogTimer -= Time.deltaTime;

            if (fogTimer <= 0f)
            {
                fogTimer = 0.25f;
                SyncFlame();
            }
        }

        if (halo != null && halo.enabled)
        {
            // The halo always faces the camera.
            Camera cam = Camera.main;

            if (cam != null)
            {
                halo.transform.rotation = cam.transform.rotation;
            }
        }
    }

    private void OnEnable()
    {
        if (!active.Contains(this))
        {
            active.Add(this);
        }

        lastPosition = transform.position;
        SyncVisual();
        LightGrid.MarkDirty();
    }

    private void OnDisable()
    {
        active.Remove(this);

        // Turn the visual light off too, e.g. while the building is under construction.
        if (syncVisualLight && visualLight != null)
        {
            visualLight.enabled = false;
        }

        SyncFlame();
        LightGrid.MarkDirty();
    }

    private void Update()
    {
        // Moving light sources (e.g. Lantern Captains) update the grid.
        if (transform.position != lastPosition)
        {
            lastPosition = transform.position;
            LightGrid.MarkDirty();
        }
    }

    /// <summary>Turns the light on or off.</summary>
    public void SetLit(bool lit)
    {
        if (isLit == lit)
        {
            return;
        }

        isLit = lit;
        SyncVisual();
        LightGrid.MarkDirty();
    }

    /// <summary>Changes the light radius.</summary>
    public void SetRadius(float newRadius)
    {
        radius = Mathf.Max(0f, newRadius);
        SyncVisual();
        LightGrid.MarkDirty();
    }

    /// <summary>Changes the gameplay brightness.</summary>
    public void SetIntensity(float newIntensity)
    {
        intensity = Mathf.Clamp01(newIntensity);
        LightGrid.MarkDirty();
    }

    /// <summary>Visual-only brightness factor (e.g. flicker when a beacon is low on fuel). 1 = normal.</summary>
    public void SetVisualBrightness(float brightness)
    {
        visualBrightness = Mathf.Max(0f, brightness);

        if (syncVisualLight && visualLight != null)
        {
            visualLight.intensity = visualIntensity * visualBrightness;
        }

        SyncFlame();
    }

    private void CreateVisualLight()
    {
        GameObject go = new GameObject("Visual Light");
        go.transform.SetParent(transform, false);

        // Cancel the parent's scale so the height is in world units; height is toward the camera (negative z).
        Vector3 scale = transform.lossyScale;
        float sz = Mathf.Approximately(scale.z, 0f) ? 1f : scale.z;

        // Always above the 3D body, so the roof doesn't swallow the light and its shadows.
        float height = lightHeight;
        Visual3D body = GetComponent<Visual3D>();

        if (body != null)
        {
            height = Mathf.Max(height, body.Height + flameSize + 0.15f);
        }

        go.transform.localPosition = new Vector3(0f, 0f, -height / sz);

        visualLight = go.AddComponent<Light>();
        visualLight.type = LightType.Point;
        visualLight.renderMode = LightRenderMode.ForcePixel;
    }

    private void SyncVisual()
    {
        if (!syncVisualLight || visualLight == null)
        {
            return;
        }

        visualLight.enabled = isLit && isActiveAndEnabled && radius > 0f;
        visualLight.color = lightColor;
        visualLight.intensity = visualIntensity * visualBrightness;

        // The light hangs above the ground, so its range must reach the edge of the radius diagonally.
        float height = Mathf.Abs(visualLight.transform.position.z - transform.position.z);
        visualLight.range = Mathf.Sqrt(radius * radius + height * height) * rangeMultiplier;
        visualLight.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
        SyncFlame();
    }

    // ---------- Flame ----------

    private void CreateFlame()
    {
        // Sits right at the light, as a child of it, so it moves with it (e.g. a Captain's lantern).
        GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        orb.name = "Flame";
        Destroy(orb.GetComponent<Collider>());
        orb.transform.SetParent(visualLight.transform, false);

        // Cancel the parents' scale so sizes are in world units.
        Vector3 scale = visualLight.transform.lossyScale;
        float s = Mathf.Max(0.001f, Mathf.Abs(scale.x));
        orb.transform.localScale = Vector3.one * (flameSize / s);

        flame = orb.transform;
        flameRenderer = orb.GetComponent<MeshRenderer>();
        flameRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        flameRenderer.receiveShadows = false;

        Material material = FlameMaterial;

        if (material != null)
        {
            flameRenderer.sharedMaterial = material;
        }

        EnsureHaloSprite();
        var haloObject = new GameObject("Halo");
        haloObject.transform.SetParent(visualLight.transform, false);
        haloObject.transform.localScale = Vector3.one * (haloSize / s);

        halo = haloObject.AddComponent<SpriteRenderer>();
        halo.sprite = haloSprite;
        halo.sortingOrder = 70;
        RuntimeMaterials.MakeUnlit(halo);

        SyncFlame();
    }

    private void SyncFlame()
    {
        if (flameRenderer == null)
        {
            UpdateGroundGlow(isLit && isActiveAndEnabled && radius > 0f && IsVisibleToPlayer());
            return;
        }

        bool on = isLit && isActiveAndEnabled && radius > 0f && IsVisibleToPlayer();
        flameRenderer.enabled = on;

        if (halo != null)
        {
            halo.enabled = on;
        }

        UpdateGroundGlow(on);

        if (!on)
        {
            return;
        }

        // Brighter toward white in the core; dims and flickers with the light.
        float brightness = Mathf.Clamp01(visualBrightness);
        Color core = Color.Lerp(lightColor, Color.white, 0.55f) * Mathf.Lerp(0.35f, 1f, brightness);
        core.a = 1f;

        var block = new MaterialPropertyBlock();
        flameRenderer.GetPropertyBlock(block);
        block.SetColor("_BaseColor", core);
        block.SetColor("_Color", core);
        flameRenderer.SetPropertyBlock(block);

        if (halo != null)
        {
            Color glow = lightColor;
            glow.a = haloAlpha * brightness;
            halo.color = glow;
        }
    }

    // ---------- Ground glow ----------

    private void CreateGroundGlow()
    {
        EnsurePoolSprite();

        var go = new GameObject("GroundGlow");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, -0.012f);

        groundGlow = go.AddComponent<SpriteRenderer>();
        groundGlow.sprite = poolSprite;
        groundGlow.sortingOrder = 3;
        RuntimeMaterials.MakeGroundDecal(groundGlow);
        UpdateGroundGlow(isLit && radius > 0f);
    }

    private void UpdateGroundGlow(bool on)
    {
        if (groundGlow == null)
        {
            return;
        }

        groundGlow.enabled = on;

        if (!on)
        {
            return;
        }

        // Sized to the gameplay radius (in world units, whatever the object's scale).
        Vector3 scale = transform.lossyScale;
        float sx = Mathf.Approximately(scale.x, 0f) ? 1f : Mathf.Abs(scale.x);
        float sy = Mathf.Approximately(scale.y, 0f) ? 1f : Mathf.Abs(scale.y);
        float diameter = radius * 2f;
        groundGlow.transform.localScale = new Vector3(diameter / sx, diameter / sy, 1f);

        Color c = lightColor;
        c.a = groundGlowAlpha * Mathf.Clamp01(visualBrightness);
        groundGlow.color = c;
    }

    /// <summary>A flat pool of light: even in the middle, fading softly toward the edge.</summary>
    private void EnsurePoolSprite()
    {
        if (poolSprite != null)
        {
            return;
        }

        const int size = 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        var pixels = new Color32[size * size];
        float half = size * 0.5f;
        float inner = Mathf.Clamp(innerRadiusRatio, 0.05f, 0.9f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - half;
                float dy = y + 0.5f - half;
                float t = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / half);
                float alpha = 1f - Mathf.SmoothStep(inner, 1f, t);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false);
        poolSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
    }

    private bool IsVisibleToPlayer()
    {
        if (Team.IsPlayer(this))
        {
            return true;
        }

        FogOfWar fog = FogOfWar.Instance;
        return fog == null || !fog.FogEnabled || fog.IsVisibleAtWorld(transform.position);
    }

    /// <summary>An unlit material, so the flame glows at full brightness in the dark.</summary>
    private static Material FlameMaterial
    {
        get
        {
            if (flameMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");

                if (shader != null)
                {
                    flameMaterial = new Material(shader) { name = "FlameUnlit" };
                }
            }

            return flameMaterial;
        }
    }

    /// <summary>A soft round glow: bright in the middle, fading to nothing at the edge.</summary>
    private static void EnsureHaloSprite()
    {
        if (haloSprite != null)
        {
            return;
        }

        const int size = 64;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        var pixels = new Color32[size * size];
        float half = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - half;
                float dy = y + 0.5f - half;
                float t = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / half);
                float alpha = Mathf.Pow(1f - t, 2.2f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false);
        haloSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        haloSprite = null;
        flameMaterial = null;
        poolSprite = null;
    }

    private void OnValidate()
    {
        radius = Mathf.Max(0f, radius);
        lightHeight = Mathf.Max(0.1f, lightHeight);
        SyncVisual();
        LightGrid.MarkDirty();
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, radius);

        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.3f);
        Gizmos.DrawWireSphere(transform.position, radius * innerRadiusRatio);
    }
}