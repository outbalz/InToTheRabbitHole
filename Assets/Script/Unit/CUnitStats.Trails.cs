using System.Collections;
using UnityEngine;

public sealed partial class CUnitStats
{
    private sealed class CVolley
    {
        internal LineRenderer[] Lines;
        internal Vector3[] Ends;
        internal Coroutine Animation;
    }

    private CVolley[] _volleys;
    private static readonly System.Random TrailRandom = new();

    private void ClearTrails()
    {
        if (_volleys == null)
        {
            return;
        }

        foreach (CVolley volley in _volleys)
        {
            if (volley == null)
            {
                continue;
            }

            if (volley.Animation != null)
            {
                _owner.StopCoroutine(volley.Animation);
            }

            foreach (LineRenderer line in volley.Lines)
            {
                if (line != null)
                {
                    Object.Destroy(line.gameObject);
                }
            }
        }

        _volleys = null;
    }

    private void LaunchTrails(SOBossSkill skill, CNavigationScheduler map, Vector3 origin,
        Vector3 target, Vector3 aim, float angle, int pulse)
    {
        if (skill.TrailPrefab == null)
        {
            return;
        }

        int count = skill.VisualCount;
        // Alternate two sets so the previous tails can fade during the next pulse.
        _volleys ??= new CVolley[2];
        CVolley volley = _volleys[pulse % 2] ??= new CVolley();

        if (volley.Animation != null)
        {
            _owner.StopCoroutine(volley.Animation);
        }

        if (volley.Lines == null || volley.Lines.Length != count)
        {
            if (volley.Lines != null)
            {
                foreach (LineRenderer old in volley.Lines)
                {
                    Object.Destroy(old.gameObject);
                }
            }

            volley.Lines = new LineRenderer[count];
            volley.Ends = new Vector3[count];

            for (int i = 0; i < count; i++)
            {
                LineRenderer line = Object.Instantiate(skill.TrailPrefab, _owner.transform);
                line.useWorldSpace = true;
                line.positionCount = skill.IsFan ? 7 : 24;
                volley.Lines[i] = line;
            }
        }

        Vector3 start = origin + Vector3.up * 1.1f;

        for (int i = 0; i < count; i++)
        {
            if (!skill.IsFan)
            {
                volley.Ends[i] = target + Vector3.up * skill.EffectHeight;
                continue;
            }

            float yaw;

            if (skill.Kind == EBossSkill.Suppression)
            {
                // Sample each angular slice once, then shuffle the launch order.
                yaw = angle * ((i + (float)TrailRandom.NextDouble()) / count - 0.5f);
            }
            else
            {
                float jitter = i == 0 || i == count - 1 ? 0 : Mathf.Sin(i * 12.3f + pulse * 4.1f) * 0.28f;
                yaw = angle * ((i + jitter) / (count - 1) - 0.5f);
            }

            Vector3 end = origin + Quaternion.AngleAxis(yaw, Vector3.up) * aim * (skill.Range + StudyReach(skill.Kind));
            end.y = Mathf.Max(origin.y, map.SurfaceHeight(end)) + 0.7f + 0.16f * Mathf.Sin(i * 3.7f + pulse);
            volley.Ends[i] = end;
        }

        if (skill.Kind == EBossSkill.Suppression)
        {
            for (int i = count - 1; i > 0; i--)
            {
                int other = TrailRandom.Next(i + 1);
                (volley.Ends[i], volley.Ends[other]) = (volley.Ends[other], volley.Ends[i]);
            }
        }

        volley.Animation = _owner.StartCoroutine(AnimateVolley(volley, skill, start, pulse));
    }

    private static IEnumerator AnimateVolley(CVolley volley, SOBossSkill skill, Vector3 start, int pulse)
    {
        float launched = Time.time;
        float duration = Mathf.Max(0.05f, skill.FlightSeconds);
        float arc = skill.IsFan ? 0 : skill.ArcHeight;
        float spacing = skill.TrailInterval / duration;
        float lastStart = spacing * (volley.Lines.Length - 1);
        float progress = 0;

        while (progress < lastStart + 2)
        {
            for (int i = 0; i < volley.Lines.Length; i++)
            {
                LineRenderer line = volley.Lines[i];
                float age = progress - i * spacing;

                if (age <= 0)
                {
                    line.enabled = false;
                    continue;
                }

                float variation = skill.IsFan ? Mathf.Repeat(i * 0.618f + pulse * 0.37f, 1) : 0;
                float time = age * (1 + variation * 0.28f);
                float head = Mathf.Min(1, time);
                float length = skill.TailFraction * (1 - 0.4f * variation);
                float tail = Mathf.Clamp01(time - length);
                line.enabled = head > tail;

                if (!line.enabled)
                {
                    continue;
                }

                line.widthMultiplier = skill.TrailPrefab.widthMultiplier * (1 - variation * 0.35f) *
                    Mathf.Clamp01((1 - tail) / length);

                for (int j = 0; j < line.positionCount; j++)
                {
                    float t = Mathf.Lerp(tail, head, (float)j / (line.positionCount - 1));
                    Vector3 p = Vector3.Lerp(start, volley.Ends[i], t);
                    line.SetPosition(j, p + Vector3.up * (4 * arc * t * (1 - t)));
                }
            }

            yield return null;
            progress = (Time.time - launched) / duration;
        }

        foreach (LineRenderer line in volley.Lines)
        {
            line.enabled = false;
        }

        volley.Animation = null;
    }

    private void StrikeFan(CNavigationScheduler map, SOBossSkill skill, Vector3 origin, Vector3 aim, float angle)
    {
        Collect(map, origin, skill.Range + StudyReach(skill.Kind), false);
        float threshold = Mathf.Cos(angle * 0.5f * Mathf.Deg2Rad);
        float closest = float.PositiveInfinity;
        Vector3 impact = default;

        for (int i = _targets.Count - 1; i >= 0; i--)
        {
            Vector3 pos = _targets[i].transform.position;
            Vector3 delta = pos - origin;
            delta.y = 0;

            if (Vector3.Dot(aim, delta) < threshold * delta.magnitude - 0.0001f)
            {
                _targets.RemoveAt(i);
                continue;
            }

            if (delta.sqrMagnitude < closest)
            {
                impact = pos;
                closest = delta.sqrMagnitude;
            }
        }

        if (_targets.Count > 0)
        {
            _impact = aim;
            PlayCast(skill, impact, 0.7f);
            ApplyStrike(skill);
        }
    }
}
