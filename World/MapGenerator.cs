using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds the map's terrain from a seed when the match starts:
/// - Bases, one of two styles (picked at random each match, or fixed):
///   Plateau = the base stands on high ground, ringed by a cliff with two ramps (the chokepoints).
///   Canyon  = the base lies in a valley, ringed by tall rock walls with two narrow passes.
/// - Hills: a few raised hills with one ramp each in the contested middle (vision and a strong spot to hold).
/// - Rock formations all over the map (also on high ground), never on ramps, passes or near the bases;
///   the very center stays open (ember falls favor the center).
/// - Each side gets its own layout (its own rim shape, ramps and rocks), but by the same rules:
///   the same base style, rim distance, number of ramps, hills and rock formations, so it's fair without looking mirrored.
/// - Every open cell is reachable: closed-off pockets become rock, and a layout without a path between
///   the bases is thrown away and tried again with the next seed.
/// Cliffs and rocks block movement and building; rocks also block light and sight.
/// Units on low ground can't see up onto high ground (see GroundHeight and FogOfWar).
/// The 3D look (smooth slopes, craggy rocks, cracks) is made by GroundSurface from these heights.
/// Bases are found by the Start Locations in the scene.
/// All distances are tuned for a 40x40 map and grow with bigger maps.
/// Put this on the Grid object (with MapGrid).
/// </summary>
[DefaultExecutionOrder(-90)]
[RequireComponent(typeof(MapGrid))]
public class MapGenerator : MonoBehaviour
{
    public enum BaseStyle
    {
        Random,
        Plateau,
        Canyon
    }

    [Header("Seed")]
    [Tooltip("Ticked = a new layout every match. Unticked = always the seed below.")]
    [SerializeField] private bool randomSeedEachMatch = true;

    [SerializeField] private int seed = 12345;

    [Tooltip("Read only: the seed used for the current map (copy it to replay a layout).")]
    [SerializeField] private int usedSeed;

    [Tooltip("Read only: the base style of the current map.")]
    [SerializeField] private BaseStyle usedBaseStyle;

    [Header("Bases")]
    [Tooltip("Plateau = bases on high ground with ramps. Canyon = bases in a valley behind rock walls. Random = picked each match.")]
    [SerializeField] private BaseStyle baseStyle = BaseStyle.Random;

    [Tooltip("Cells within this distance of a base (Start Location) stay clear.")]
    [SerializeField] private float baseClearRadius = 7f;

    [Tooltip("Cells within this distance of other buildings and starting units stay clear.")]
    [SerializeField] private float objectClearRadius = 2.5f;

    [Header("High Ground")]
    [Tooltip("How much higher high ground is than low ground (world units).")]
    [SerializeField] private float levelHeight = 1.6f;

    [Tooltip("How far the base area reaches from the base toward the enemy, in cells (the cliff or canyon wall is there).")]
    [SerializeField] private float plateauDistance = 20f;

    [Tooltip("On small maps: where the cliff crosses the line between the bases at most (0 = own base, 0.5 = map center).")]
    [SerializeField] private Vector2 ridgePosition = new Vector2(0.30f, 0.34f);

    [Tooltip("Half thickness of the cliff in cells.")]
    [SerializeField] private float cliffThickness = 1f;

    [Tooltip("Half width of each ramp in cells (2 = about 4 cells wide, more on big maps).")]
    [SerializeField] private float gapHalfWidth = 2f;

    [Tooltip("Half length of each ramp in cells (more on big maps).")]
    [SerializeField] private float rampHalfLength = 2.5f;

    [Tooltip("Where the two ramps lie along the cliff (0 = on the line between the bases, 1 = at the map edge). A range: picked at random.")]
    [SerializeField] private Vector2 rampPosition = new Vector2(0.3f, 0.7f);

    [Tooltip("How round the rim around a base is (0 = a straight line across the corner, 1 = a circle around the base).")]
    [Range(0f, 1f)]
    [SerializeField] private float rimRoundness = 0.55f;

    [Tooltip("How much the rim wobbles in and out, in cells (more on big maps).")]
    [SerializeField] private float rimWobble = 2.2f;

    [Header("Canyon")]
    [Tooltip("Half thickness of a canyon wall in cells.")]
    [SerializeField] private float canyonWallThickness = 2f;

