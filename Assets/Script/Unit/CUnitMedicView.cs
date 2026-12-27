using UnityEngine;

public sealed class CUnitMedicView : MonoBehaviour
{
    private GameObject _weapon;
    private bool _restoreWeapon;

    internal void Show(CUnitManager owner)
    {
        if (_weapon == null)
        {
            _weapon = owner.GetComponentInChildren<CUnitFirearmGrip>(true)?.WeaponObject;
        }

        _restoreWeapon = _weapon != null && _weapon.activeSelf;

        if (_restoreWeapon)
        {
            _weapon.SetActive(false);
        }

        enabled = true;
    }

    private void OnDisable()
    {
        if (_restoreWeapon && _weapon != null)
        {
            _weapon.SetActive(true);
        }

        _restoreWeapon = false;
    }
}
