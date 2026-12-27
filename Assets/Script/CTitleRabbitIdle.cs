using UnityEngine;

// Animate the authored title pose before the hair and ear simulation in LateUpdate.
[DisallowMultipleComponent]
public sealed class CTitleRabbitIdle : MonoBehaviour
{
    [SerializeField] private SkinnedMeshRenderer face;
    [SerializeField] private Transform spine;
    [SerializeField] private Transform weapon;
    [SerializeField] private Transform head;
    [SerializeField] private Transform foot;
    [SerializeField, Min(2f)] private float breathSeconds = 4f;
    [SerializeField, Range(0f, 0.012f)] private float breathLift = 0.005f;
    [SerializeField, Range(0f, 2f)] private float breathDegrees = 0.65f;
    [SerializeField, Range(0f, 25f)] private float glanceDegrees = 16f;
    [SerializeField, Range(0f, 20f)] private float toeDegrees = 12f;

    private Vector3 spinePosition;
    private Quaternion spineRotation;
    private Vector3 gripPosition;
    private Quaternion gripRotation;
    private Quaternion headRotation;
    private Quaternion footRotation;
    private int blinkIndex;
    private float eyesOpen;
    private float time;
    private float nextBlink;
    private float nextGesture;
    private float glanceScale = 1f;
    private System.Random random;

    private void Awake()
    {
        spinePosition = spine.localPosition;
        spineRotation = spine.localRotation;
        gripPosition = spine.InverseTransformPoint(weapon.position);
        gripRotation = Quaternion.Inverse(spine.rotation) * weapon.rotation;
        headRotation = head.localRotation;
        blinkIndex = face.sharedMesh.GetBlendShapeIndex("Fcl_EYE_Close");
        eyesOpen = face.GetBlendShapeWeight(blinkIndex);
        random = new System.Random(GetInstanceID());
        nextBlink = foot ? 2.45f : 1.1f;
        nextGesture = foot ? 1.2f : 3.4f;

        if (foot)
        {
            footRotation = foot.localRotation;
        }
    }

    private void Update()
    {
        time += Time.unscaledDeltaTime;
        float phase = time * (2f * Mathf.PI / breathSeconds);
        float breath = Mathf.Sin(phase + 0.12f * Mathf.Sin(phase * 0.53f));
        spine.localPosition = spinePosition + Vector3.up * (breathLift * breath);
        spine.localRotation = spineRotation * Quaternion.Euler(-breathDegrees * breath, 0f, 0f);
        // Both arms descend from the spine, but the rifle is a sibling of the skeleton.
        weapon.SetPositionAndRotation(spine.TransformPoint(gripPosition), spine.rotation * gripRotation);
        Blink();

        if (time < nextGesture)
        {
            return;
        }

        float t = time - nextGesture;

        if (foot)
        {
            float lift = Pulse(t, 0.26f, 0.32f, 0.65f) + 0.62f * Pulse(t - 0.69f, 0.21f, 0.24f, 0.56f);
            foot.localRotation = footRotation * Quaternion.Euler(-toeDegrees * lift, 0f, 0f);
        }
        else
        {
            float turn = Pulse(t, 0.83f, 1.85f, 3.05f) * glanceScale;
            Quaternion glance = Quaternion.Euler(-8f, -glanceDegrees, 1.5f) * headRotation;
            head.localRotation = Quaternion.Slerp(headRotation, glance, turn);
        }

        if (t >= (foot ? 1.25f : 3.05f))
        {
            nextGesture = time + (foot ? 4f : 8f) + (float)random.NextDouble() * 6f;
            glanceScale = 0.7f + 0.3f * (float)random.NextDouble();
        }
    }

    private void Blink()
    {
        float t = time - nextBlink;

        if (t < 0f)
        {
            return;
        }

        float duration = foot ? 0.28f : 0.2f;
        float weight = Pulse(t / duration, 0.34f, 0.45f, 1f);
        face.SetBlendShapeWeight(blinkIndex, Mathf.Lerp(eyesOpen, 100f, weight));

        if (t >= duration)
        {
            nextBlink = time + 2.6f + (float)random.NextDouble() * 3.3f;
        }
    }

    private static float Pulse(float t, float peak, float release, float end)
    {
        float amount = t < peak ? t / peak : 1f - Mathf.InverseLerp(release, end, t);
        return Mathf.SmoothStep(0f, 1f, amount);
    }
}
