using UnityEngine;

public sealed partial class CRecruitmentBuilding
{
    private SSettlementPlot _postPlot;
    private ParticleSystem _fire;
    private COutpostStatus _status;
    private Vector3 RoofPosition => PostRules.Roof[Level - 1] * _scale;
    private float _hitRepairUntil;
    private float _crisisEnd, _crisisReady;

    internal void CountReserves(out int ready, out int incoming, out int joining)
    {
        ready = incoming = joining = 0;

        foreach (CRecruitmentBuilding house in _village.Buildings)
        {
            if (house == null || house.Settlement != Settlement || !house.IsHouse)
            {
                continue;
            }

            foreach (CRecruit slot in house._recruits)
            {
                if (slot.Transfer != null)
                {
                    if (slot.Transfer.To == slot && slot.Transfer.From.Alive)
                    {
                        incoming++;
                    }
                }
                else if (slot.Idle && slot.Unit.Leader == null)
                {
                    ready++;
                }
                else if (slot.Alive && slot.Unit.Navigation.Joining)
                {
                    joining++;
                }
            }
        }
    }

    internal float CrisisDamage(float amount, float remaining, float maximum)
    {
        SOSettlementRules.CCrisis rule = IsOutpost ? FrontLine?.Post : FrontLine?.Leader;

        if (rule == null || amount <= 0 || rule.Duration <= 0 || rule.Reduction <= 0 || rule.Threshold <= 0)
        {
            return amount;
        }

        float now = Time.time;
        float exposed = 0;

        if (now >= _crisisEnd)
        {
            exposed = Mathf.Max(0, remaining - maximum * rule.Threshold * .01f);

            if (now < _crisisReady || amount < exposed)
            {
                return amount;
            }

            if (rule.RequireReserve)
            {
                CountReserves(out int ready, out int incoming, out int joining);

                if (ready + incoming + joining == 0)
                {
                    return amount;
                }
            }

            _crisisEnd = now + rule.Duration;
            _crisisReady = now + Mathf.Max(rule.Duration, rule.Cooldown);
            CGameplayStats.Active?.Add("위기 대응 발동", IsOutpost ? Settlement.Name : BossName, 1);
        }

        // Only the part of the triggering hit below the threshold is reduced.
        float saved = (amount - exposed) * Mathf.Clamp01(rule.Reduction * .01f);
        CGameplayStats.Active?.Add("위기 대응 경감량", IsOutpost ? Settlement.Name : BossName, saved);
        return amount - saved;
    }

    private bool _unsafeForRestore;
    private float _nextRestoreCheck;
    private int _restorePayment;
    internal bool IsRestoring => _restorePayment > 0;
    internal bool CanBeAttacked => IsOutpost && isActiveAndEnabled && (!ConstructionLocked || IsRestoring);
    internal float RestoreSeconds => Mathf.Max(0.1f, PostRules.RestoreSeconds);
    private SOBuildingProgression.CWatchPost PostRules => (SOBuildingProgression.CWatchPost)_progression.Settings;

    internal bool ConstructionLocked => IsOutpost && IsRuined;
    internal bool InGuardArea(Vector3 position) =>
        CNavigationScheduler.PlanarDistanceSquared(transform.position, position) <= _defenseRadius * _defenseRadius;
    internal int ExpansionFrom;
    internal bool ExpansionEnabled => Settlement.ExpansionVersion >= ExpansionFrom;
    internal CGameplayStats.CPostStats PostStats;
    internal bool IsRuined { get; private set; }
    internal float Durability { get; private set; }
    internal float MaxDurability => Mathf.Max(1, CServiceOption.At(PostRules.Durability, Level) * _distanceFactor);
    internal float SunpatchIncome => IsRuined ? 0 : PotentialIncome;
    internal float PotentialIncome => CServiceOption.At(PostRules.SunpatchIncome, Level);
    internal int CultivationCost => Mathf.Max(0, PostRules.CultivationCost);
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

