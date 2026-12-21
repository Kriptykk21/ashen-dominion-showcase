using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Calculates the light level of every map cell from all active LightSources.
/// Light needs a clear line from the source: cliffs and walls (cells that block light) cast shadows.
/// Darkness sources (the Cult's Eclipse Totems) then remove light around them.
/// This is the gameplay source of truth for light: buildings, units and fog of war
/// read light from here, never from the visual URP lights.
/// Attach to the same object as MapGrid.
/// </summary>
[RequireComponent(typeof(MapGrid))]
public class LightGrid : MonoBehaviour
{
    public static LightGrid Instance { get; private set; }

    [Header("Rules")]
    [Tooltip("A cell counts as 'lit' when its light level is at or above this value.")]
    [Range(0f, 1f)]
    [SerializeField] private float litThreshold = 0.25f;

    [Header("Debug")]
    [Tooltip("Show light levels as yellow squares in the Scene view (Play mode only).")]
    [SerializeField] private bool drawLightGizmos = true;

    [Tooltip("Log the light level of the clicked cell to the Console.")]
    [SerializeField] private bool logClickedCellLight = true;

    private static bool isDirty = true;

    private MapGrid map;
    private Camera mainCamera;

    public float LitThreshold => litThreshold;

    /// <summary>Call this whenever a light source changes. The grid recalculates at the end of the frame.</summary>
    public static void MarkDirty()
    {
        isDirty = true;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("More than one LightGrid in the scene. Destroying the extra one.");
            Destroy(this);
            return;
        }