    [Tooltip("How high the canyon walls rise (world units).")]
    [SerializeField] private float canyonWallHeight = 3f;

    [Tooltip("Width of the passes through the canyon wall, as a part of a ramp's width.")]
    [Range(0.4f, 1f)]
    [SerializeField] private float passWidth = 0.75f;

    [Header("Hills")]
    [Tooltip("Raised hills on each side of the middle (mirrored to the other side).")]
    [SerializeField] private int hillsPerSide = 2;

    [Tooltip("Hill radius in cells (more on big maps). A range: picked at random.")]
    [SerializeField] private Vector2 hillRadius = new Vector2(3f, 4.5f);

    [Header("Rock Formations")]
    [Tooltip("Number of rock formations on each half of the map (more on big maps). A range: picked at random.")]
    [SerializeField] private Vector2Int ruinCount = new Vector2Int(5, 8);

    [Tooltip("Size (radius in cells) of a rock formation (more on big maps). A range: picked at random.")]
    [SerializeField] private Vector2 ruinRadius = new Vector2(0.8f, 2f);

    [Tooltip("Share of rock formations that are big (twice the size).")]
    [Range(0f, 1f)]
    [SerializeField] private float bigRuinShare = 0.2f;

    [Tooltip("How high the rock formations rise above the ground (world units).")]
    [SerializeField] private float rockHeight = 1.8f;

    [Tooltip("The map center stays open within this many cells (more on big maps).")]
    [SerializeField] private float centerClearRadius = 4f;

    [Header("Detail")]
    [Tooltip("Height points per cell side for the ground's shape (2 = smooth slopes and rocks).")]
    [Range(1, 3)]
    [SerializeField] private int subdivisions = 2;

    [Tooltip("Tries with new seeds if a layout leaves the bases unconnected.")]
    [SerializeField] private int maxAttempts = 20;

    private struct Hill
    {
        public Vector2 Center;
        public float Radius;
        public float RampAngle;
    }

    private struct Ruin
    {
        public Vector2 Center;
        public float Radius;
        public float Height;
    }

    /// <summary>The geometry of one layout (the player's half; the other half is its mirror image).</summary>
    private class Layout
    {
        public bool Canyon;
        public Vector2 Start;
        public Vector2 Along;
        public Vector2 Across;
        public float RidgeDistance;
        public float GapA;
        public float GapB;
        public float GapHalf;
        public float RampHalf;
        public float Center;
        public float Wobble;
        public Vector2 NoiseOffset;
        public readonly List<Hill> Hills = new List<Hill>();
        public readonly List<Ruin> Ruins = new List<Ruin>();
    }

    private MapGrid map;
    private Vector2Int playerBase;
    private Vector2Int enemyBase;
    private readonly List<Vector2> clearPoints = new List<Vector2>();
    private readonly List<float> clearRadii = new List<float>();

    public int UsedSeed => usedSeed;

    private void Awake()
    {
        map = GetComponent<MapGrid>();
        Generate(randomSeedEachMatch ? Random.Range(1, int.MaxValue) : seed);
    }

    /// <summary>Clears the terrain and builds a new layout from the seed.</summary>
    public void Generate(int newSeed)
    {
        if (map == null)
        {
            return;
        }

        CollectClearAreas();
        int count = map.Width * map.Height;

        for (int attempt = 0; attempt < Mathf.Max(1, maxAttempts); attempt++)
        {
            int trySeed = newSeed + attempt;
            map.ClearObstacles();

            // What both sides share (fairness), then each side's own layout.
            var shared = new System.Random(trySeed);
            bool canyon = baseStyle == BaseStyle.Canyon || (baseStyle == BaseStyle.Random && shared.NextDouble() < 0.5);
            float ridgeFraction = Range(shared, ridgePosition.x, ridgePosition.y);
            int ruinsPerSide = shared.Next(ruinCount.x, ruinCount.y + 1);
            Layout mine = PlanLayout(shared.Next(), playerBase, enemyBase, canyon, ridgeFraction, ruinsPerSide);
            Layout theirs = PlanLayout(shared.Next(), enemyBase, playerBase, canyon, ridgeFraction, ruinsPerSide);

            var levels = new float[count];
            var kinds = new GroundHeight.CellKind[count];
            var rockHeights = new float[count];
            FillCells(mine, theirs, levels, kinds, rockHeights);

            if (ConnectAndFill(kinds, rockHeights))
            {
                ApplyToMap(mine, theirs, levels, kinds, rockHeights, trySeed);
                usedSeed = trySeed;
                usedBaseStyle = canyon ? BaseStyle.Canyon : BaseStyle.Plateau;
                Debug.Log($"Map generated with seed {trySeed} ({map.Width}x{map.Height}, {usedBaseStyle} bases).");
                return;
            }
        }

        map.ClearObstacles();
        GroundHeight.BuildFlat(map);
        map.NotifyObstaclesChanged();
        Debug.LogWarning("MapGenerator: no connected layout found, using an open, flat map.");
    }

