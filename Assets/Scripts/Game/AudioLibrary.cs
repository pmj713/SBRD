using UnityEngine;

namespace MRD.Game
{
    /// <summary>게임에서 쓰는 배경음·효과음 묶음 (VARCO Sound로 생성). 비어 있는 칸은 소리 없이 넘어간다.</summary>
    [CreateAssetMenu(fileName = "AudioLibrary", menuName = "MRD/Audio Library")]
    public class AudioLibrary : ScriptableObject
    {
        [Header("배경음 (반복 재생)")]
        public AudioClip battleBgm;
        public AudioClip raidBgm;

        [Header("4신수 액티브 스킬")]
        public AudioClip fireStorm;
        public AudioClip thunderStrike;
        public AudioClip iceField;
        public AudioClip earthCrack;

        [Header("발동형 스킬")]
        public AudioClip stunHit;
        public AudioClip armorBreak;
        public AudioClip magicHit;

        [Header("기본 음량 (설정창에서 바꾸면 그 값이 PlayerPrefs에 저장되어 우선한다)")]
        [Range(0f, 1f)] public float bgmVolume = 0.2f;
        [Range(0f, 1f)] public float sfxVolume = 0.8f;
    }
}
