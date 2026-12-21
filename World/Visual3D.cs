using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 3D placeholder look for a unit or building (until real models exist):
/// a simple shape (capsule, cube, cylinder) standing up from the ground, plus a small marker in the
/// team's color (a head for units, a roof plate for buildings). Hides the old 2D sprite on this object.
/// - Units turn to face the way they walk (shows for long shapes like the Sunlancer).
/// - Buildings under construction start low and rise with the construction progress.
/// - Objects with a LightSource don't cast shadows from their own body (the light hangs above them).
/// - The shapes have 3D trigger colliders, so clicking anywhere on the body selects the object.
/// - Dimmed by the fog of war (they stick up out of the flat fog layer), e.g. remembered enemy buildings.
/// - Units get a clean selection ring on the ground, sized to their body (see CreateSelectionRing).
/// Later, real models replace this: put the model under this object and remove the component.
/// The ground is the z = 0 plane; height points toward the camera (negative z).
/// </summary>
public class Visual3D : MonoBehaviour
{
    public enum Shape
    {
        Capsule,
        Cube,
        Cylinder,
        Sphere
    }

    public enum Marker
    {
        None,
        Head,
        Roof
    }

    private static readonly Color PlayerColor = new Color(0.3f, 0.7f, 1f, 1f);
    private static readonly Color EnemyColor = new Color(0.95f, 0.3f, 0.25f, 1f);
    private static readonly Color NeutralColor = new Color(0.7f, 0.7f, 0.7f, 1f);

    [Header("Shape (world units)")]
    [SerializeField] private Shape shape = Shape.Capsule;

    [Tooltip("Width (left-right on the map).")]
    [SerializeField] private float width = 0.5f;

    [Tooltip("Depth (up-down on the map).")]
    [SerializeField] private float depth = 0.5f;

    [Tooltip("Height above the ground.")]
    [SerializeField] private float height = 1f;

    [SerializeField] private Color bodyColor = new Color(0.75f, 0.68f, 0.55f, 1f);

    [Header("Team Marker")]
    [SerializeField] private Marker marker = Marker.Head;

    [Tooltip("Size of the head / thickness of the roof plate.")]
    [SerializeField] private float markerSize = 0.3f;

    [Header("Behavior")]
    [Tooltip("Turn toward the walking direction (units).")]
    [SerializeField] private bool faceMovement = true;

    [Tooltip("Height while a building is still under construction (0-1 of the full height).")]
    [Range(0.05f, 1f)]
    [SerializeField] private float constructionHeight = 0.3f;

    [Tooltip("Hide the 2D sprite on this object.")]
    [SerializeField] private bool hideSprite = true;

    private Transform pivot;
    private Transform body;
    private Transform markerTransform;
    private Building building;
    private Vector3 lastPosition;
    private float currentHeightFactor = 1f;

    private readonly List<MeshRenderer> partRenderers = new List<MeshRenderer>();
    private readonly List<Color> partColors = new List<Color>();
    private MaterialPropertyBlock block;
    private float fogTimer;
    private float lastFogFactor = -1f;

    private static Sprite selectionRingSprite;

    /// <summary>Full height of the shape (used to place health bars above it).</summary>
    public float Height => height;

    private void Start()
    {
        building = GetComponent<Building>();

        if (hideSprite)
        {
            SpriteRenderer sprite = GetComponent<SpriteRenderer>();

            if (sprite != null)
            {
                sprite.enabled = false;
            }
        }

        Build();
        LayFlatSpritesOnGround();
        lastPosition = transform.position;
        currentHeightFactor = IsUnderConstruction() ? constructionHeight : 1f;
        ApplyHeight(currentHeightFactor);
    }

