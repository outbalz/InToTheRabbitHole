using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Audio/Expedition Sound Bank")]
public sealed class SOSoundBank : ScriptableObject
{
    [Serializable]
    public sealed class CCue
    {
        public AudioClip[] Clips = Array.Empty<AudioClip>();
        [Tooltip("켜면 직전 음원을 제외하고 무작위 선택합니다. 끄면 배열 순서대로 재생합니다.")]
        public bool RandomClip;
        [Tooltip("재생할 때마다 최소~최대 피치 사이에서 선택합니다. 끄면 원래 피치로 재생합니다.")]
        public bool RandomPitch;
        [Range(.1f, 3f)] public float MinPitch = 1f;
        [Range(.1f, 3f)] public float MaxPitch = 1f;
        [Range(0, 1)] public float Volume;
        [Min(0)] public float Interval;
        [Range(1, 3), Tooltip("3 경고, 2 조작, 1 교전")] public int Priority;

        public CCue(float volume = .7f, float interval = .12f, int priority = 2)
        {
            Volume = volume;
            Interval = interval;
            Priority = priority;
        }

        public void Play() => CSoundManager.Play(this);
        public void PlayAt(Vector3 point) => CSoundManager.Play(this, point);
    }

    [Header("BGM · 반복 재생")]
    public AudioClip Village;
    public AudioClip BossBattle;

    [Header("경고와 결과")]
    public CCue BossWarning = new(.85f, 3, 3);
    public CCue BossArrival = new(.8f, 3, 3);
    public CCue BossDefeat = new(.75f, .6f, 3);
    public CCue ShrineHit = new(.85f, 3, 3);
    public CCue Demotion = new(.8f, 2, 3);
    public CCue OutpostLost = new(.8f, 1, 3);
    public CCue OutpostRestored = new(.65f, 1);
    public CCue LeaderDown = new(.75f, .8f, 3);
    public CCue LeaderReturn = new(.5f, 1);
    public CCue Victory = new(1, 5, 3);
    public CCue Wave = new(.4f, 6);

    [Header("건설과 성장")]
    public CCue Build = new();
    public CCue Upgrade = new();
    public CCue Demolish = new();
    public CCue Appoint = new();
    [UnityEngine.Serialization.FormerlySerializedAs("Research")]
    public CCue LeaderResearch = new();
    public CCue ArmoryResearch = new();
    public CCue ShrineUp = new(.8f, .5f);
    public CCue Reward = new();

    [Header("조작")]
    public CCue Click = new(.5f, .06f);
    public CCue Select = new(.5f);
    public CCue Move = new(.48f);
    public CCue AttackMove = new(.55f);
    public CCue Hold = new(.5f);

    [Header("교전 · 화면 안의 소리만 재생")]
    public CCue Rifle = Attack(.28f, .13f, .94f, 1.06f);
    public CCue Pistol = Attack(.28f, .13f, .94f, 1.06f);
    [Tooltip("권총 발사음을 사용할 유닛 정의")]
    public SOUnitDefinition[] PistolUnits = Array.Empty<SOUnitDefinition>();
    public CCue Automatic = Attack(.22f, .09f, .96f, 1.04f);
    public CCue Shotgun = Attack(.32f, .18f, .92f, 1.05f);
    public CCue Melee = Attack(.26f, .16f, .88f, 1.12f);
    public CCue Skill = new(.42f, .45f, 1);
    public CCue Heal = new(.38f, .6f, 1);

    public CCue AttackSound(SOUnitDefinition definition, SUnitWeaponSettings weapon)
    {
        if (weapon.Type == EUnitWeaponType.Melee)
        {
            return Melee;
        }

        if (weapon.AutomaticFire)
        {
            return Automatic;
        }

        if (definition.Weapon.AreaRadius > 0)
        {
            return Shotgun;
        }

        return Array.IndexOf(PistolUnits, definition) >= 0 ? Pistol : Rifle;
    }

    private static CCue Attack(float volume, float interval, float min, float max)
    {
        return new CCue(volume, interval, 1)
        {
            RandomClip = true, RandomPitch = true, MinPitch = min, MaxPitch = max
        };
    }
}
