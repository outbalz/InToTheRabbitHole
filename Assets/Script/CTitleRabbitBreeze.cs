using UnityEngine;
using VRM;

// A common draft reaches the two rabbits at slightly different times.
[DisallowMultipleComponent]
public sealed class CTitleRabbitBreeze : MonoBehaviour
{
    [SerializeField, Range(0f, 0.12f)] private float hairStrength = 0.025f;
    [SerializeField, Range(0f, 0.15f)] private float earStrength = 0.055f;
    [SerializeField, Range(0.1f, 2f)] private float windSpeed = 1f;
    [SerializeField] private float phaseDelay;

    private const float Step = 1f / 60f;
    private VRMSpringBone[] springs;
    private float elapsed;
    private float remainder;

    private void Awake()
    {
        springs = GetComponents<VRMSpringBone>();
    }

    private void LateUpdate()
    {
        // Keep UniVRM's per-step drag consistent across different title frame rates.
        remainder += Mathf.Min(Time.unscaledDeltaTime, Step * 4f);

        while (remainder >= Step)
        {
            remainder -= Step;
            elapsed += Step * windSpeed;
            float time = elapsed - phaseDelay;
            float gust = 0.62f * Mathf.Sin(time * 1.52f)
                + 0.26f * Mathf.Sin(time * 2.37f) + 0.12f * Mathf.Sin(time * 4.1f);

            for (int i = 0; i < springs.Length; i++)
            {
                VRMSpringBone spring = springs[i];

                if (!spring.isActiveAndEnabled || spring.m_updateType != VRMSpringBone.SpringBoneUpdateType.Manual)
                {
                    continue;
                }

                float strength = spring.m_comment == "RabbitEar" ? earStrength : hairStrength;
                float flutter = Mathf.Sin(time * 3.3f + i * 0.76f);
                spring.ExternalForce = new Vector3(gust + 0.1f * flutter, 0.08f * flutter, 0.23f * gust) * strength;
                spring.ManualUpdate(Step);
            }
        }
    }
}
