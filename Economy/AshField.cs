using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Ash that falls everywhere and piles up on the ground, much faster in darkness than in light.
/// Workers with an AshSweeper sweep it up. Swept cells stay clean for a while.
/// Cells under buildings never hold ash.
/// Ash falls in waves: every few minutes an ashfall covers the map for a while (much more ash than usual),
/// and in between almost nothing falls. Fallen ash stays on the ground until it is swept.
/// The sky arc shows when the next ashfall comes; AshfallWeather (added automatically) shows the falling flakes.
/// Ash collects in drifts: some patches get much more than others, so you can see where to sweep.
/// Shows thin ash as a faint grey dusting, and piles deep enough to sweep as clear, pale drifts
/// with small 3D mounds on top (they catch the light and cast shadows). Mounds only show where you see right now.
/// Attach to the same object as MapGrid (the Grid).
/// </summary>
public class AshField : MonoBehaviour
{
    public static AshField Instance { get; private set; }

    [Header("Accumulation")]
    [Tooltip("Most ash one cell can hold.")]
    [SerializeField] private float maxAshPerCell = 20f;

    [Tooltip("Ash per cell at the start of the match.")]
    [SerializeField] private float startingAsh = 5f;

    [Tooltip("Ash added per second to a dark cell.")]
    [SerializeField] private float darkRate = 0.15f;

    [Tooltip("Ash added per second to a lit cell.")]
    [SerializeField] private float litRate = 0.03f;

    [Tooltip("Bigger maps get ash on fewer patches (the same amount per cell, so piles still form, but less ground is covered). " +
             "0 = ash everywhere (a 128x128 map gets 10x the ash of a 40x40 one), 1 = about 3x on 128x128, 2 = the same total as 40x40. " +
             "The ground around each base always gets ash.")]
    [Range(0f, 2f)]
    [SerializeField] private float bigMapReduction = 1f;

    [Tooltip("Size of the ash patches on big maps (smaller = bigger patches). Only used without basins.")]
    [SerializeField] private float patchScale = 0.05f;

    [Header("Ash Basins")]
    [Tooltip("Ticked = ash only gathers in basins (near each base, out in the field, a rich one in the center); the rest of the map stays bare. " +
             "Unticked = ash falls in soft patches all over the map.")]
    [SerializeField] private bool useBasins = true;

    [Tooltip("Basins near each base (each side gets the same number, at the same distances).")]
    [SerializeField] private int homeBasins = 2;

    [Tooltip("Distance of the home basins from the base, in cells. A range: picked at random.")]
    [SerializeField] private Vector2 homeBasinDistance = new Vector2(12f, 19f);

    [Tooltip("Pairs of basins out in the field on a 128x128 map (fewer on smaller maps). Each pair: one per side, at about the same distance from its base.")]
    [SerializeField] private int fieldBasinPairs = 5;

    [Tooltip("Basin radius in cells. A range: picked at random.")]
    [SerializeField] private Vector2 basinRadius = new Vector2(5f, 8f);

    [Tooltip("A big, rich basin in the middle of the map (contested).")]
    [SerializeField] private bool centerBasin = true;

    [SerializeField] private float centerBasinRadius = 9f;

    [Tooltip("Around each base, out to this distance, ash always falls (so workers have ash nearby).")]
    [SerializeField] private float ashAroundBases = 26f;

    [Tooltip("Read only: share of the map that gets ash (1 = all of it).")]
    [SerializeField] private float debugAshCoverage = 1f;

    [Tooltip("Seconds a swept cell stays clean before ash starts piling up again.")]
    [SerializeField] private float sweptCooldown = 30f;

    [Tooltip("A cell with at least this much ash counts as a pile: hovering it with workers selected shows the gather cursor, and right-clicking sweeps it.")]
    [SerializeField] private float pileThreshold = 6f;

    [Tooltip("Seconds between updates of the ash amounts and the picture.")]
    [SerializeField] private float updateInterval = 0.5f;

    [Header("Ashfalls")]
    [Tooltip("Ticked = ash falls in waves (ashfalls). Unticked = it falls evenly all the time, at the rates above.")]
    [SerializeField] private bool useAshfalls = true;

    [Tooltip("The match starts as if an ashfall had just ended: piles and clumps already lie on the map.")]
    [SerializeField] private bool startWithFallenAsh = true;

    [Tooltip("How much of a full ashfall lies on the map at the start (0.5 = half).")]
    [Range(0f, 1f)]
    [SerializeField] private float startingFallenAshAmount = 0.5f;

    [Tooltip("No ash ever falls this close to a team's start location (its base). 0 = ash everywhere.")]
    [SerializeField] private float noAshNearBases = 9f;

