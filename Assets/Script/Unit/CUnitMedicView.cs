using UnityEngine;

public sealed class CUnitMedicView : MonoBehaviour
{
    private CUnitManager _owner;
    private GameObject _sign;
    private GameObject _weapon;
    private bool _restoreWeapon;

    internal void Show(CUnitManager owner, GameObject prefab)
    {
        _owner = owner;

        if (_sign == null && prefab != null)
        {
            _sign = Instantiate(prefab, transform, false);
        }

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
        _sign?.SetActive(true);
    }

    private void LateUpdate()
    {
        if (!_owner.IsMedic || !_owner.IsAlive)
        {
            enabled = false;
            return;
        }

        if (_sign != null && Camera.main is Camera camera)
        {
            _sign.transform.rotation = camera.transform.rotation;
        }
    }

    private void OnDisable()
    {
        if (_sign != null)
        {
            _sign.SetActive(false);
        }

        if (_restoreWeapon && _weapon != null)
        {
            _weapon.SetActive(true);
        }

        _restoreWeapon = false;
    }
}
