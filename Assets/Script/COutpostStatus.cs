using TMPro;
using UnityEngine;

public sealed class COutpostStatus : MonoBehaviour
{
    [SerializeField] private CPortraitGauge _bar;
    [SerializeField] private TMP_Text _label;
    [SerializeField] private string _ready = "복구 가능";
    [SerializeField] private string _restoring = "복구 중";
    [SerializeField] private string _blocked = "복구 불가 · 적 근접";
    [SerializeField] private string _poor = "복구 불가 · " + CResourceText.Carrot + " 부족";
    private float _nextCheck;
    private bool _safe;

    internal void Show(CRecruitmentBuilding post, Vector2 local, int balance)
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
            _nextCheck = 0;
        }

        transform.localPosition = local;
        _bar.SetValue(post.Durability / post.MaxDurability, false);
        _label.enabled = post.IsRuined;

        if (!post.IsRuined)
        {
            _nextCheck = 0;
            return;
        }

        if (post.IsRestoring)
        {
            _label.text = _restoring;
            _nextCheck = 0;
            return;
        }

        if (Time.unscaledTime >= _nextCheck)
        {
            _safe = post.AreaClear();
            _nextCheck = Time.unscaledTime + 0.2f;
        }

        _label.text = !_safe ? _blocked : balance < post.RepairCost ? _poor : _ready;
    }
}
