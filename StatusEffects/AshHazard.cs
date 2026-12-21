using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A patch of danger on the ground left by the Ashborn:
/// - Burning ground (Smolder Seer's Ignite): enemies standing in it burn.
/// - Ash cloud (an Ash Husk bursting when it dies): enemies inside choke, slowed and hurt.
/// Damage ignores armor (fire and ash get through shields). Only enemies of the team that made it are hurt.
/// Buildings take part of the damage (Building Damage Factor).
/// Created by code (AshHazard.Create); no setup needed.
/// </summary>
public class AshHazard : MonoBehaviour
{
    private const float TickInterval = 0.5f;

    private static Sprite discSprite;
    private static readonly List<AshHazard> all = new List<AshHazard>();

    /// <summary>All ash clouds and burning ground on the map (kept on the ground by GroundSnapper).</summary>
    public static IReadOnlyList<AshHazard> All => all;
    private static readonly List<Health> nearby = new List<Health>();
    private static readonly List<Health> hits = new List<Health>();

    private float radius;
    private float duration;
    private float damagePerSecond;
    private float buildingDamageFactor;
    private float slowFactor;
    private Color color;

    private float age;
    private float tickTimer;
    private SpriteRenderer disc;
    private ParticleSystem motes;

    /// <summary>
    /// Creates a hazard. 'owner' decides whose enemies it hurts (it keeps working if the owner dies).
    /// slowFactor 1 = no slow, 0.6 = enemies move at 60%.
    /// </summary>
    public static AshHazard Create(Component owner, Vector3 position, float radius, float duration,
        float damagePerSecond, float buildingDamageFactor, float slowFactor, Color color, bool rising)
    {
        var go = new GameObject(rising ? "AshCloud" : "BurningGround");
        go.transform.position = GroundHeight.OnGround(position);

        if (owner != null)
        {
            Team.Assign(go, Team.Of(owner));
        }

        AshHazard hazard = go.AddComponent<AshHazard>();
        hazard.radius = radius;
        hazard.duration = duration;
        hazard.damagePerSecond = damagePerSecond;
        hazard.buildingDamageFactor = buildingDamageFactor;
        hazard.slowFactor = slowFactor;
        hazard.color = color;
        hazard.Build(rising);
        return hazard;
    }

    private void OnEnable()
    {
        all.Add(this);
    }

    private void OnDisable()
    {
        all.Remove(this);
    }

    private void Update()
    {
        age += Time.deltaTime;

        if (age >= duration)
        {
            Destroy(gameObject);
            return;
        }

        UpdateLook();

        tickTimer -= Time.deltaTime;

        if (tickTimer > 0f)
        {
            return;
        }

        tickTimer = TickInterval;
        Tick();
    }

    private void Tick()
    {
        SpatialIndex.QueryHealth(transform.position, radius + SpatialIndex.MaxObjectRadius, nearby);
        hits.Clear();

        for (int i = 0; i < nearby.Count; i++)
        {
            Health health = nearby[i];

            if (health == null || health.IsDead || !Team.AreEnemies(this, health))
            {
                continue;
            }

            if (Vector2.Distance(transform.position, health.transform.position) - health.Radius <= radius)
            {
                hits.Add(health);
            }
        }

        // Copied first: damage can kill and change the lists.
        for (int i = 0; i < hits.Count; i++)
        {
            Health health = hits[i];

            if (health == null || health.IsDead)
            {
                continue;
            }

            bool isBuilding = health.GetComponent<Building>() != null;
            float damage = damagePerSecond * TickInterval * (isBuilding ? buildingDamageFactor : 1f);

            if (!isBuilding && slowFactor < 1f)
            {
                AshChoked.Apply(health, TickInterval + 0.3f, slowFactor);
            }

            if (damage > 0f)
            {
                health.DrainHealth(damage);
            }
        }
    }

    // ---------- Look ----------

    private void Build(bool rising)
    {
        EnsureDisc();

        // A soft glowing patch on the ground.
        var discObject = new GameObject("Patch");
        discObject.transform.SetParent(transform, false);
        discObject.transform.localPosition = new Vector3(0f, 0f, -0.03f);
        discObject.transform.localScale = new Vector3(radius * 2.2f, radius * 2.2f, 1f);

        disc = discObject.AddComponent<SpriteRenderer>();
        disc.sprite = discSprite;
        disc.color = color;
        disc.sortingOrder = 7;
        RuntimeMaterials.MakeGroundDecal(disc);

        CreateMotes(rising);
    }

    private void UpdateLook()
    {
        if (disc == null)
        {
            return;
        }

        // Fades in fast, flickers, fades out at the end.
        float fadeIn = Mathf.Clamp01(age / 0.3f);
        float fadeOut = Mathf.Clamp01((duration - age) / 1f);
        float flicker = 0.85f + 0.15f * Mathf.Sin(Time.time * 7f + transform.position.x);

        Color c = color;
        c.a *= fadeIn * fadeOut * flicker;
        disc.color = c;

        // Hidden in the fog like everything else on the ground.
        FogOfWar fog = FogOfWar.Instance;
        bool visible = fog == null || !fog.FogEnabled || fog.IsVisibleAtWorld(transform.position);
        disc.enabled = visible;

        if (motes != null)
        {
            var emission = motes.emission;
            emission.enabled = visible && duration - age > 0.8f;
        }
    }

    /// <summary>Embers (burning ground) or ash flakes (cloud) rising from the patch.</summary>
    private void CreateMotes(bool rising)
    {
        var go = new GameObject("Motes");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, -0.1f);
        motes = go.AddComponent<ParticleSystem>();
        motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = motes.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
        main.startSpeed = 0f;
        main.startSize = rising ? new ParticleSystem.MinMaxCurve(0.25f, 0.6f) : new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
        Color moteColor = color;
        moteColor.a = rising ? 0.55f : 1f;
        main.startColor = moteColor;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 150;

        var emission = motes.emission;
        emission.rateOverTime = rising ? 18f : 25f * radius;

        var shape = motes.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = radius * 0.9f;

        // Up is toward the camera (negative z).
        var velocity = motes.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
        velocity.y = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
        velocity.z = rising ? new ParticleSystem.MinMaxCurve(-0.8f, -0.3f) : new ParticleSystem.MinMaxCurve(-1.6f, -0.8f);

        var colorOverLifetime = motes.colorOverLifetime;
        colorOverLifetime.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
        colorOverLifetime.color = gradient;

        var particleRenderer = go.GetComponent<ParticleSystemRenderer>();
        particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        particleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        particleRenderer.receiveShadows = false;
        particleRenderer.sortingOrder = 70;

        if (RuntimeMaterials.SpriteUnlit != null)
        {
            var material = new Material(RuntimeMaterials.SpriteUnlit) { name = "HazardMotes" };
            material.mainTexture = discSprite.texture;
            particleRenderer.sharedMaterial = material;
        }

        motes.Play();
    }

    /// <summary>A soft round patch, brightest in the middle.</summary>
    private static void EnsureDisc()
    {
        if (discSprite != null)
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
                float alpha = 1f - Mathf.SmoothStep(0.45f, 1f, t);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false);
        discSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
    }
}