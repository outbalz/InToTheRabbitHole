using System.Collections.Generic;
using UnityEngine;

internal enum EBuildingTool
{
    None, Upgrade, Demolish, Exchange
}

public sealed partial class CVillageConstruction
{
    internal EBuildingTool Tool { get; private set; }
    private readonly List<CRecruitmentBuilding> _upgradeBatch = new();
    private CRecruitmentBuilding _toolPress;
    private bool _batchPress;
    private bool _showUpgradeBatch;
    private bool _upgradeShortfall;

    internal void ToggleTool(EBuildingTool tool)
    {
        if (PolicyOpen || HasPendingBossChoice || _wallet.Shrine.Choosing || _wallet.Shrine.Cleared)
        {
            return;
        }

        bool close = Tool == tool;
        Cancel();

        if (!close)
        {
            Tool = tool;
            _previewMaterial = CreatePreviewMaterial();
            PlacementMessage = ToolHint;
        }
    }

    private string ToolHint => Tool == EBuildingTool.Upgrade
        ? "강화할 건물 선택 · Shift 일괄 강화 · 우클릭 종료"
        : "철거할 건물 선택 · 비용 전액 환불 · 우클릭 종료";

    private void UpdateTool(CRecruitmentBuilding target, bool pressed, bool released, bool shift)
    {
        if (HasPendingBossChoice || PolicyOpen || _wallet.Shrine.Choosing || _wallet.Shrine.Cleared)
        {
            Cancel();
            return;
        }

        bool demolition = Tool == EBuildingTool.Demolish;
        SetUpgradeTarget(target);

        if (pressed)
        {
            _toolPress = target;
            _batchPress = !demolition && shift;
        }

        bool confirm = released && target != null && target == _toolPress && _builtFrame != Time.frameCount;
        bool batch = !demolition && (_toolPress != null ? _batchPress : shift);

        if (released)
        {
            _toolPress = null;
        }

        if (target == null)
        {
            PlacementMessage = ToolHint;
            return;
        }

        bool valid = demolition ? target.CanDemolish : PrepareUpgrades(target, batch);

        if (demolition)
        {
            PlacementMessage = valid ? $"{target.DisplayName} 철거 · {CResourceText.Carrot} +{target.Refund:N0} 환불 · 우클릭 종료"
                : "대장 관저와 전초기지는 철거할 수 없습니다";
        }

        _upgradeShortfall = !demolition && !valid && _upgradeBatch.Count > 0;
        _previewMaterial.SetColor("_BaseColor", _upgradeShortfall
            ? new Color(1f, 0.84f, 0.1f, 0.62f) : demolition || !valid
            ? new Color(1f, 0.22f, 0.24f, 0.52f) : new Color(0.36f, 0.92f, 0.64f, 0.58f));

        if (!confirm || !valid)
        {
            return;
        }

        ClearUpgradePreview();
        _builtFrame = Time.frameCount;

        if (demolition)
        {
            Demolish(target);
        }
        else
        {
            foreach (CRecruitmentBuilding building in _upgradeBatch)
            {
                building.Upgrade();
            }

            _upgradeBatch.Clear();
        }

        PlacementMessage = ToolHint;
    }

    private bool PrepareUpgrades(CRecruitmentBuilding target, bool batch)
    {
        _upgradeBatch.Clear();
        _showUpgradeBatch = batch;

        if (!target.CanUpgrade)
        {
            PlacementMessage = target.ConstructionLocked ? "전초기지를 먼저 수리하세요" :
                target.NextStep?.Model == null ? "최고 레벨입니다" : target.UnlockHint;
            return false;
        }

        // Collect before upgrading so a new level cannot join the same operation twice.
        _upgradeBatch.Add(target);
        long cost = target.UpgradeCost;

        if (batch)
        {
            foreach (CRecruitmentBuilding other in _built)
            {
                if (other != null && other != target && other.isActiveAndEnabled &&
                    other.TypeIndex == target.TypeIndex && other.Level == target.Level && other.CanUpgrade)
                {
                    _upgradeBatch.Add(other);
                    cost += other.UpgradeCost;
                }
            }
        }

        bool affordable = _wallet.Balance >= cost;
        string scope = batch ? $"{_upgradeBatch.Count}채 일괄" : "한 채";
        string action = !affordable ? "잔액 부족" : batch ? "클릭하여 강화" : "Shift 일괄 강화";
        PlacementMessage = $"{target.DisplayName} Lv. {target.Level} → {target.Level + 1} · {scope} · {CResourceText.Carrot} {cost:N0} · {action}";
        return affordable;
    }
}
