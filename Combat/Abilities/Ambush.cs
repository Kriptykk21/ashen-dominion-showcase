using UnityEngine;

/// <summary>
/// Shadeblade trait: invisible while standing in darkness (uses HiddenInDarkness), and the first strike
/// out of the darkness deals double damage. Every strike reveals it for a few seconds,
/// so it has to slip back into the shadows (stop fighting for a moment) to ambush again.
/// Enemies can't target it while it's hidden; enemy units very close (or light) still expose it.
/// Put this on the Shadeblade prefab together with HiddenInDarkness (Reveal Distance about 1.5).
/// </summary>
[RequireComponent(typeof(HiddenInDarkness))]
public class Ambush : MonoBehaviour
{
    [Tooltip("Damage multiplier of a strike made while cloaked (2 = double).")]
    [SerializeField] private float ambushMultiplier = 2f;

    [Tooltip("Seconds it stays visible after striking.")]
    [SerializeField] private float revealAfterStrike = 3f;

    private HiddenInDarkness stealth;

    /// <summary>Hidden right now (the next strike is an ambush).</summary>
    public bool IsCloaked => stealth != null && stealth.IsHidden;

    private void Awake()
    {
        stealth = GetComponent<HiddenInDarkness>();
    }

    /// <summary>Called by Attacker on every strike. Returns the damage multiplier and reveals the unit.</summary>
    public float ConsumeStrike()
    {
        bool ambush = IsCloaked;
        stealth.RevealFor(revealAfterStrike);

        if (ambush && Team.IsPlayer(this))
        {
            Debug.Log($"{name} strikes from the shadows!");
        }

        return ambush ? ambushMultiplier : 1f;
    }
}