        Instance = this;
        map = GetComponent<MapGrid>();
    }

    private void Start()
    {
        mainCamera = Camera.main;
        isDirty = true;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (logClickedCellLight)
        {
            LogClickedCell();
        }
    }

    private void LateUpdate()
    {
        if (isDirty)
        {
            Recalculate();
        }
    }

    /// <summary>Recalculates the light level of every cell from scratch.</summary>
    public void Recalculate()
    {
        if (map == null)
        {
            return;
        }

        for (int x = 0; x < map.Width; x++)
        {
            for (int y = 0; y < map.Height; y++)
            {
                GridCell cell = map.GetCell(new Vector2Int(x, y));

                if (cell != null)
                {
                    cell.Light = 0f;
                }
            }
        }

        var sources = LightSource.Active;

        for (int i = 0; i < sources.Count; i++)
        {
            LightSource source = sources[i];

            if (source != null && source.IsLit && source.Radius > 0f)
            {
                ApplySource(source);
            }
        }

        // Artificial darkness is applied after all light, so it dims beacons and lanterns.
        var darkness = DarknessSource.Active;

        for (int i = 0; i < darkness.Count; i++)
        {
            if (darkness[i] != null && darkness[i].Radius > 0f)
            {
                ApplyDarkness(darkness[i]);
            }
        }

        isDirty = false;
    }

    private void ApplySource(LightSource source)
    {
        Vector3 sourcePos = source.transform.position;
        Vector2Int centerCell = map.WorldToCell(sourcePos);
        int cellRadius = Mathf.CeilToInt(source.Radius / map.CellSize);

        for (int dx = -cellRadius; dx <= cellRadius; dx++)
        {
            for (int dy = -cellRadius; dy <= cellRadius; dy++)
            {
                Vector2Int cellPos = new Vector2Int(centerCell.x + dx, centerCell.y + dy);
                GridCell cell = map.GetCell(cellPos);

                if (cell == null)
                {
                    continue;
                }

                Vector3 cellCenter = map.CellToWorldCenter(cellPos);
                float distance = Vector2.Distance(cellCenter, sourcePos);

                if (distance > source.Radius)
                {
                    continue;
                }

                // Shadows: something in the way stops the light.
                if (!map.HasClearSight(centerCell, cellPos))
                {
                    continue;
                }

                float value = Mathf.Clamp01(source.Intensity * Falloff(distance, source));

                // Overlapping lights don't stack, the brightest one wins.
                if (value > cell.Light)
                {
                    cell.Light = value;
                }
            }
        }
    }

    private void ApplyDarkness(DarknessSource source)
    {
        Vector3 sourcePos = source.transform.position;
        Vector2Int centerCell = map.WorldToCell(sourcePos);
        int cellRadius = Mathf.CeilToInt(source.Radius / map.CellSize);

        for (int dx = -cellRadius; dx <= cellRadius; dx++)
        {
            for (int dy = -cellRadius; dy <= cellRadius; dy++)
            {
                Vector2Int cellPos = new Vector2Int(centerCell.x + dx, centerCell.y + dy);
                GridCell cell = map.GetCell(cellPos);

                if (cell == null || cell.Light <= 0f)
                {
                    continue;
                }

                float distance = Vector2.Distance(map.CellToWorldCenter(cellPos), sourcePos);
                float amount = source.DarknessAt(distance);

                // Rock stops darkness like it stops light.
                if (amount <= 0f || !map.HasClearSight(centerCell, cellPos))
                {
                    continue;
                }

                cell.Light = Mathf.Max(0f, cell.Light - amount);
            }
        }
    }

    private static float Falloff(float distance, LightSource source)
    {
        float inner = source.Radius * source.InnerRadiusRatio;

        if (distance <= inner)
        {
            return 1f;
        }

        float outerRange = source.Radius - inner;

        if (outerRange <= 0f)
        {
            return 1f;
        }

        return 1f - (distance - inner) / outerRange;
    }

    /// <summary>Light level of a cell from 0 to 1. Returns 0 outside the map.</summary>
    public float GetLight(Vector2Int cellPos)
    {
        GridCell cell = map != null ? map.GetCell(cellPos) : null;
        return cell != null ? cell.Light : 0f;
    }

    /// <summary>Light level at a world position from 0 to 1.</summary>
    public float GetLightAtWorld(Vector3 worldPosition)
    {
        return map != null ? GetLight(map.WorldToCell(worldPosition)) : 0f;
    }

    /// <summary>Is this cell bright enough to count as lit?</summary>
    public bool IsLit(Vector2Int cellPos)
    {
        return ForceAllLit || GetLight(cellPos) >= litThreshold;
    }

    /// <summary>While true (the Sunblaze Omen), every cell counts as lit for the game rules.</summary>
    public static bool ForceAllLit { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForceAllLit()
    {
        ForceAllLit = false;
    }

    // A new match never starts in a Sunblaze left over from the last one.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void SubscribeSceneReset()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= ResetOnSceneLoad;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += ResetOnSceneLoad;
    }

    private static void ResetOnSceneLoad(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        ForceAllLit = false;
    }

    /// <summary>Is this world position bright enough to count as lit?</summary>
    public bool IsLitAtWorld(Vector3 worldPosition)
    {
        return ForceAllLit || GetLightAtWorld(worldPosition) >= litThreshold;
    }

    private void LogClickedCell()
    {
        if (mainCamera == null || map == null)
        {
            return;
        }

        Mouse mouse = Mouse.current;

        if (mouse == null || !mouse.leftButton.wasPressedThisFrame)
        {
            return;
        }

        Vector2 screenPos = mouse.position.ReadValue();
        Vector3 worldPos = GroundPicker.ScreenToGround(mainCamera, screenPos);
        Vector2Int cellPos = map.WorldToCell(worldPos);

        if (!map.IsInside(cellPos))
        {
            Debug.Log($"Clicked outside the map at {cellPos}");
            return;
        }

        float light = GetLight(cellPos);
        string state = light >= litThreshold ? "LIT" : "DARK";
        Debug.Log($"Cell {cellPos} | light {light:0.00} | {state}");
    }

    private void OnDrawGizmos()
    {
        if (!drawLightGizmos || !Application.isPlaying || map == null)
        {
            return;
        }

        Vector3 size = new Vector3(map.CellSize * 0.9f, map.CellSize * 0.9f, 0f);

        for (int x = 0; x < map.Width; x++)
        {
            for (int y = 0; y < map.Height; y++)
            {
                Vector2Int cellPos = new Vector2Int(x, y);
                GridCell cell = map.GetCell(cellPos);

                if (cell == null || cell.Light <= 0f)
                {
                    continue;
                }

                bool lit = cell.Light >= litThreshold;
                Gizmos.color = lit
                    ? new Color(1f, 0.85f, 0.2f, 0.15f + cell.Light * 0.45f)
                    : new Color(1f, 0.4f, 0.1f, 0.15f);

                Gizmos.DrawCube(map.CellToWorldCenter(cellPos), size);
            }
        }
    }
}