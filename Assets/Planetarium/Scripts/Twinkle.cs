using UnityEngine;

/// <summary>Makes a little sparkle gently grow, shrink and turn (used on the panels).</summary>
public class Twinkle : MonoBehaviour
{
    public float speed = 1.6f;
    public float amount = 0.35f;
    public float spinDegreesPerSecond = 20f;

    float phase;
    Vector3 baseScale;

    void Start()
    {
        phase = Random.value * 10f;
        baseScale = transform.localScale;
    }

    void Update()
    {
        float s = 1f + amount * Mathf.Sin((Time.time + phase) * speed * Mathf.PI);
        transform.localScale = baseScale * s;
        transform.Rotate(0f, 0f, spinDegreesPerSecond * Time.deltaTime, Space.Self);
    }
}
