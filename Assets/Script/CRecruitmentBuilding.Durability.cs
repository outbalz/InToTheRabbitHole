using UnityEngine;

public sealed partial class CRecruitmentBuilding
{
    private SSettlementPlot _postPlot;
    private ParticleSystem _fire;
    private COutpostStatus _status;
    private Vector3 RoofPosition => PostRules.Roof[Level - 1] * _scale;
    private float _repairAfter;
    private float _nextRestoreCheck;
    private int _restorePayment;
    internal bool IsRestoring => _restorePayment > 0;
    internal bool CanBeAttacked => IsOutpost && isActiveAndEnabled && (!ConstructionLocked || IsRestoring);
    internal float RestoreSeconds => Mathf.Max(0.1f, PostRules.RestoreSeconds);
    private SOBuildingProgression.CWatchPost PostRules => (SOBuildingProgression.CWatchPost)_progression.Settings;

    internal bool ConstructionLocked => IsOutpost ? IsRuined : Settlement?.Disabled == true;
    internal bool IsRuined { get; private set; }
    internal float Durability { get; private set; }
    internal float MaxDurability => Mathf.Max(1, CServiceOption.At(PostRules.Durability, Level) * _distanceFactor);
    internal float SunpatchIncome => IsRuined ? 0 : CServiceOption.At(PostRules.SunpatchIncome, Level);
    internal int RepairCost => PostRules.RepairCost;
    internal float RepairRadius => PostRules.RepairSafetyRadius;
    internal Vector3 PostEdge(Vector3 point) => _postPlot.ClosestPoint(point);

