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

    [Serializable]
    public sealed class CSong
    {
        public string Name;
        [Tooltip("배경, 저음, 선율, 타격, 보조 타악기, 주 타악기 순서")]
        public AudioClip[] Layers;
        [Min(0)] public float Trim;
        [HideInInspector] public float[] Gain;
        [HideInInspector] public float[] Power;
        [HideInInspector] public float[] Target;

        internal bool Valid => Layers?.Length == 6 && Array.TrueForAll(Layers, clip => clip != null) &&
            Gain?.Length == 6 && Power?.Length == 16 && Target?.Length == 2;
    }

    [Header("적응형 BGM · 강화 5안")]
    public bool Adaptive = true;
    public CSong[] Songs = Array.Empty<CSong>();
    [Range(2, 25)] public float CrossfadeSeconds = 12;
    [Min(1), Tooltip("최근 처치와 손실에 가중치를 주는 시간(초)")] public float MemorySeconds = 6;
    [Min(1), Tooltip("처치 강도가 최대가 되는 분당 적 처치 수")] public float KillsPerMinute = 90;
    [Range(.01f, 1), Tooltip("최근 손실 비중이 이 값에 도달하면 손실 강도가 최대")] public float LossFraction = .15f;
    [Range(0, 1)] public float LossWeight = .4f;
    [Min(1)] public float BossMultiplier = 1.35f;
    [Min(.1f)] public float RiseSeconds = 1.5f;
    [Min(.1f)] public float ReleaseSeconds = 5;

    [Header("BGM · 적응형 미사용 시 반복 재생")]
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
    public CCue Wave = new(.4f, 6);

    [Header("최종 보스와 승리 축제")]
    [Tooltip("마지막 보스의 남은 체력이 이 비율(%) 이하가 되면 전투 음악이 줄어듭니다.")]
    [Range(1, 100)] public float FinalFadePercent = 15;
    [Tooltip("처치 후 첫 발사까지의 정적(초)")]
    [Min(0)] public float VictorySilence = .85f;
    [Tooltip("마지막 보스 처치 후 전투 UI가 사라지는 시간(초). 0이면 즉시 숨깁니다.")]
    [Range(0, 2)] public float VictoryHudFade = 1.2f;
    [Tooltip("첫 폭죽 폭발과 승리 음악 시작부터 원정 성공 패널이 완전히 나타나기까지의 시간(초). 0이면 즉시 표시합니다.")]
    [Min(0)] public float VictoryResultFade = .7f;
    [Tooltip("첫 연발 이후 반복 폭죽 간격(초). X 최소, Y 최대")]
    public Vector2 FireworkInterval = new(6, 9);
    [Range(0, 1)] public float FireworkVolume = .4f;
    public AudioClip VictoryTheme;
    public AudioClip FestivalOpening;
    public AudioClip FestivalBurst;
    [Tooltip("반복 폭죽의 발사음. 첫 연발의 발사음을 기준으로 한 상대 음량")]
    [Range(.01f, 1)] public float RepeatLaunchVolume = .35f;
    public AudioClip FestivalLaunch;
    public GameObject LaunchEffect;
    public GameObject BurstEffect;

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
    public CCue Hover = new(.26f, .065f);
    public CCue Click = new(.4f, .06f);
    public CCue SliderTick = new(.32f, .085f);
    public CCue Select = new(.5f);
    public CCue Move = new(.48f);
    public CCue AttackMove = new(.55f);
    public CCue Hold = new(.5f);

    [Header("교전 · 화면 밖은 거리와 방향에 따라 감쇠")]
    public CCue Rifle = Attack(0.3327806f, .13f, .94f, 1.06f);
    public CCue Pistol = Attack(0.3327806f, .13f, .94f, 1.06f);
    [Tooltip("권총 발사음을 사용할 유닛 정의")]
    public SOUnitDefinition[] PistolUnits = Array.Empty<SOUnitDefinition>();
    public CCue Automatic = Attack(0.2614705f, .09f, .96f, 1.04f);
    public CCue Shotgun = Attack(0.3803207f, .18f, .92f, 1.05f);
    public CCue Melee = Attack(0.3090106f, .16f, .88f, 1.12f);
    [Header("대장 스킬 · 수류탄은 폭발 시 재생")]
    [InspectorName("현장 적응 · 기본 발동음")]
    public CCue Skill = new(0.8380102f, .45f, 1);
    public CCue Heal = new(0.7581997f, .6f, 1);
    public CCue Grenade = new(0.44f, .5f, 1);
    [InspectorName("제압사격 · 기관총 연사")]
    public CCue Suppression = Attack(0.3107583f, .09f, .96f, 1.04f);
    [InspectorName("팡! 팡! 팡! · 타격마다 재생")]
    public CCue Burst = new(0.6022594f, .5f, 1);
    public CCue Rally = new(0.7581997f, .5f, 1);
    public CCue Survival = new(0.9545168f, .5f, 1);
    public CCue Spores = new(0.9042791f, .5f, 1);
    public CCue Escort = new(0.8038037f, .6f, 1);

    public CCue CastSound(EBossSkill kind) => kind switch
    {
        EBossSkill.Treatment => Heal,
        EBossSkill.Grenade => Grenade,
        EBossSkill.Suppression => Suppression,
        EBossSkill.Burst => Burst,
        EBossSkill.Rally => Rally,
        EBossSkill.Survival => Survival,
        EBossSkill.Spores => Spores,
        EBossSkill.Escort => Escort,
        _ => Skill
    };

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
