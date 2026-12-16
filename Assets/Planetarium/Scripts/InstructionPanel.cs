using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// The floating instruction panel near the spawnpoint.
/// Hidden at first; the Birthday Intro shows it once he arrives (or it shows itself
/// straight away when the intro is skipped). The message types itself out, then the P.S. fades in
/// and the little heart keeps beating.
/// </summary>
public class InstructionPanel : MonoBehaviour
{
    [TextArea(2, 6)]
    public string message = "In this whole wide universe, find the person with whom you want to spend your special day with";
    [TextArea(1, 4)]
    public string postScript = "P.S. She is right in your heart but look for her in all the planets.";

    [Header("Parts (filled by the builder)")]
    public CanvasGroup group;
    public TMP_Text messageLabel;
    public TMP_Text postScriptLabel;
    public RectTransform heart;

    [Header("Timing")]
    public float lettersPerSecond = 24f;

    Vector3 basePosition, baseScale;
    bool shown;

    void Start()
    {
        basePosition = transform.localPosition;
        baseScale = transform.localScale;
        group.alpha = 0f;
        messageLabel.text = message;
        messageLabel.maxVisibleCharacters = 0;
        postScriptLabel.text = postScript;
        postScriptLabel.alpha = 0f;
        if (heart != null) heart.localScale = Vector3.zero;

        // No intro running (skipped or not in the scene): show right away
        if (FindFirstObjectByType<IntroController>() == null) Show(1f);
    }

    public void Show(float delay)
    {
        if (shown) return;
        shown = true;
        StartCoroutine(Run(delay));
    }

    IEnumerator Run(float delay)
    {
        yield return new WaitForSeconds(delay);

        for (float t = 0f; t < 1.3f; t += Time.deltaTime)
        {
            float k = t / 1.3f;
            group.alpha = Smooth(k);
            transform.localScale = baseScale * Mathf.LerpUnclamped(0.7f, 1f, EaseOutBack(k));
            yield return null;
        }
        group.alpha = 1f;
        transform.localScale = baseScale;

        messageLabel.ForceMeshUpdate();
        int total = messageLabel.textInfo.characterCount;
        for (float shownChars = 0f; shownChars < total; shownChars += lettersPerSecond * Time.deltaTime)
        {
            messageLabel.maxVisibleCharacters = (int)shownChars;
            yield return null;
        }
        messageLabel.maxVisibleCharacters = total;
        yield return new WaitForSeconds(0.8f);

        for (float t = 0f; t < 1.5f; t += Time.deltaTime)
        {
            float k = t / 1.5f;
            postScriptLabel.alpha = Smooth(k);
            if (heart != null) heart.localScale = Vector3.one * EaseOutBack(k);
            yield return null;
        }
        postScriptLabel.alpha = 1f;
    }

    void Update()
    {
        // Gentle floating
        transform.localPosition = basePosition + Vector3.up * (Mathf.Sin(Time.time * 0.7f) * 0.03f);

        // Heartbeat: two quick beats, then a pause
        if (heart != null && postScriptLabel.alpha >= 1f)
        {
            float p = Mathf.Repeat(Time.time, 1.2f);
            float beat = Mathf.Exp(-Mathf.Pow((p - 0.1f) * 18f, 2f)) + 0.7f * Mathf.Exp(-Mathf.Pow((p - 0.35f) * 18f, 2f));
            heart.localScale = Vector3.one * (1f + 0.18f * beat);
        }
    }

    static float Smooth(float x) => x * x * (3f - 2f * x);

    static float EaseOutBack(float x)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }
}