    internal static void RefreshOutpostBars(Canvas canvas, Camera view, CRecruitmentBuilding selected)
    {
        RectTransform parent = (RectTransform)canvas.transform;
        Camera ui = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

        foreach (CRecruitmentBuilding post in ActiveOutposts)
        {
            if (post == selected || view == null || post.Durability >= post.MaxDurability)
            {
                post.HideStatus();
                continue;
            }

            Vector3 anchor = post.transform.TransformPoint(post.RoofPosition);
            anchor.y = Mathf.Max(anchor.y + 0.65f, post.InformationAnchor.y);
            Vector3 screen = view.WorldToScreenPoint(anchor);

            if (screen.z < view.nearClipPlane || screen.z > view.farClipPlane || !view.pixelRect.Contains(screen) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, ui, out Vector2 local))
            {
                post.HideStatus();
                continue;
            }

            if (post._status == null)
            {
                if (post.PostRules.StatusPrefab == null)
                {
                    continue;
                }

                post._status = Instantiate(post.PostRules.StatusPrefab, parent, false);
                post._status.transform.SetAsFirstSibling();
            }

            post._status.Show(post, local, post._wallet.Balance);
        }
    }

    private void HideStatus()
    {
        if (_status != null && _status.gameObject.activeSelf)
        {
            _status.gameObject.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        if (_status != null)
        {
            Destroy(_status.gameObject);
        }
    }

    internal static CRecruitmentBuilding NearestEnemyPost(Vector3 position, int team, float range)
    {
        CRecruitmentBuilding closest = null;
        float best = range * range;

        foreach (CRecruitmentBuilding post in ActiveOutposts)
        {
            if (post == null || post.DefenseTeam == team || !post.CanBeAttacked)
            {
                continue;
            }

            float distance = (post.PostEdge(position) - position).sqrMagnitude;

            if (distance <= best)
            {
                closest = post;
                best = distance;
            }
        }

        return closest;
    }

    internal float ProtectionEnd, ProtectionPercent;

    internal void DamagePost(float amount)
    {
        if (!CanBeAttacked || amount <= 0)
        {
            return;
        }

        if (!IsRestoring && Time.time < ProtectionEnd)
        {
            amount *= 1 - Mathf.Clamp01(ProtectionPercent * 0.01f);
        }

        if (!IsRestoring)
        {
            amount *= 1 - Mathf.Clamp01((Settlement?.Policy[5] ?? 0) * 0.01f);
            amount *= 1 - Mathf.Clamp01((_village?.TowerBlessing(this) ?? 0) * 0.01f);
        }

        float before = Durability;
        Durability = Mathf.Max(0, Durability - amount);

        if (!IsRestoring)
        {
            OnPostHit(before);
        }

        if (Durability <= 0)
        {
            ProtectionEnd = 0;
        }

        if (IsRestoring)
        {
            UpdateScorch();

            if (Durability <= 0)
            {
                int refund = _restorePayment;
                _restorePayment = 0;
                _nextRestoreCheck = Time.time + 0.2f;
                _wallet.Grant(refund);
            }

            return;
        }

        _repairAfter = Time.time + PostRules.RepairDelay;
        RefreshFire();

        if (Durability > 0)
        {
            return;
        }

        IsRuined = true;
        _emergencyTicks = 0;
        _partner?.gameObject.SetActive(false);
        Settlement.RefreshPosts();
        _nextRestoreCheck = 0f;
        _village.RefreshSunpatches();
        _defenseTarget = null;
        _lookoutTarget = null;
        _returnToAim = 0;
        _lookoutPose?.Track(null);

        if (_lookout != null)
        {
            _lookout.gameObject.SetActive(false);
        }

        Highlight(false);
    }

    internal bool AreaClear()
    {
        if (!CPathableGridHandler.HasInstance || CPathableGridHandler.Instance.Navigation == null)
        {
            return false;
        }

        float squared = RepairRadius * RepairRadius;

        foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (unit.TeamId != DefenseTeam && unit.isActiveAndEnabled && unit.IsAlive &&
                CNavigationScheduler.PlanarDistanceSquared(transform.position, unit.transform.position) <= squared)
            {
                return false;
            }
        }

        return true;
    }

    private void CheckAutoRestore()
    {
        if (Time.deltaTime <= 0f)
        {
            return;
        }

        if (IsRestoring)
        {
            float maximum = MaxDurability;
            Durability = Mathf.Min(maximum, Durability + maximum * Time.deltaTime / RestoreSeconds);

            if (Durability >= maximum)
            {
                CompleteRestore();
            }
            else
            {
                UpdateScorch();
            }

            return;
        }

        if (Time.time < _nextRestoreCheck || _wallet.Balance < RepairCost)
        {
            return;
        }

        _nextRestoreCheck = Time.time + 0.2f;
        TryRestore();
    }

    internal bool TryRestore()
    {
        int cost = RepairCost;

        if (!IsRuined || IsRestoring || !isActiveAndEnabled || !AreaClear() || !_wallet.TrySpend(cost))
        {
            return false;
        }

        _restorePayment = cost;
        return true;
    }

    private void CompleteRestore()
    {
        _restorePayment = 0;
        IsRuined = false;
        Settlement.RefreshPosts();
        _village.RefreshSunpatches();
        Highlight(false);

        if (_lookout != null)
        {
            _lookout.gameObject.SetActive(true);
            PlayLookoutPose(LookoutHold);
        }

    }

    private void RepairWithGuards()
    {
        if (AssignedGuards == 0 || Durability >= MaxDurability || Time.time < _repairAfter)
        {
            return;
        }

        int repairing = 0;

        foreach (CUnitManager guard in _guards)
        {
            if (guard != null && guard.AssignedOutpost == this && guard.IsAlive && guard.isActiveAndEnabled &&
                guard.Combat.State == EUnitCombatState.Hold && guard.Combat.Target == null &&
                !guard.Movement.IsMoving && guard.Stats.Get(EStatType.Stun) <= 0 &&
                CNavigationScheduler.PlanarDistanceSquared(transform.position, guard.transform.position) <= _defenseRadius * _defenseRadius)
            {
                repairing++;
            }
        }

        if (repairing > 0)
        {
            Durability = Mathf.Min(MaxDurability, Durability + repairing * PostRules.GuardRepairPerSecond * Time.deltaTime);
            RefreshFire();
        }
    }

    private void RefreshFire()
    {
        float threshold = MaxDurability * PostRules.FireThreshold;

        if (Durability <= 0 || Durability > threshold || PostRules.FireEffect == null)
        {
            if (_fire != null && _fire.gameObject.activeSelf)
            {
                _fire.gameObject.SetActive(false);
            }

            return;
        }

        if (_fire == null)
        {
            _fire = Instantiate(PostRules.FireEffect, transform, false);
        }

        float damage = 1f - Durability / threshold;
        _fire.transform.localPosition = RoofPosition;
        _fire.transform.localScale = Vector3.one * (_scale * Mathf.Lerp(0.78f, 1.95f, damage));

        if (!_fire.gameObject.activeSelf)
        {
            _fire.gameObject.SetActive(true);
        }
    }
}