    private void LateUpdate()
    {
        if (pivot == null)
        {
            return;
        }

        // Buildings rise as construction progresses (and reach full height when finished).
        float wanted = IsUnderConstruction() ? Mathf.Lerp(constructionHeight, 1f, building.Progress01) : 1f;

        if (!Mathf.Approximately(currentHeightFactor, wanted))
        {
            currentHeightFactor = Mathf.MoveTowards(currentHeightFactor, wanted, Time.deltaTime * 2f);
            ApplyHeight(currentHeightFactor);
        }

        if (faceMovement)
        {
            // Only movement over the map counts (climbing a ramp doesn't turn the unit).
            Vector2 delta = transform.position - lastPosition;

            if (delta.sqrMagnitude > 0.00001f)
            {
                float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg - 90f;
                pivot.rotation = Quaternion.Euler(0f, 0f, angle);
            }
        }

        lastPosition = transform.position;
        UpdateFogTint();
    }

    /// <summary>Darkens the shape under the fog of war (player's own objects always stay bright).</summary>
    private void UpdateFogTint()
    {
        fogTimer -= Time.deltaTime;

        if (fogTimer > 0f)
        {
            return;
        }

        fogTimer = 0.2f;
        float factor = Team.IsPlayer(this) ? 1f : FogTint.At(transform.position);

        if (Mathf.Approximately(factor, lastFogFactor))
        {
            return;
        }

        lastFogFactor = factor;

        for (int i = 0; i < partRenderers.Count; i++)
        {
            if (partRenderers[i] == null)
            {
                continue;
            }

            block.Clear();
            block.SetColor("_BaseColor", FogTint.Apply(partColors[i], factor));
            partRenderers[i].SetPropertyBlock(block);
        }
    }

    /// <summary>
    /// Creates a thin ring on the ground around this object, sized to its body, hidden at first.
    /// Units use it as their selection indicator.
    /// </summary>
    public GameObject CreateSelectionRing(Color color)
    {
        EnsureRingSprite();

        GameObject ring = new GameObject("SelectionRing");
        ring.transform.SetParent(transform, false);

        // World-unit size regardless of the parent's scale; just above the ground (up is negative z).
        Vector3 parentScale = transform.lossyScale;
        float diameter = Mathf.Max(width, depth) * 1.7f;
        ring.transform.localScale = new Vector3(diameter * SafeInverse(parentScale.x), diameter * SafeInverse(parentScale.y), 1f);
        ring.transform.localPosition = new Vector3(0f, 0f, -0.02f * SafeInverse(parentScale.z));

        SpriteRenderer spriteRenderer = ring.AddComponent<SpriteRenderer>();
        spriteRenderer.sprite = selectionRingSprite;
        spriteRenderer.color = color;
        spriteRenderer.sortingOrder = 6;
        RuntimeMaterials.MakeGroundDecal(spriteRenderer);

        ring.SetActive(false);
        return ring;
    }

    private static void EnsureRingSprite()
    {
        if (selectionRingSprite != null)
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
        float radius = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - radius;
                float dy = y + 0.5f - radius;
                float t = Mathf.Sqrt(dx * dx + dy * dy) / radius;

                // A soft-edged line between 82% and 100% of the radius.
                float alpha = Mathf.Clamp01(1f - Mathf.Abs(t - 0.91f) / 0.09f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false);
        selectionRingSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
    }

    /// <summary>
    /// Sprites from the prefab that lie flat at the object's feet (a team circle, a shadow, an old indicator)
    /// follow the ground instead of half sinking into it. Health bars and other floating sprites aren't touched.
    /// </summary>
    private void LayFlatSpritesOnGround()
    {
        foreach (SpriteRenderer sprite in GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (sprite == null || sprite.GetComponent<GroundDecal>() != null)
            {
                continue;
            }

            bool nearGround = Mathf.Abs(sprite.transform.position.z - transform.position.z) < 0.08f;
            bool lyingFlat = Mathf.Abs(Vector3.Dot(sprite.transform.forward, Vector3.forward)) > 0.9f;

            if (nearGround && lyingFlat)
            {
                GroundDecal.Attach(sprite);
            }
        }
    }

    private bool IsUnderConstruction()
    {
        return building != null && !building.IsConstructed;
    }

