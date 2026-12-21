using UnityEngine;

/// <summary>
/// The glowing crater an ember fall leaves behind. While its big shard lies there it glows brightly;
/// once the shard is mined out, the crater keeps smoldering for a while and now and then spits out a
/// small shard, then slowly cools down and goes dark. So an ember fall makes a hot spot worth holding
/// for a few minutes, not a fixed deposit.
/// Created by EmberFallManager (SmolderingCrater.Create); no setup needed.
/// </summary>
public class SmolderingCrater : MonoBehaviour
{
    private static Sprite glowSprite;

    private EmberShard mainShard;
    private EmberShard currentShard;
    private EmberShard shardPrefab;
    private float duration;
    private float interval;
    private Vector2Int embers;

    private bool cold;
    private float coolTimer = -1f;
    private bool smoldering;
    private float smolderAge;
    private float spawnTimer;
    private SpriteRenderer glow;
    private ParticleSystem sparks;
    private Color glowColor = new Color(1f, 0.4f, 0.12f, 0.55f);

    /// <summary>Starts a crater at a fall's landing spot, watching its big shard.</summary>
    public static SmolderingCrater Create(Vector3 position, EmberShard shard, EmberShard prefab, float duration, float interval, Vector2Int embers)
    {
        var go = new GameObject("SmolderingCrater");
        go.transform.position = GroundHeight.OnGround(position, 0.03f);

        SmolderingCrater crater = go.AddComponent<SmolderingCrater>();
        crater.mainShard = shard;
        crater.shardPrefab = prefab;
        crater.duration = Mathf.Max(1f, duration);
        crater.interval = Mathf.Max(3f, interval);
        crater.embers = embers;
        crater.Build();
        return crater;
    }

    /// <summary>
    /// An old, half-cooled crater lying on the map from the start: a dim glow around a small shard,
    /// no new shards. Fades out once its shard is mined.
    /// </summary>
    public static SmolderingCrater CreateCold(Vector3 position, EmberShard shard)
    {
        var go = new GameObject("ColdCrater");
        go.transform.position = GroundHeight.OnGround(position, 0.03f);

        SmolderingCrater crater = go.AddComponent<SmolderingCrater>();
        crater.cold = true;
        crater.mainShard = shard;
        crater.glowColor = new Color(0.75f, 0.22f, 0.1f, 0.4f);
        crater.Build();
        return crater;
    }

    private void Update()
    {
        if (cold)
        {
            UpdateCold();
            return;
        }

        if (!smoldering)
        {
            // The big shard is still there: glow brightly.
            if (mainShard != null && !mainShard.IsDepleted)
            {
                UpdateLook(1f);
                return;
            }

            smoldering = true;
            spawnTimer = interval * 0.5f;
        }

        smolderAge += Time.deltaTime;
        float left = 1f - smolderAge / duration;

        if (left <= 0f)
        {
            Destroy(gameObject);
            return;
        }

        UpdateLook(Mathf.Lerp(0.15f, 0.7f, left));

        // Now and then a small shard, but never two at once.
        spawnTimer -= Time.deltaTime;

        if (spawnTimer > 0f || (currentShard != null && !currentShard.IsDepleted))
        {
            return;
        }

        spawnTimer = interval;
        Vector2 jitter = Random.insideUnitCircle * 1.2f;
        Vector3 spot = transform.position + new Vector3(jitter.x, jitter.y, 0f);
        MapGrid map = MapGrid.Instance;

        if (map != null)
        {
            Vector2Int cell = map.WorldToCell(spot);

            if (!GridPathfinder.IsWalkable(map, cell))
            {
                spot = transform.position;
            }
        }

        currentShard = EmberFallManager.SpawnSmallShard(shardPrefab, spot, Random.Range(embers.x, Mathf.Max(embers.x, embers.y) + 1));
    }

    private void UpdateCold()
    {
        if (mainShard != null && !mainShard.IsDepleted)
        {
            UpdateLook(0.3f);
            return;
        }

        // Mined out: the last heat goes out.
        if (coolTimer < 0f)
        {
            coolTimer = 8f;
        }

        coolTimer -= Time.deltaTime;

        if (coolTimer <= 0f)
        {
            Destroy(gameObject);
            return;
        }

        UpdateLook(0.3f * coolTimer / 8f);
    }

    private void UpdateLook(float heat)
    {
        if (glow == null)
        {
            return;
        }

        // A slow, uneven flicker.
        float flicker = 0.8f + 0.2f * Mathf.PerlinNoise(Time.time * 1.3f, transform.position.x);
        Color c = glowColor;
        c.a *= heat * flicker;

        FogOfWar fog = FogOfWar.Instance;
        bool visible = fog == null || !fog.FogEnabled || fog.IsVisibleAtWorld(transform.position);
        glow.enabled = visible;
        glow.color = c;

        float size = Mathf.Lerp(2.2f, 3.2f, heat);
        glow.transform.localScale = new Vector3(size, size, 1f);

        if (sparks != null)
        {
            var emission = sparks.emission;
            emission.enabled = visible;
            emission.rateOverTime = Mathf.Lerp(0.5f, 6f, heat);
        }
    }

    private void Build()
    {
        EnsureGlowSprite();

        var glowObject = new GameObject("CraterGlow");
        glowObject.transform.SetParent(transform, false);
        glow = glowObject.AddComponent<SpriteRenderer>();
        glow.sprite = glowSprite;
        glow.color = glowColor;
        glow.sortingOrder = 4;
        RuntimeMaterials.MakeGroundDecal(glow);

        // A few embers drifting up out of the crater (up is toward the camera, negative z).
        var sparkObject = new GameObject("CraterSparks");
        sparkObject.transform.SetParent(transform, false);
        sparks = sparkObject.AddComponent<ParticleSystem>();
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = sparks.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
        main.startColor = new Color(1f, 0.55f, 0.2f, 1f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 40;

        var shape = sparks.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.8f;

        var velocity = sparks.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
        velocity.y = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
        velocity.z = new ParticleSystem.MinMaxCurve(-1.2f, -0.6f);

        var colorOverLifetime = sparks.colorOverLifetime;
        colorOverLifetime.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.3f, 0.1f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
        colorOverLifetime.color = gradient;

        var particleRenderer = sparkObject.GetComponent<ParticleSystemRenderer>();
        particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        particleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        particleRenderer.receiveShadows = false;
        particleRenderer.sortingOrder = 70;

        if (RuntimeMaterials.SpriteUnlit != null)
        {
            var material = new Material(RuntimeMaterials.SpriteUnlit) { name = "CraterSparks" };
            material.mainTexture = glowSprite.texture;
            particleRenderer.sharedMaterial = material;
        }

        sparks.Play();
    }

    /// <summary>A soft round glow, brightest in the middle.</summary>
    private static void EnsureGlowSprite()
    {
        if (glowSprite != null)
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
                float alpha = (1f - t) * (1f - t);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false);
        glowSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
    }
}