    [Tooltip("Seconds into the match when the first ashfall starts.")]
    [SerializeField] private float firstAshfallAt = 60f;

    [Tooltip("Seconds from the start of one ashfall to the start of the next.")]
    [SerializeField] private float ashfallInterval = 180f;

    [Tooltip("How long an ashfall lasts, in seconds.")]
    [SerializeField] private float ashfallDuration = 45f;

    [Tooltip("During an ashfall, ash falls this many times faster than the Dark/Lit Rate.")]
    [SerializeField] private float ashfallMultiplier = 4f;

    [Tooltip("Between ashfalls, ash falls at this part of the Dark/Lit Rate (0.1 = 10%).")]
    [Range(0f, 1f)]
    [SerializeField] private float calmMultiplier = 0.1f;

    [Header("Drifts")]
    [Tooltip("How uneven the ash falls (0 = the same everywhere, 0.8 = some patches get almost twice as much, others very little).")]
    [Range(0f, 0.95f)]
    [SerializeField] private float driftStrength = 0.8f;

    [Tooltip("Size of the drifts (smaller = bigger patches).")]
    [SerializeField] private float driftScale = 0.12f;

    [Header("Look")]
    [Tooltip("Color of thin ash.")]
    [SerializeField] private Color ashColor = new Color(0.72f, 0.7f, 0.66f, 1f);

    [Tooltip("Color of piles deep enough to sweep.")]
    [SerializeField] private Color pileColor = new Color(0.86f, 0.8f, 0.7f, 1f);

    [Tooltip("How opaque a completely full cell looks (0-1).")]
    [Range(0f, 1f)]
    [SerializeField] private float maxAlpha = 0.85f;

    [Tooltip("Brightness of ash in darkness (0-1). 1 = same as in light.")]
    [Range(0f, 1f)]
    [SerializeField] private float darkBrightness = 0.55f;

    [Tooltip("Opacity of thin ash (below a pile). Keep low so the ground and the light show through.")]
    [Range(0f, 1f)]
    [SerializeField] private float thinAlpha = 0.18f;

    [Header("3D Ash Clumps")]
    [Tooltip("Show small, irregular 3D clumps of ash on piles you can sweep (more clumps on deeper piles).")]
    [SerializeField] private bool showMounds = true;

    [SerializeField] private Color clumpColor = new Color(0.55f, 0.53f, 0.5f, 1f);

    [Tooltip("How much the clumps glow on their own, so they're faintly visible in darkness too (0-1).")]
    [Range(0f, 1f)]
    [SerializeField] private float clumpGlow = 0.1f;

    [Tooltip("Size of the biggest clumps (world units).")]
    [SerializeField] private float maxClumpSize = 0.5f;

    [Tooltip("How flat the clumps are (height as a part of their size).")]
    [Range(0.1f, 1f)]
    [SerializeField] private float clumpFlatness = 0.35f;

    [Tooltip("Most clumps on one cell (on a completely full cell).")]
    [Range(1, 5)]
    [SerializeField] private int maxClumpsPerCell = 3;

    [Tooltip("Draw order: above the ground, below units and buildings.")]
    [SerializeField] private int sortingOrder = -5;

    [Tooltip("Drag the 'Sprite-Unlit-Default' material here so ash is visible in darkness. If empty, the script tries to find it.")]
    [SerializeField] private Material overlayMaterial;

    [Header("Debug")]
    [Tooltip("Read only: all ash on the map right now.")]
    [SerializeField] private float debugTotalAsh;

    [Tooltip("Read only: cells with a sweepable pile right now.")]
    [SerializeField] private int debugPileCells;

    [Tooltip("Read only: 3D mounds drawn right now (piles you can see).")]
    [SerializeField] private int debugMoundsDrawn;

    [Tooltip("Read only: the material the flat ash layer uses.")]
    [SerializeField] private string debugOverlayMaterial;

    private MapGrid map;
    private LightGrid lightGrid;
    private int width;
    private int height;

    private float[] ash;
    private float[] cleanUntil;
    private float[] noise;
    private float[] drift;
    private bool[] baseArea;
    private readonly List<Matrix4x4> mounds = new List<Matrix4x4>();
    private readonly List<float> moundShades = new List<float>();
    private MaterialPropertyBlock moundBlock;
    private readonly List<Transform> moundPool = new List<Transform>();
    private Transform moundRoot;
    private Material moundMaterial;

    /// <summary>Most mounds shown at once (only piles in view are shown, so this is rarely reached).</summary>
    private const int MaxMounds = 2500;
    private readonly HashSet<Vector2Int> claimed = new HashSet<Vector2Int>();

    private float matchTime;

    private Texture2D texture;
    private Color32[] pixels;
    private float timer;
    private bool initialized;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("More than one AshField in the scene. Destroying the extra one.");
            Destroy(this);
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        map = GetComponent<MapGrid>();

