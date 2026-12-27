using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Rabbit/Tutorial")]
public sealed class SOTutorial : ScriptableObject
{
    public enum EFace { 기본, 미소, 놀람, 결의, 분노, 당황, 무심, 걱정, 비웃음 }
    public enum EMode { 대화, 안내, 반응 }

    [Serializable]
    public class CActor
    {
        public string Name;
        public bool Right;
        public Texture Portrait;
        public Rect Crop = new(0, 0, 1, 1);
        public Color Theme = Color.white;
        public CExpression[] Expressions;
    }

    [Serializable]
    public class CExpression
    {
        public EFace Face;
        public Texture Portrait;
    }

    [Serializable]
    public class CLine
    {
        public string Speaker;
        [Tooltip("비우면 공통 대사. !로 시작하면 해당 대장 제외")]
        public string Captain;
        public bool OffscreenOnly;
        [TextArea(1, 5)] public string Text;
        public EFace Face;
        public Texture OverridePortrait;
        [Min(0), Tooltip("0이면 글자 수에 따라 자동 계산")] public float Seconds;
        [TextArea] public string Direction;
    }

    [Serializable]
    public class CScene
    {
        public string Name;
        public string Id;
        public EMode Mode;
        public CLine[] Lines;
    }

    [Serializable]
    public class CTip
    {
        public string Id;
        public string Title;
        [TextArea] public string Text;
        [Min(0.1f)] public float Seconds = 6;
    }

    public CActor[] Actors;
    public CScene[] Scenes;
    public CTip[] Tips;
    [Min(0)] public float CharactersPerSecond = 36;
    [Min(1)] public float ReadingSpeed = 13;
    [Range(0, 1)] public float ListenerBrightness = .58f;
    [Min(0)] public float FirstWaveDelay = 3;
    [Min(1)] public float SouthDistance = 5;
    public Color Keyword = new(1, .85f, .5f);
}