    private void Build()
    {
        // The pivot cancels the parent's scale, so all sizes are in world units, and turns around the ground normal.
        pivot = new GameObject("Visual3D").transform;
        pivot.SetParent(transform, false);
        Vector3 parentScale = transform.lossyScale;
        pivot.localScale = new Vector3(SafeInverse(parentScale.x), SafeInverse(parentScale.y), SafeInverse(parentScale.z));
        pivot.localPosition = Vector3.zero;
        pivot.rotation = Quaternion.identity;

        bool castsShadow = GetComponent<LightSource>() == null;
        Color teamColor = TeamColor();

        body = CreatePart(PrimitiveFor(shape), "Body", bodyColor, castsShadow);

        if (marker == Marker.Head)
        {
            markerTransform = CreatePart(PrimitiveType.Sphere, "TeamHead", teamColor, castsShadow);
        }
        else if (marker == Marker.Roof)
        {
            markerTransform = CreatePart(PrimitiveType.Cube, "TeamRoof", teamColor, castsShadow);
        }
    }

    /// <summary>Sizes and places the body and marker for a height factor (0-1).</summary>
    private void ApplyHeight(float factor)
    {
        float h = Mathf.Max(0.05f, height * factor);

        // Primitives stand along their local Y; rotating -90° around X makes Y point "up" (negative z).
        Quaternion standUp = Quaternion.Euler(-90f, 0f, 0f);
        body.localRotation = standUp;

        // A Capsule/Cylinder is 2 units tall at scale 1; a Cube/Sphere is 1.
        float heightScale = shape == Shape.Capsule || shape == Shape.Cylinder ? h * 0.5f : h;
        body.localScale = new Vector3(width, heightScale, depth);
        body.localPosition = new Vector3(0f, 0f, -h * 0.5f);

        if (markerTransform == null)
        {
            return;
        }

        markerTransform.localRotation = standUp;

        if (marker == Marker.Head)
        {
            markerTransform.localScale = Vector3.one * markerSize;
            markerTransform.localPosition = new Vector3(0f, 0f, -h - markerSize * 0.35f);
        }
        else
        {
            // A thin plate on top, slightly smaller than the body.
            markerTransform.localScale = new Vector3(width * 0.8f, markerSize, depth * 0.8f);
            markerTransform.localPosition = new Vector3(0f, 0f, -h - markerSize * 0.5f);
        }
    }

    private Transform CreatePart(PrimitiveType type, string partName, Color color, bool castsShadow)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = partName;
        part.transform.SetParent(pivot, false);

        // Keep the collider for clicking (a trigger: no physics pushing). Same layer as the object, so click masks match.
        part.layer = gameObject.layer;
        Collider partCollider = part.GetComponent<Collider>();

        if (partCollider != null)
        {
            partCollider.isTrigger = true;
        }

        MeshRenderer meshRenderer = part.GetComponent<MeshRenderer>();
        Material material = RuntimeMaterials.PlaceholderLit;

        if (material != null)
        {
            meshRenderer.sharedMaterial = material;
        }

        meshRenderer.shadowCastingMode = castsShadow
            ? UnityEngine.Rendering.ShadowCastingMode.On
            : UnityEngine.Rendering.ShadowCastingMode.Off;

        if (block == null)
        {
            block = new MaterialPropertyBlock();
        }

        block.Clear();
        block.SetColor("_BaseColor", color);
        meshRenderer.SetPropertyBlock(block);

        partRenderers.Add(meshRenderer);
        partColors.Add(color);
        return part.transform;
    }

    private Color TeamColor()
    {
        switch (Team.Of(this))
        {
            case TeamId.Player:
                return PlayerColor;
            case TeamId.Enemy:
                return EnemyColor;
            default:
                return NeutralColor;
        }
    }

    private static PrimitiveType PrimitiveFor(Shape value)
    {
        switch (value)
        {
            case Shape.Cube:
                return PrimitiveType.Cube;
            case Shape.Cylinder:
                return PrimitiveType.Cylinder;
            case Shape.Sphere:
                return PrimitiveType.Sphere;
            default:
                return PrimitiveType.Capsule;
        }
    }

    private static float SafeInverse(float value)
    {
        return Mathf.Approximately(value, 0f) ? 1f : 1f / value;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
        Gizmos.DrawWireCube(transform.position + new Vector3(0f, 0f, -height * 0.5f), new Vector3(width, depth, height));
    }
}