        if (map == null)
        {
            map = MapGrid.Instance;
        }

        lightGrid = LightGrid.Instance;

        if (map == null)
        {
            Debug.LogWarning("AshField: no MapGrid found.");
            return;
        }

        width = map.Width;
        height = map.Height;

        // Big maps: ash falls on fewer patches, so the map isn't buried (each patch still gets the full amount).
        float coverage = Mathf.Clamp01(Mathf.Pow(map.SizeFactor, -bigMapReduction));

        int size = width * height;
        ash = new float[size];
        cleanUntil = new float[size];
        noise = new float[size];
        drift = new float[size];
        pixels = new Color32[size];

        // Drifts: smooth noise decides how much ash each cell gets (about the same total as before).
        Vector2 offset = new Vector2(Random.Range(0f, 1000f), Random.Range(0f, 1000f));

        for (int i = 0; i < size; i++)
        {
            int x = i % width;
            int y = i / width;
            float perlin = Mathf.PerlinNoise(offset.x + x * driftScale, offset.y + y * driftScale);
            drift[i] = Mathf.Max(0.05f, 1f + driftStrength * (Mathf.Clamp01(perlin) * 2f - 1f));
        }

        if (useBasins)
        {
            ApplyBasins();
        }
        else
        {
            ApplyCoverage(coverage);
        }

        for (int i = 0; i < size; i++)
        {
            ash[i] = startingAsh * drift[i];

            // Part of an ashfall already lies on the ground (drifts included), so there are piles to sweep from the start.
            if (startWithFallenAsh)
            {
                float fallen = darkRate * Mathf.Max(1f, ashfallMultiplier) * ashfallDuration * drift[i] * startingFallenAshAmount;
                ash[i] = Mathf.Min(maxAshPerCell, ash[i] + fallen);
            }

            // A little variation per cell, so the drifts look natural.
            noise[i] = Random.Range(0.85f, 1.1f);
        }

        MarkBaseAreas();

        CreateOverlay();
        CreateMoundResources();

