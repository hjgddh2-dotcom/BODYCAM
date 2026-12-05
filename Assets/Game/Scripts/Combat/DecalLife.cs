using UnityEngine;

/// <summary>Hides a bullet-hole decal when its time is up (the pool reuses it).</summary>
public sealed class DecalLife : MonoBehaviour
{
    public float dieAt;
    void Update() { if (Time.time >= dieAt) gameObject.SetActive(false); }
}