    internal CUnitManager LocalDefender(Vector3 attacker, float radius, int ignoredId)
    {
        CUnitManager nearest = null;
        float best = radius * radius;

        foreach (CUnitManager guard in _guards)
        {

            if (guard == null || !guard.IsAlive || !guard.IsRegistered || !guard.isActiveAndEnabled ||
                guard.GetInstanceID() == ignoredId || guard.AssignedOutpost != this ||
                CNavigationScheduler.PlanarDistanceSquared(transform.position, guard.transform.position) > _detectionRadius * _detectionRadius)
            {
                continue;
            }

            float distance = CNavigationScheduler.PlanarDistanceSquared(attacker, guard.transform.position);

            if (distance <= best)
            {
                best = distance;
                nearest = guard;
            }

        }

        return nearest;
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

    internal float ProtectionEnd, ProtectionPercent, StudyRepairUntil;

    internal void DamagePost(float amount, CUnitManager attacker = null)
    {
        if (!CanBeAttacked || amount <= 0 || _wallet?.Shrine?.Cleared == true)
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
            amount = CrisisDamage(amount, Durability, MaxDurability);
        }

        float before = Durability;
        Durability = Mathf.Max(0, Durability - amount);

        if (before > Durability)
        {
            _underFireUntil = Time.time + 3f;
            _hitRepairUntil = Time.time + PostRules.RepairDelay;
            CGameplayStats.Active?.PostHit(Settlement, attacker, before - Durability);
            CGameplayStats.Active?.Add("받은 피해", "전초기지", before - Durability);
        }


        if (!IsRestoring)
        {
            OnPostHit(before);
        }

        if (Durability <= 0)
        {
            StudyRepairUntil = ProtectionEnd = 0;
        }

        if (IsRestoring)
        {
            UpdateScorch();

            if (Durability <= 0)
            {
                if (PostStats != null)
                {
                    PostStats.Cancelled++;
                    CGameplayStats.Active?.Record("전초기지 복구 중단", PostStats.Name, Level);
                }

                int refund = _restorePayment;
                _restorePayment = 0;
                _nextRestoreCheck = Time.time + 0.2f;
                _unsafeForRestore = false;
                _wallet.Grant(refund, "복구 환불");
            }

            return;
        }

        RefreshFire();

        if (Durability > 0)
        {
            return;
        }

        if (CGameplayStats.Active != null)
        {
            PostStats?.Ruined(CGameplayStats.Active.Now);
            CGameplayStats.Active.Record("전초기지 파손", PostStats?.Name, Level);
        }
        _crisisEnd = 0;
        CGameplayStats.Active?.PostLost(this);
        CSoundManager.Bank?.OutpostLost.Play();
        IsRuined = true;

        foreach (CUnitManager guard in _guards)
        {
            if (guard != null && guard.IsAlive && guard.AssignedOutpost == this)
            {
                CGameplayStats.Active?.GuardReleased(guard, this);
                guard.Combat.ClearGuardTarget();
                guard.Follow(null);
            }
        }

        _village.RequestReserveDispatch();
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

        // Count one blocking reason per tick. Funds are checked first to avoid unnecessary scans.
        if (_wallet.Balance < RepairCost)
        {
            if (PostStats != null)
            {
                PostStats.PoorWait += Time.deltaTime;
            }

            return;
        }

        if (Time.time >= _nextRestoreCheck)
        {
            _nextRestoreCheck = Time.time + 0.2f;
            _unsafeForRestore = !TryRestore();
        }

        if (_unsafeForRestore && PostStats != null)
        {
            PostStats.UnsafeWait += Time.deltaTime;
        }
    }

    internal bool TryRestore()
    {
        int cost = RepairCost;

        if (!IsRuined || IsRestoring || !isActiveAndEnabled || !AreaClear() || !_wallet.TrySpend(cost, "복구"))
        {
            return false;
        }

        _restorePayment = cost;
        CGameplayStats.Active?.Record("전초기지 복구 시작", PostStats?.Name, Level);
        return true;
    }

    private void CompleteRestore()
    {
        _restorePayment = 0;
        if (CGameplayStats.Active != null)
        {
            PostStats?.Restored(CGameplayStats.Active.Now);
            CGameplayStats.Active.Record("복구 완료", PostStats?.Name, Level);
        }
        CSoundManager.Bank?.OutpostRestored.Play();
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
        float maximum = MaxDurability;

        if (Durability >= maximum || Time.deltaTime <= 0)
        {
            return;
        }

        bool hit = Time.time < _hitRepairUntil;
        bool combat = hit || InCombat;
        float rate = PostRules.RepairRate(AssignedGuards, GuardCapacity, combat, hit);
        float before = Durability;
        Durability = Mathf.Min(maximum, before + (maximum * rate + (Time.time < StudyRepairUntil ? 12 : 0)) * Time.deltaTime);

        if (PostStats != null)
        {
            if (combat)
            {
                PostStats.CombatRepair += Durability - before;

                if (hit)
                {
                    PostStats.HitRepair += Durability - before;
                }
            }
            else
            {
                PostStats.PeaceRepair += Durability - before;
            }
        }

        RefreshFire();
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