        if (GetComponent<AshfallWeather>() == null)
        {
            gameObject.AddComponent<AshfallWeather>();
        }
        initialized = true;
        ClearOccupiedCells();
        ApplyTexture();
    }

    private void OnDestroy()
    {
        GroundHeight.Changed -= RebuildOverlayMesh;

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (!initialized)
        {
            return;
        }

        matchTime += Time.deltaTime;
        timer -= Time.deltaTime;

        if (timer > 0f)
        {
            return;
        }

        timer = updateInterval;

        if (lightGrid == null)
        {
            lightGrid = LightGrid.Instance;
        }

        Accumulate(updateInterval);
        ApplyTexture();
    }



    /// <summary>Ash on a cell (0 outside the map).</summary>
    public float GetAsh(Vector2Int cell)
    {
        return initialized && map.IsInside(cell) ? ash[Index(cell)] : 0f;
    }

    /// <summary>Is there a pile of ash (enough to right-click and sweep) at this world position?</summary>
    public bool IsPileAt(Vector3 worldPosition)
    {
        if (!initialized)
        {
            return false;
        }

        return GetAsh(map.WorldToCell(worldPosition)) >= pileThreshold;
    }

    /// <summary>
    /// Puts ash on a cell (e.g. an Ashborn Vent spewing it out) and returns how much was added.
    /// Works near bases too: vented ground keeps its ash from then on.
    /// Nothing is added under buildings, on cliffs, or above the cell's maximum.
    /// </summary>
    public float AddAsh(Vector2Int cell, float amount)
    {
        if (!initialized || amount <= 0f || !map.IsInside(cell))
        {
            return 0f;
        }

        GridCell gridCell = map.GetCell(cell);

        if (gridCell == null || gridCell.Occupied || !gridCell.Walkable)
        {
            return 0f;
        }

        int index = Index(cell);
        baseArea[index] = false;

        float added = Mathf.Min(amount, maxAshPerCell - ash[index]);

        if (added <= 0f)
        {
            return 0f;
        }

        ash[index] += added;
        return added;
    }

    /// <summary>Removes up to maxAmount ash from a cell and returns how much was taken. The cell then stays clean for a while.</summary>
    public float TakeAsh(Vector2Int cell, float maxAmount)
    {
        if (!initialized || maxAmount <= 0f || !map.IsInside(cell))
        {
            return 0f;
        }

        int index = Index(cell);
        float taken = Mathf.Min(maxAmount, ash[index]);
        ash[index] -= taken;
        cleanUntil[index] = Time.time + sweptCooldown;
        return taken;
    }

    /// <summary>
    /// Finds the best cell to sweep inside an area (lots of ash, not too far away, not taken by another sweeper)
    /// and reserves it. Call Release when done with it.
    /// </summary>
    public bool TryClaimDirtiestCell(Vector3 areaCenter, float radius, float minAsh, Vector3 from, out Vector2Int best)
    {
        return TryClaimDirtiestCell(areaCenter, radius, minAsh, from, null, out best);
    }

    /// <summary>Same, but only cells whose center passes 'isAllowed' are considered (e.g. away from enemy buildings).</summary>
    public bool TryClaimDirtiestCell(Vector3 areaCenter, float radius, float minAsh, Vector3 from, System.Func<Vector3, bool> isAllowed, out Vector2Int best)
    {
        best = default;

        if (!initialized)
        {
            return false;
        }

        Vector2Int center = map.WorldToCell(areaCenter);
        int cellRadius = Mathf.CeilToInt(radius / map.CellSize);
        float bestScore = float.MinValue;
        bool found = false;

        for (int dx = -cellRadius; dx <= cellRadius; dx++)
        {
            for (int dy = -cellRadius; dy <= cellRadius; dy++)
            {
                Vector2Int cell = new Vector2Int(center.x + dx, center.y + dy);

                if (!map.IsInside(cell) || claimed.Contains(cell) || !GridPathfinder.IsWalkable(map, cell))
                {
                    continue;
                }

                Vector3 cellCenter = map.CellToWorldCenter(cell);

                if (Vector2.Distance(cellCenter, areaCenter) > radius)
                {
                    continue;
                }

                float amount = ash[Index(cell)];

                if (amount < minAsh)
                {
                    continue;
                }

                if (isAllowed != null && !isAllowed(cellCenter))
                {
                    continue;
                }

                // Prefer deep ash, but don't walk across the whole area for a little more.
                float score = amount - Vector2.Distance(from, cellCenter) * 0.3f;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = cell;
                    found = true;
                }
            }
        }

        if (found)
        {
            claimed.Add(best);
        }

        return found;
    }

    /// <summary>Frees a cell reserved with TryClaimDirtiestCell.</summary>
    public void Release(Vector2Int cell)
    {
        claimed.Remove(cell);
    }

    /// <summary>Total ash inside an area (used by the AI to pick good sweeping spots).</summary>
    public float TotalAshInArea(Vector3 areaCenter, float radius)
    {
        if (!initialized)
        {
            return 0f;
        }

        Vector2Int center = map.WorldToCell(areaCenter);
        int cellRadius = Mathf.CeilToInt(radius / map.CellSize);
        float total = 0f;

        for (int dx = -cellRadius; dx <= cellRadius; dx++)
        {
            for (int dy = -cellRadius; dy <= cellRadius; dy++)
            {
                Vector2Int cell = new Vector2Int(center.x + dx, center.y + dy);

                if (map.IsInside(cell) && Vector2.Distance(map.CellToWorldCenter(cell), areaCenter) <= radius)
                {
                    total += ash[Index(cell)];
                }
            }
        }

        return total;
    }

    // ---------- Ashfalls ----------

    /// <summary>Is an ashfall going on right now?</summary>
    public bool IsAshfalling => useAshfalls && AshfallTimeLeft > 0f;

    /// <summary>Seconds left of the current ashfall (0 if none).</summary>
    public float AshfallTimeLeft
    {
        get
        {
            if (!useAshfalls || matchTime < firstAshfallAt)
            {
                return 0f;
            }

            float intoCycle = (matchTime - firstAshfallAt) % Mathf.Max(1f, ashfallInterval);
            return intoCycle < ashfallDuration ? ashfallDuration - intoCycle : 0f;
        }
    }

    /// <summary>Seconds until the next ashfall starts (0 while one is going on).</summary>
    public float TimeUntilNextAshfall
    {
        get
        {
            if (!useAshfalls)
            {
                return float.PositiveInfinity;
            }

            if (matchTime < firstAshfallAt)
            {
                return firstAshfallAt - matchTime;
            }

            float interval = Mathf.Max(1f, ashfallInterval);
            float intoCycle = (matchTime - firstAshfallAt) % interval;
            return intoCycle < ashfallDuration ? 0f : interval - intoCycle;
        }
    }

    /// <summary>Whether ashfalls are on at all.</summary>
    public bool UsesAshfalls => useAshfalls;

    /// <summary>How much faster than the base rates ash falls right now.</summary>
    private float WeatherMultiplier => !useAshfalls ? 1f : IsAshfalling ? ashfallMultiplier : calmMultiplier;

    private void Accumulate(float seconds)
    {
        float weather = WeatherMultiplier;

        float now = Time.time;
        float total = 0f;

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                Vector2Int cellPos = new Vector2Int(x, y);
                int index = x + y * width;
                GridCell cell = map.GetCell(cellPos);

                // Nothing piles up under buildings, on cliffs, or in the bases.
                if (cell == null || cell.Occupied || !cell.Walkable || baseArea[index])
                {
                    ash[index] = 0f;
                    continue;
                }

                if (now >= cleanUntil[index])
                {
                    float rate = (IsLit(cellPos) ? litRate : darkRate) * drift[index] * weather;
                    ash[index] = Mathf.Min(maxAshPerCell, ash[index] + rate * seconds);
                }

                total += ash[index];
            }
        }

        debugTotalAsh = Mathf.Round(total);
    }

    private void ClearOccupiedCells()
    {
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                GridCell cell = map.GetCell(new Vector2Int(x, y));

                if (cell != null && (cell.Occupied || !cell.Walkable))
                {
                    ash[x + y * width] = 0f;
                }
            }
        }
    }

    private bool IsLit(Vector2Int cell)
    {
        return lightGrid != null && lightGrid.IsLit(cell);
    }

    private void ApplyTexture()
    {
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                int index = x + y * width;
                float amount = ash[index];
                float fill = maxAshPerCell > 0f ? Mathf.Clamp01(amount / maxAshPerCell) : 0f;

                // Thin ash is only a faint dusting; piles worth sweeping stand out clearly.
                bool pile = amount >= pileThreshold;
                float alpha;

                if (pile)
                {
                    float depth = maxAshPerCell > pileThreshold ? Mathf.Clamp01((amount - pileThreshold) / (maxAshPerCell - pileThreshold)) : 1f;
                    alpha = Mathf.Lerp(0.45f, maxAlpha, depth);
                }
                else
                {
                    alpha = pileThreshold > 0f ? thinAlpha * Mathf.Clamp01(amount / pileThreshold) : 0f;
                }

                alpha = Mathf.Clamp01(alpha * noise[index]);
                Color color = pile ? pileColor : ashColor;

                // Dimmer in darkness, so light still matters.
                float brightness = IsLit(new Vector2Int(x, y)) ? 1f : darkBrightness;

                pixels[index] = new Color32(
                    (byte)(color.r * brightness * 255f),
                    (byte)(color.g * brightness * 255f),
                    (byte)(color.b * brightness * 255f),
                    (byte)(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false);
        RebuildMounds();
    }

    // ---------- 3D mounds ----------

    private void CreateMoundResources()
    {
        if (!showMounds)
        {
            return;
        }

        // At the scene root, so the Grid's scale never changes the mound sizes.
        moundRoot = new GameObject("AshMounds").transform;

        Material source = RuntimeMaterials.PlaceholderLit;

        if (source == null)
        {
            showMounds = false;
            return;
        }

        moundMaterial = new Material(source) { name = "AshMounds" };
        moundMaterial.SetColor("_BaseColor", clumpColor);
        moundMaterial.SetColor("_Color", clumpColor);
        moundMaterial.SetFloat("_Smoothness", 0f);

        // A little self-glow so clumps don't vanish completely in darkness.
        moundMaterial.EnableKeyword("_EMISSION");
        moundMaterial.SetColor("_EmissionColor", clumpColor * clumpGlow);
        moundBlock = new MaterialPropertyBlock();
    }

    /// <summary>One flattened mound per pile cell the player can see right now.</summary>
    private void RebuildMounds()
    {
        mounds.Clear();
        moundShades.Clear();
        debugPileCells = 0;

        for (int i = 0; i < ash.Length; i++)
        {
            if (ash[i] >= pileThreshold)
            {
                debugPileCells++;
            }
        }

        if (!showMounds || moundMaterial == null)
        {
            ShowMoundObjects();
            return;
        }

        FogOfWar fog = FogOfWar.Instance;
        bool useFog = fog != null && fog.FogEnabled;
        float cellSize = map.CellSize;

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                int index = x + y * width;
                float amount = ash[index];

                if (amount < pileThreshold)
                {
                    continue;
                }

                Vector2Int cell = new Vector2Int(x, y);

                if (useFog && !fog.IsVisible(cell))
                {
                    continue;
                }

                float fill = Mathf.Clamp01(amount / maxAshPerCell);
                Vector3 cellCenter = map.CellToWorldCenter(cell);
                cellCenter.z = -GroundHeight.VisualAt(cellCenter);

                // Deeper piles get more clumps; each clump has its own stable random spot, size, turn and shade.
                int clumps = Mathf.Clamp(1 + Mathf.FloorToInt(fill * maxClumpsPerCell), 1, maxClumpsPerCell);

                for (int k = 0; k < clumps; k++)
                {
                    int seed = index * 7 + k * 131;
                    Vector3 offset = new Vector3(Hash(seed) - 0.5f, Hash(seed + 1) - 0.5f, 0f) * (cellSize * 0.9f);
                    float size = maxClumpSize * Mathf.Lerp(0.4f, 1f, Hash(seed + 2)) * Mathf.Lerp(0.6f, 1f, fill);
                    float stretch = Mathf.Lerp(0.6f, 1f, Hash(seed + 3));
                    Quaternion turn = Quaternion.Euler(0f, 0f, Hash(seed + 4) * 180f);

                    // The lower half is under the ground, so only a low clump shows (height is negative z).
                    Vector3 scale = new Vector3(size, size * stretch, size * clumpFlatness * 2f);
                    mounds.Add(Matrix4x4.TRS(cellCenter + offset, turn, scale));
                    moundShades.Add(Mathf.Lerp(0.8f, 1.15f, Hash(seed + 5)));
                }
            }
        }

        ShowMoundObjects();
    }

    /// <summary>Places pooled mound objects on the piles (reused, so nothing is created or destroyed each update).</summary>
    private void ShowMoundObjects()
    {
        int count = Mathf.Min(mounds.Count, MaxMounds);

        while (moundPool.Count < count)
        {
            GameObject mound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            mound.name = "AshMound";
            Destroy(mound.GetComponent<Collider>());
            mound.transform.SetParent(moundRoot, false);

            MeshRenderer renderer = mound.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = moundMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
            moundPool.Add(mound.transform);
        }

        for (int i = 0; i < moundPool.Count; i++)
        {
            Transform mound = moundPool[i];
            bool used = i < count;

            if (mound.gameObject.activeSelf != used)
            {
                mound.gameObject.SetActive(used);
            }

            if (used)
            {
                Matrix4x4 m = mounds[i];
                mound.SetPositionAndRotation(m.GetColumn(3), m.rotation);
                mound.localScale = m.lossyScale;

                // Slightly different shades, so the clumps don't look like copies.
                Color shade = clumpColor * moundShades[i];
                shade.a = 1f;
                MeshRenderer renderer = mound.GetComponent<MeshRenderer>();
                moundBlock.Clear();
                moundBlock.SetColor("_BaseColor", shade);
                renderer.SetPropertyBlock(moundBlock);
            }
        }

        debugMoundsDrawn = count;
    }

    [ContextMenu("Debug: Fill All Ash")]
    private void DebugFillAllAsh()
    {
        if (!initialized)
        {
            return;
        }

        for (int i = 0; i < ash.Length; i++)
        {
            ash[i] = maxAshPerCell * drift[i] * 0.5f + pileThreshold;
        }

        ClearOccupiedCells();
        ApplyTexture();
        Debug.Log($"AshField: filled. {debugPileCells} pile cells, {debugMoundsDrawn} mounds visible.");
    }


    /// <summary>How far the ash layer floats above the ground.</summary>
    private const float AshLift = 0.02f;

    private MeshFilter overlayFilter;

    private void CreateOverlay()
    {
        // One pixel per cell, stretched over the whole map. Bilinear filtering makes soft drifts.
        texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        // A layer lying on the ground (it follows high ground, ramps and rocks), a hair above it.
        GameObject overlayObject = new GameObject("AshOverlay");
        overlayFilter = overlayObject.AddComponent<MeshFilter>();
        overlayFilter.sharedMesh = GroundHeight.BuildMesh(map, true, AshLift);

        MeshRenderer overlay = overlayObject.AddComponent<MeshRenderer>();
        overlay.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        overlay.receiveShadows = false;
        overlay.sortingOrder = sortingOrder;

        // Unlit material, so the ash is visible even where no light shines.
        // The shared one (also used by health bars) is known to work with the 3D renderer.
        Material material = RuntimeMaterials.SpriteUnlit != null ? RuntimeMaterials.SpriteUnlit : overlayMaterial;

        if (material == null)
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");

            if (unlit != null)
            {
                material = new Material(unlit);
            }
            else
            {
                Debug.LogWarning("AshField: couldn't find the unlit sprite shader. Drag 'Sprite-Unlit-Default' into Overlay Material.");
            }
        }

        if (material != null)
        {
            overlay.sharedMaterial = material;
        }

        var block = new MaterialPropertyBlock();
        block.SetTexture("_MainTex", texture);
        overlay.SetPropertyBlock(block);

        debugOverlayMaterial = material != null ? $"{material.name} ({material.shader.name})" : "none";
        GroundHeight.Changed += RebuildOverlayMesh;
    }

    /// <summary>The map was generated again: the ash layer follows the new ground.</summary>
    private void RebuildOverlayMesh()
    {
        if (overlayFilter != null && map != null)
        {
            overlayFilter.sharedMesh = GroundHeight.BuildMesh(map, true, AshLift);
        }
    }

    /// <summary>
    /// Keeps ash only on a share of the map, in big soft patches (the rest gets almost none),
    /// but always around the bases. The share comes from the map size (see Big Map Reduction).
    /// </summary>
    private void ApplyCoverage(float coverage)
    {
        int size = width * height;

        if (coverage >= 0.999f)
        {
            debugAshCoverage = 1f;
            return;
        }

        Vector2 offset = new Vector2(Random.Range(0f, 1000f), Random.Range(0f, 1000f));
        var patch = new float[size];

        for (int i = 0; i < size; i++)
        {
            patch[i] = Mathf.PerlinNoise(offset.x + (i % width) * patchScale, offset.y + (i / width) * patchScale);
        }

        // The noise value above which exactly 'coverage' of the cells lie.
        var sorted = (float[])patch.Clone();
        System.Array.Sort(sorted);
        float threshold = sorted[Mathf.Clamp(Mathf.RoundToInt((1f - coverage) * (size - 1)), 0, size - 1)];

        var bases = new System.Collections.Generic.List<Vector3>();

        foreach (StartLocation location in FindObjectsByType<StartLocation>())
        {
            bases.Add(location.transform.position);
        }

        float covered = 0f;

        for (int i = 0; i < size; i++)
        {
            // Soft patch edges.
            float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(threshold - 0.04f, threshold + 0.04f, patch[i]));

            // Always ash around the bases.
            Vector3 cellCenter = map.CellToWorldCenter(new Vector2Int(i % width, i / width));

            for (int b = 0; b < bases.Count; b++)
            {
                float distance = Vector2.Distance(cellCenter, bases[b]);
                weight = Mathf.Max(weight, Mathf.Clamp01((ashAroundBases - distance) / 6f));
            }

            drift[i] *= weight;
            covered += weight;
        }

        debugAshCoverage = covered / size;
    }

    private readonly List<Vector3> basinCenters = new List<Vector3>();

    /// <summary>The centers of the ash basins (world positions), e.g. for AI workers looking for ash further out.</summary>
    public IReadOnlyList<Vector3> BasinCenters => basinCenters;

    private struct Basin
    {
        public Vector2 Center;
        public float Radius;
    }

    /// <summary>
    /// Ash gathers only in basins: a few near each base, pairs out in the field, and a rich one in the center.
    /// Fair without mirroring: both sides get the same number, and each pair lies at about the same distance
    /// from its own base, but in its own direction.
    /// </summary>
    private void ApplyBasins()
    {
        int size = width * height;
        var basins = new List<Basin>();
        Vector3 player = map.transform.position;
        Vector3 enemy = map.transform.position;
        bool foundPlayer = false;
        bool foundEnemy = false;

        foreach (StartLocation location in FindObjectsByType<StartLocation>())
        {
            if (location.OwnerTeam == TeamId.Player && !foundPlayer)
            {
                player = location.transform.position;
                foundPlayer = true;
            }
            else if (location.OwnerTeam == TeamId.Enemy && !foundEnemy)
            {
                enemy = location.transform.position;
                foundEnemy = true;
            }
        }

        float mapScale = Mathf.Clamp01(map.SizeFactor / 3.2f);

        // Home basins: the same distances for both sides, each in its own random direction.
        for (int i = 0; i < homeBasins; i++)
        {
            float distance = Random.Range(homeBasinDistance.x, homeBasinDistance.y);
            float radius = Random.Range(basinRadius.x, basinRadius.y);
            AddBasinAt(basins, player, enemy, distance, radius, 0.35f);
            AddBasinAt(basins, enemy, player, distance, radius, 0.35f);
        }

        // Field basins in pairs: about the same distance from each base.
        float between = Vector2.Distance(player, enemy);
        int pairs = Mathf.Max(0, Mathf.RoundToInt(fieldBasinPairs * mapScale));

        for (int i = 0; i < pairs; i++)
        {
            float distance = Random.Range(between * 0.28f, between * 0.48f);
            float radius = Random.Range(basinRadius.x, basinRadius.y);
            AddBasinAt(basins, player, enemy, distance, radius, 1f);
            AddBasinAt(basins, enemy, player, distance, radius, 1f);
        }

        if (centerBasin)
        {
            basins.Add(new Basin { Center = (player + enemy) * 0.5f, Radius = centerBasinRadius * Mathf.Lerp(0.6f, 1f, mapScale) });
        }

        // Soft basin edges with a noisy outline; outside the basins almost nothing falls.
        Vector2 noiseOffset = new Vector2(Random.Range(0f, 500f), Random.Range(0f, 500f));
        float covered = 0f;

        for (int i = 0; i < size; i++)
        {
            Vector3 cellCenter = map.CellToWorldCenter(new Vector2Int(i % width, i / width));
            float weight = 0f;

            for (int b = 0; b < basins.Count; b++)
            {
                float distance = Vector2.Distance(cellCenter, basins[b].Center);
                float edge = basins[b].Radius * (1f + (Mathf.PerlinNoise(cellCenter.x * 0.18f + noiseOffset.x, cellCenter.y * 0.18f + noiseOffset.y) - 0.5f) * 0.6f);
                weight = Mathf.Max(weight, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((edge - distance) / 3f)));
            }

            drift[i] *= weight;
            covered += weight;
        }

        basinCenters.Clear();

        for (int b = 0; b < basins.Count; b++)
        {
            basinCenters.Add(new Vector3(basins[b].Center.x, basins[b].Center.y, 0f));
        }

        debugAshCoverage = covered / size;
    }

    /// <summary>
    /// Adds a basin about 'distance' from 'home', in a random direction that points at most 'spread'
    /// (0..1 of a half turn) away from the way toward 'other'. Prefers open ground; keeps basins apart.
    /// </summary>
    private void AddBasinAt(List<Basin> basins, Vector3 home, Vector3 other, float distance, float radius, float spread)
    {
        Vector2 toward = ((Vector2)(other - home)).normalized;

        if (toward.sqrMagnitude < 0.01f)
        {
            toward = Vector2.right;
        }

        float baseAngle = Mathf.Atan2(toward.y, toward.x);
        Vector2 best = home;
        float bestScore = float.MinValue;

        for (int tries = 0; tries < 25; tries++)
        {
            float angle = baseAngle + Random.Range(-1f, 1f) * Mathf.PI * spread;
            float reach = distance * Random.Range(0.92f, 1.08f);
            Vector2 point = (Vector2)home + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * reach;

            Vector2Int cell = map.WorldToCell(point);

            if (!map.IsInside(cell))
            {
                continue;
            }

            // Mostly open ground, inside the map, and not on top of another basin.
            float score = OpenShare(point, radius);

            for (int b = 0; b < basins.Count; b++)
            {
                if (Vector2.Distance(point, basins[b].Center) < radius + basins[b].Radius + 3f)
                {
                    score -= 1f;
                }
            }

            score -= EdgePenalty(point, radius);

            if (score > bestScore)
            {
                bestScore = score;
                best = point;
            }
        }

        basins.Add(new Basin { Center = best, Radius = radius });
    }

    /// <summary>Share of walkable cells within a radius (0..1).</summary>
    private float OpenShare(Vector2 center, float radius)
    {
        int open = 0;
        int total = 0;
        int reach = Mathf.CeilToInt(radius);
        Vector2Int middle = map.WorldToCell(center);

        for (int dx = -reach; dx <= reach; dx += 2)
        {
            for (int dy = -reach; dy <= reach; dy += 2)
            {
                if (dx * dx + dy * dy > reach * reach)
                {
                    continue;
                }

                GridCell cell = map.GetCell(middle + new Vector2Int(dx, dy));
                total++;

                if (cell != null && cell.Walkable)
                {
                    open++;
                }
            }
        }

        return total > 0 ? open / (float)total : 0f;
    }

    /// <summary>Basins sticking out of the map are worth less.</summary>
    private float EdgePenalty(Vector2 point, float radius)
    {
        Vector2 min = map.BoundsMin;
        Vector2 max = map.BoundsMax;
        float inside = Mathf.Min(point.x - min.x, point.y - min.y, max.x - point.x, max.y - point.y);
        return inside < radius ? (radius - inside) / Mathf.Max(1f, radius) : 0f;
    }

    /// <summary>A stable pseudo-random number (0-1) for a seed, so clumps keep their look between updates.</summary>
    private static float Hash(int seed)
    {
        float v = Mathf.Sin(seed * 12.9898f + 78.233f) * 43758.5453f;
        return v - Mathf.Floor(v);
    }

    /// <summary>Marks the cells around each start location as base ground: no ash falls there.</summary>
    private void MarkBaseAreas()
    {
        baseArea = new bool[width * height];

        if (noAshNearBases <= 0f)
        {
            return;
        }

        foreach (StartLocation location in FindObjectsByType<StartLocation>())
        {
            Vector3 center = location.transform.position;

            for (int i = 0; i < baseArea.Length; i++)
            {
                Vector3 cellCenter = map.CellToWorldCenter(new Vector2Int(i % width, i / width));

                if (Vector2.Distance(cellCenter, center) <= noAshNearBases)
                {
                    baseArea[i] = true;
                    ash[i] = 0f;
                }
            }
        }
    }

    private int Index(Vector2Int cell)
    {
        return cell.x + cell.y * width;
    }
}