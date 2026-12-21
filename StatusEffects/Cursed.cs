using UnityEngine;

/// <summary>
/// A Hexer's Curse on a unit: slower, and blinded (sees and notices enemies much later).
/// Added automatically by the Curse ability (Cursed.Apply); removes itself when it runs out.
/// Cursing again only refreshes the time. Shows a violet ring under the unit.
/// </summary>
public class Cursed : MonoBehaviour
{
    private static Sprite ringSprite;

    private float remaining;
    private float slowFactor = 0.6f;
    private float sightFactor = 0.4f;
    private Unit unit;
    private Attacker attacker;
    private SpriteRenderer ring;
    private Renderer visibilityReference;

    /// <summary>Sight multiplier while cursed.</summary>
    public float SightFactor => sightFactor;

    /// <summary>Curses a unit (only units can be cursed). Returns false for anything else.</summary>
    public static bool Apply(Component target, float duration, float slowFactor, float sightFactor)
    {
        if (target == null || target.GetComponent<Unit>() == null)
        {
            return false;
        }

        Cursed curse = target.GetComponent<Cursed>();

        if (curse == null)
        {
            curse = target.gameObject.AddComponent<Cursed>();
        }

        curse.Refresh(duration, slowFactor, sightFactor);
        return true;
    }

    /// <summary>How far an observer sees, as a part of normal (1 = not blinded).</summary>
    public static float SightFactorOf(Component observer)
    {
        if (observer == null)
        {
            return 1f;
        }

        Cursed curse = observer.GetComponent<Cursed>();
        return curse != null ? curse.sightFactor : 1f;
    }

    private void Awake()
    {
        unit = GetComponent<Unit>();
        attacker = GetComponent<Attacker>();
        CreateRing();
    }

    private void Refresh(float duration, float slow, float sight)
    {
        remaining = Mathf.Max(remaining, duration);
        slowFactor = Mathf.Clamp01(slow);
        sightFactor = Mathf.Clamp(sight, 0.05f, 1f);

        if (unit != null)
        {
            unit.SlowMultiplier = slowFactor;
        }

        if (attacker != null)
        {
            attacker.AggroMultiplier = sightFactor;
        }
    }

    private void Update()
    {
        remaining -= Time.deltaTime;

        if (ring != null)
        {
            ring.transform.Rotate(0f, 0f, -90f * Time.deltaTime, Space.Self);

            // Hidden together with the unit (the fog hides enemy units' own renderers).
            if (visibilityReference == null)
            {
                foreach (Renderer r in GetComponentsInChildren<Renderer>())
                {
                    if (r is MeshRenderer)
                    {
                        visibilityReference = r;
                        break;
                    }
                }
            }

            if (visibilityReference != null)
            {
                ring.enabled = visibilityReference.enabled;
            }
        }

        if (remaining <= 0f)
        {
            Destroy(this);
        }
    }

    private void OnDestroy()
    {
        if (unit != null)
        {
            unit.SlowMultiplier = 1f;
        }

        if (attacker != null)
        {
            attacker.AggroMultiplier = 1f;
        }

        if (ring != null)
        {
            Destroy(ring.gameObject);
        }
    }

    private void CreateRing()
    {
        EnsureSprite();

        var go = new GameObject("CurseRing");
        go.transform.SetParent(transform, false);

        Vector3 scale = transform.lossyScale;
        float sx = Mathf.Approximately(scale.x, 0f) ? 1f : scale.x;
        float sy = Mathf.Approximately(scale.y, 0f) ? 1f : scale.y;
        go.transform.localScale = new Vector3(0.9f / sx, 0.9f / sy, 1f);
        go.transform.localPosition = new Vector3(0f, 0f, -0.03f);

        ring = go.AddComponent<SpriteRenderer>();
        ring.sprite = ringSprite;
        ring.color = new Color(0.75f, 0.35f, 1f, 0.85f);
        ring.sortingOrder = 7;
        RuntimeMaterials.MakeGroundDecal(ring);
    }

    /// <summary>A thin broken ring (four arcs), so it reads as a hex, not a selection circle.</summary>
    private static void EnsureSprite()
    {
        if (ringSprite != null)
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
                float r = Mathf.Sqrt(dx * dx + dy * dy) / half;
                float angle = Mathf.Atan2(dy, dx);
                bool gap = Mathf.Repeat(angle + Mathf.PI, Mathf.PI * 0.5f) < 0.35f;
                float alpha = gap ? 0f : 1f - Mathf.SmoothStep(0f, 0.07f, Mathf.Abs(r - 0.85f));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false);
        ringSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ringSprite = null;
    }
}