    [ContextMenu("Regenerate (Play mode)")]
    private void Regenerate()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("Regenerate only works in Play mode.");
            return;
        }

        Generate(Random.Range(1, int.MaxValue));
    }

    // ---------- Clear areas ----------

    private void CollectClearAreas()
    {
        clearPoints.Clear();
        clearRadii.Clear();

        bool foundPlayer = false;
        bool foundEnemy = false;

        foreach (StartLocation location in FindObjectsByType<StartLocation>())
        {
            Vector2Int cell = map.WorldToCell(location.transform.position);
            clearPoints.Add(location.transform.position);
            clearRadii.Add(baseClearRadius);

            if (location.OwnerTeam == TeamId.Player && !foundPlayer)
            {
                playerBase = cell;
                foundPlayer = true;
            }
            else if (location.OwnerTeam == TeamId.Enemy && !foundEnemy)
            {
                enemyBase = cell;
                foundEnemy = true;
            }
        }

        foreach (Building building in FindObjectsByType<Building>())
        {
            clearPoints.Add(building.transform.position);
            clearRadii.Add(objectClearRadius + 1.5f);
        }

        foreach (Unit unit in FindObjectsByType<Unit>())
        {
            clearPoints.Add(unit.transform.position);
            clearRadii.Add(objectClearRadius);
        }

        // No start locations: assume opposite corners.
        if (!foundPlayer)
        {
            playerBase = new Vector2Int(Mathf.RoundToInt(map.Width * 0.12f), Mathf.RoundToInt(map.Height * 0.12f));
        }

        if (!foundEnemy)
        {
            enemyBase = Mirror(playerBase);
        }
    }

    // ---------- Planning ----------

    /// <summary>One side's layout: its base rim, ramps, hills and rocks, all in its own half of the map.</summary>
    private Layout PlanLayout(int layoutSeed, Vector2Int ownBase, Vector2Int otherBase, bool canyon, float ridgeFraction, int ruinsPerSide)
    {
        var random = new System.Random(layoutSeed);
        int width = map.Width;
        int height = map.Height;
        var layout = new Layout();

        layout.Canyon = canyon;

        // Axis from this side's base to the other base.
        layout.Start = ownBase;
        Vector2 axis = (Vector2)otherBase - layout.Start;
        float length = Mathf.Max(1f, axis.magnitude);
        layout.Along = axis / length;
        layout.Across = new Vector2(-layout.Along.y, layout.Along.x);
        Vector2 center = new Vector2((width - 1) * 0.5f, (height - 1) * 0.5f);

        // The values are tuned for a 40x40 map; bigger maps scale distances and counts up.
        float sizeFactor = Mathf.Max(1f, Mathf.Min(width, height) / 40f);
        float grow = Mathf.Sqrt(sizeFactor);
        layout.Center = centerClearRadius * sizeFactor;
        layout.GapHalf = gapHalfWidth * grow * (layout.Canyon ? passWidth : 1f);
        layout.RampHalf = rampHalfLength * grow;
        layout.Wobble = rimWobble * grow;
        layout.NoiseOffset = new Vector2(Range(random, 0f, 500f), Range(random, 0f, 500f));

        // Where the cliff / canyon wall is: a fixed distance from the base, but never past the ridge position on small maps.
        float ridgeT = Mathf.Min(ridgeFraction, plateauDistance / length);
        layout.RidgeDistance = ridgeT * length;

        // The two ramps (or passes) along the cliff, on either side of the line between the bases.
        float halfChord = HalfChord(layout.Start + layout.Along * layout.RidgeDistance, layout.Across);
        layout.GapA = -Range(random, rampPosition.x, rampPosition.y) * halfChord;
        layout.GapB = Range(random, rampPosition.x, rampPosition.y) * halfChord;

        float wall = layout.Canyon ? canyonWallThickness : cliffThickness;
        float minFieldT = (layout.RidgeDistance + Mathf.Max(layout.RampHalf, wall * 1.4f) + layout.Wobble + 6f) / length;

        // Hills in the player's half of the middle.
        for (int i = 0; i < hillsPerSide; i++)
        {
            for (int tries = 0; tries < 40; tries++)
            {
                float radius = Range(random, hillRadius.x, hillRadius.y) * grow;
                float t = Range(random, minFieldT, 0.42f);
                float s = Range(random, -length * 0.4f, length * 0.4f);
                Vector2 point = layout.Start + layout.Along * (t * length) + layout.Across * s;

                if (point.x < radius + 4f || point.y < radius + 4f || point.x >= width - radius - 4f || point.y >= height - radius - 4f)
                {
                    continue;
                }

                if (Vector2.Distance(point, center) <= layout.Center + radius + 2f
                    || !InHalf(point, ownBase, otherBase) || BisectorDistance(point) < radius + 6f)
                {
                    continue;
                }

                bool overlaps = false;

                for (int h = 0; h < layout.Hills.Count && !overlaps; h++)
                {
                    overlaps = Vector2.Distance(point, layout.Hills[h].Center) < radius + layout.Hills[h].Radius + 6f;
                }

                if (overlaps || NearClearArea(point, radius + 3f))
                {
                    continue;
                }

                layout.Hills.Add(new Hill { Center = point, Radius = radius, RampAngle = Range(random, 0f, Mathf.PI * 2f) });
                break;
            }
        }

        // Rock formations anywhere on the player's half (high ground and low ground).
        int count = Mathf.RoundToInt(ruinsPerSide * sizeFactor * sizeFactor);

        for (int i = 0; i < count; i++)
        {
            for (int tries = 0; tries < 30; tries++)
            {
                Vector2 point = new Vector2(Range(random, 0f, width - 1), Range(random, 0f, height - 1));

                // Only this side's half (the other side plans its own).
                if (!InHalf(point, ownBase, otherBase))
                {
                    continue;
                }

                float radius = Range(random, ruinRadius.x, ruinRadius.y) * grow;

                if (random.NextDouble() < bigRuinShare)
                {
                    radius *= 2f;
                }

                // Not cut off by the middle line.
                if (BisectorDistance(point) < radius + 2f)
                {
                    continue;
                }

                if (Vector2.Distance(point, center) <= layout.Center + radius || NearClearArea(point, radius + 2f)
                    || NearRamp(layout, point, radius + 3f) || NearHill(layout, point, radius + 3f))
                {
                    continue;
                }

                float heightScale = Range(random, 0.75f, 1.3f);
                layout.Ruins.Add(new Ruin { Center = point, Radius = radius, Height = rockHeight * heightScale });
                break;
            }
        }

        return layout;
    }

    // ---------- Cells ----------

    private void FillCells(Layout mine, Layout theirs, float[] levels, GroundHeight.CellKind[] kinds, float[] rockHeights)
    {
        for (int x = 0; x < map.Width; x++)
        {
            for (int y = 0; y < map.Height; y++)
            {
                Vector2Int cell = new Vector2Int(x, y);
                Vector2 point = cell;

                // Each half follows its own side's layout.
                Layout layout = InHalf(point, playerBase, enemyBase) ? mine : theirs;

                var kind = GroundHeight.CellKind.Ground;
                float rock = 0f;
                float level = Level(layout, point);
                Classify(layout, point, ref kind, ref rock);

                // Bases, buildings and units keep their ground (a cleared cliff becomes a ramp, never a hole).
                if (IsBlocked(kind) && MustStayClear(cell))
                {
                    kind = kind == GroundHeight.CellKind.Cliff ? GroundHeight.CellKind.Ramp : GroundHeight.CellKind.Ground;
                }

                int index = Index(cell);
                levels[index] = level;
                kinds[index] = kind;
                rockHeights[index] = kind == GroundHeight.CellKind.Rock ? rock : 0f;
            }
        }
    }

    /// <summary>What a cell is: ramp, cliff, rock or open ground (and how high its rock is).</summary>
    private void Classify(Layout layout, Vector2 p, ref GroundHeight.CellKind kind, ref float rock)
    {
        Edge(layout, p, out float s, out float d);
        bool inGap = Mathf.Abs(s - layout.GapA) <= layout.GapHalf || Mathf.Abs(s - layout.GapB) <= layout.GapHalf;
        bool besideGap = !inGap && (Mathf.Abs(s - layout.GapA) <= layout.GapHalf + 1.5f || Mathf.Abs(s - layout.GapB) <= layout.GapHalf + 1.5f);

        if (layout.Canyon)
        {
            // Tall rock walls with two narrow passes.
            if (Mathf.Abs(d) <= WallThickness(layout, s) && !inGap)
            {
                kind = GroundHeight.CellKind.Rock;
                rock = canyonWallHeight * Mathf.Lerp(0.85f, 1.15f, Mathf.PerlinNoise(p.x * 0.3f, p.y * 0.3f));
                return;
            }
        }
        else
        {
            if (Mathf.Abs(d) <= layout.RampHalf && inGap)
            {
                kind = GroundHeight.CellKind.Ramp;
                return;
            }

            if (Mathf.Abs(d) <= cliffThickness || (Mathf.Abs(d) <= layout.RampHalf && besideGap))
            {
                kind = GroundHeight.CellKind.Cliff;
                return;
            }
        }

        // Hills: top, cliff rim or ramp.
        for (int h = 0; h < layout.Hills.Count; h++)
        {
            Hill hill = layout.Hills[h];
            Vector2 toCell = p - hill.Center;
            float r = toCell.magnitude;

            if (r > hill.Radius + 4f)
            {
                continue;
            }

            if (OnHillRamp(hill, toCell, layout.GapHalf))
            {
                kind = r > hill.Radius - 1f ? GroundHeight.CellKind.Ramp : GroundHeight.CellKind.Ground;
                return;
            }

            if (r > hill.Radius - 1f && r <= hill.Radius)
            {
                kind = GroundHeight.CellKind.Cliff;
                return;
            }

            if (r <= hill.Radius - 1f)
            {
                break;
            }
        }

        // Rock formations with organic edges.
        for (int i = 0; i < layout.Ruins.Count; i++)
        {
            Ruin ruin = layout.Ruins[i];
            float edge = (Mathf.PerlinNoise(p.x * 0.45f + i * 3.7f, p.y * 0.45f + 1.3f) - 0.5f) * ruin.Radius * 0.6f;

            if (Vector2.Distance(p, ruin.Center) <= ruin.Radius + edge)
            {
                kind = GroundHeight.CellKind.Rock;
                rock = ruin.Height;
                return;
            }
        }
    }

    /// <summary>
    /// The smooth ground level at any point (0 low, 1 high; ramps in between), in the player's half.
    /// Cliffs fall off smoothly inside their (blocked) cells, so outlines are curves, not steps.
    /// </summary>
    private float Level(Layout layout, Vector2 p)
    {
        Edge(layout, p, out float s, out float d);
        float level = 0f;

        if (!layout.Canyon)
        {
            bool inGap = Mathf.Abs(s - layout.GapA) <= layout.GapHalf || Mathf.Abs(s - layout.GapB) <= layout.GapHalf;

            if (inGap && Mathf.Abs(d) <= layout.RampHalf)
            {
                return Mathf.Clamp01(0.5f - d / (2f * layout.RampHalf));
            }

            // High ground on the base's side, falling off across the cliff.
            level = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-cliffThickness, cliffThickness, d));
        }

        // Hills (only out in the field).
        for (int h = 0; h < layout.Hills.Count; h++)
        {
            Hill hill = layout.Hills[h];
            Vector2 toCell = p - hill.Center;
            float r = toCell.magnitude;

            if (r > hill.Radius + 4f)
            {
                continue;
            }

            if (OnHillRamp(hill, toCell, layout.GapHalf))
            {
                return Mathf.Max(level, Mathf.Clamp01((hill.Radius + 4f - r) / 5f));
            }

            level = Mathf.Max(level, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hill.Radius - 1f, hill.Radius, r)));
        }

        return level;
    }

    /// <summary>
    /// Where a point lies relative to the base's rim (cliff or canyon wall):
    /// s = sideways along the rim, d = distance across it (negative = on the base's side).
    /// The rim bows around the base and wobbles in and out, so it never looks cut with a ruler.
    /// </summary>
    private void Edge(Layout layout, Vector2 p, out float s, out float d)
    {
        Vector2 offset = p - layout.Start;
        s = Vector2.Dot(offset, layout.Across);
        float straight = Vector2.Dot(offset, layout.Along) - layout.RidgeDistance;
        float round = offset.magnitude - layout.RidgeDistance;
        float wobble = (Mathf.PerlinNoise(s * 0.07f + layout.NoiseOffset.x, layout.NoiseOffset.y) - 0.5f) * 2f * layout.Wobble
                       + (Mathf.PerlinNoise(s * 0.23f + layout.NoiseOffset.y, layout.NoiseOffset.x) - 0.5f) * 1.6f;
        d = Mathf.Lerp(straight, round, rimRoundness) + wobble;
    }

    /// <summary>Canyon walls vary in thickness along their length.</summary>
    private float WallThickness(Layout layout, float s)
    {
        return canyonWallThickness * Mathf.Lerp(0.75f, 1.35f, Mathf.PerlinNoise(s * 0.12f + layout.NoiseOffset.x * 0.5f, 3.3f));
    }

    private static bool OnHillRamp(Hill hill, Vector2 toCell, float gapHalf)
    {
        Vector2 rampDirection = new Vector2(Mathf.Cos(hill.RampAngle), Mathf.Sin(hill.RampAngle));
        float alongRamp = Vector2.Dot(toCell, rampDirection);
        float sideways = Mathf.Abs(Vector2.Dot(toCell, new Vector2(-rampDirection.y, rampDirection.x)));
        return alongRamp > hill.Radius * 0.3f && sideways <= gapHalf * 0.8f;
    }

    // ---------- Checks ----------

    /// <summary>Is this point in the half of the map that belongs to 'ownBase' (closer to it than to the other base)?</summary>
    private static bool InHalf(Vector2 point, Vector2Int ownBase, Vector2Int otherBase)
    {
        return (point - (Vector2)ownBase).sqrMagnitude <= (point - (Vector2)otherBase).sqrMagnitude;
    }

    /// <summary>Distance from the middle line between the two bases.</summary>
    private float BisectorDistance(Vector2 point)
    {
        Vector2 middle = ((Vector2)playerBase + (Vector2)enemyBase) * 0.5f;
        Vector2 axis = ((Vector2)enemyBase - (Vector2)playerBase).normalized;
        return Mathf.Abs(Vector2.Dot(point - middle, axis));
    }

    private bool NearRamp(Layout layout, Vector2 point, float margin)
    {
        Edge(layout, point, out float s, out float d);
        bool nearGapLine = Mathf.Abs(s - layout.GapA) <= layout.GapHalf + margin || Mathf.Abs(s - layout.GapB) <= layout.GapHalf + margin;
        return nearGapLine && Mathf.Abs(d) <= layout.RampHalf + margin + 3f;
    }

    private static bool NearHill(Layout layout, Vector2 point, float margin)
    {
        for (int h = 0; h < layout.Hills.Count; h++)
        {
            if (Vector2.Distance(point, layout.Hills[h].Center) < layout.Hills[h].Radius + 4f + margin)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>How far a line through 'point' in 'direction' stays inside the map (the shorter side).</summary>
    private float HalfChord(Vector2 point, Vector2 direction)
    {
        float best = float.MaxValue;

        for (int sign = -1; sign <= 1; sign += 2)
        {
            float distance = 0f;

            while (distance < map.Width + map.Height)
            {
                Vector2 p = point + direction * (sign * (distance + 1f));

                if (p.x < 0f || p.y < 0f || p.x >= map.Width || p.y >= map.Height)
                {
                    break;
                }

                distance += 1f;
            }

            best = Mathf.Min(best, distance);
        }

        return Mathf.Max(4f, best);
    }

    private static bool IsBlocked(GroundHeight.CellKind kind)
    {
        return kind == GroundHeight.CellKind.Cliff || kind == GroundHeight.CellKind.Rock;
    }

    /// <summary>Checks that the bases are connected, then turns every pocket that can't be reached into rock.</summary>
    private bool ConnectAndFill(GroundHeight.CellKind[] kinds, float[] rockHeights)
    {
        int width = map.Width;
        int height = map.Height;
        var reached = new bool[width * height];
        var stack = new Stack<Vector2Int>();

        if (!map.IsInside(playerBase) || !map.IsInside(enemyBase) || IsBlocked(kinds[Index(playerBase)]))
        {
            return false;
        }

        stack.Push(playerBase);
        reached[Index(playerBase)] = true;

        Vector2Int[] directions = { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };

        while (stack.Count > 0)
        {
            Vector2Int current = stack.Pop();

            for (int i = 0; i < directions.Length; i++)
            {
                Vector2Int next = current + directions[i];

                if (!map.IsInside(next))
                {
                    continue;
                }

                int index = Index(next);

                if (reached[index] || IsBlocked(kinds[index]))
                {
                    continue;
                }

                reached[index] = true;
                stack.Push(next);
            }
        }

        if (!reached[Index(enemyBase)])
        {
            return false;
        }

        for (int i = 0; i < kinds.Length; i++)
        {
            if (!reached[i] && !IsBlocked(kinds[i]) && !MustStayClear(new Vector2Int(i % width, i / width)))
            {
                kinds[i] = GroundHeight.CellKind.Rock;
                rockHeights[i] = rockHeight * 0.8f;
            }
        }

        return true;
    }

    private bool MustStayClear(Vector2Int cell)
    {
        Vector3 world = map.CellToWorldCenter(cell);

        for (int i = 0; i < clearPoints.Count; i++)
        {
            if (Vector2.Distance(world, clearPoints[i]) <= clearRadii[i])
            {
                return true;
            }
        }

        GridCell gridCell = map.GetCell(cell);
        return gridCell != null && gridCell.Occupied;
    }

    private bool NearClearArea(Vector2 cellPoint, float extra)
    {
        Vector2Int cell = new Vector2Int(Mathf.RoundToInt(cellPoint.x), Mathf.RoundToInt(cellPoint.y));

        Vector3 world = map.CellToWorldCenter(cell);

        for (int i = 0; i < clearPoints.Count; i++)
        {
            if (Vector2.Distance(world, clearPoints[i]) <= clearRadii[i] + extra)
            {
                return true;
            }
        }

        return false;
    }

    // ---------- Applying ----------

    private void ApplyToMap(Layout mine, Layout theirs, float[] levels, GroundHeight.CellKind[] kinds, float[] rockHeights, int usedLayoutSeed)
    {
        for (int i = 0; i < kinds.Length; i++)
        {
            if (IsBlocked(kinds[i]))
            {
                // Rocks block light and sight; cliffs don't (high ground vision is handled by levels).
                map.SetObstacle(new Vector2Int(i % map.Width, i / map.Width), true, kinds[i] == GroundHeight.CellKind.Rock);
            }
        }

        // The smooth level field at every height point (cell corners and between them).
        int sub = Mathf.Max(1, subdivisions);
        int vw = map.Width * sub + 1;
        int vh = map.Height * sub + 1;
        var vertexLevels = new float[vw * vh];

        for (int vy = 0; vy < vh; vy++)
        {
            for (int vx = 0; vx < vw; vx++)
            {
                // In cell coordinates, cell (x, y) spans x - 0.5 .. x + 0.5.
                Vector2 point = new Vector2(vx / (float)sub - 0.5f, vy / (float)sub - 0.5f);
                Layout layout = InHalf(point, playerBase, enemyBase) ? mine : theirs;
                vertexLevels[vx + vy * vw] = Level(layout, point);
            }
        }

        GroundHeight.Build(map, sub, vertexLevels, levels, kinds, rockHeights, levelHeight, usedLayoutSeed);
        map.NotifyObstaclesChanged();
    }

    // ---------- Helpers ----------

    private Vector2Int Mirror(Vector2Int cell)
    {
        return new Vector2Int(map.Width - 1 - cell.x, map.Height - 1 - cell.y);
    }

    private Vector2 Mirror(Vector2 point)
    {
        return new Vector2(map.Width - 1 - point.x, map.Height - 1 - point.y);
    }

    private int Index(Vector2Int cell)
    {
        return cell.x + cell.y * map.Width;
    }

    private static float Range(System.Random random, float min, float max)
    {
        return min + (float)random.NextDouble() * (max - min);
    }
}