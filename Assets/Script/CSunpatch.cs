using UnityEngine;

[DisallowMultipleComponent]
public sealed class CSunpatch : MonoBehaviour
{
    [SerializeField, Tooltip("1~5레벨 자생지 외형 순서")]
    private GameObject[] _stages = new GameObject[5];
    [SerializeField, Tooltip("프리팹 기준 건설 제한 너비와 깊이 (m)")]
    private Vector2 _size = new(7.4f, 5.6f);
    private GameObject _model;
    private int _wildChildren;

    internal CRecruitmentBuilding Owner { get; private set; }
    internal bool Cultivated { get; private set; }

    internal void Cultivate() => Cultivated = true;

    internal int Level { get; private set; }
    internal SSettlementPlot Plot => new(transform, Vector3.zero, new Vector3(_size.x, 0, _size.y));

    private void Awake() => _wildChildren = transform.childCount;

    internal float Assign(CRecruitmentBuilding owner)
    {
        Owner = owner;
        int level = owner == null || !Cultivated ? 0 : owner.Level;

        if (Level != level)
        {
            if (_model != null)
            {
                _model.SetActive(false);
                Destroy(_model);
                _model = null;
            }

            Level = level;
            GameObject stage = level > 0 && level <= _stages.Length ? _stages[level - 1] : null;

            for (int i = 0; i < _wildChildren; i++)
            {
                transform.GetChild(i).gameObject.SetActive(stage == null);
            }

            if (stage != null)
            {
                _model = Instantiate(stage, transform, false);
                // The wild root already carries the shared 1.2x map scale.
                _model.transform.localScale = Vector3.one;
            }
        }

        return level == 0 ? 0 : owner.SunpatchIncome;
    }
}
